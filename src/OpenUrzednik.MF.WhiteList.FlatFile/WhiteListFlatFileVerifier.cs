using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.Identifiers;
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Checks a NIP, or a NIP and a bank account, against a day of the flat file kept in a hot store (ADR-0027): validates them, reads the
/// day's info from the store, computes the hash chain and looks the hash up, then, only after a miss at a bank with masks, the mask
/// candidates of a virtual account in a second lookup.
/// </summary>
/// <remarks>
/// <para>
/// One check costs one hash chain (about 3.5 ms on .NET 10 with today's 5,000 rounds), and up to one more per mask of the account's
/// bank when its own hash isn't found (at most 23 per bank in the files so far). The verifier is thread-safe and holds nothing between
/// calls; the store decides how its lookups share data.
/// </para>
/// <para>
/// The mask candidates run on the calling thread, or over the cores with the Speed profile
/// (<see cref="WhiteListFlatFileOptions.MaxMaskCandidateThreads"/>, ADR-0027); either way their hashes are the same.
/// </para>
/// <para>
/// The built-in stores let an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the app's own file system
/// propagate (ADR-0027); the verifier passes them through.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileVerifier : IWhiteListFlatFileVerifier
{
    private readonly IWhiteListFlatFileStore _store;
    private readonly WhiteListFlatFileOperations _operations;
    private readonly int _maskCandidateParallelism;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileVerifier"/> class with the default settings.
    /// </summary>
    /// <param name="store">The hot store the days are checked in, e.g. a <see cref="WhiteListFlatFileDiskStore"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    public WhiteListFlatFileVerifier(IWhiteListFlatFileStore store)
        : this(store, options: null, timeProvider: null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileVerifier"/> class.
    /// </summary>
    /// <param name="store">The hot store the days are checked in, e.g. a <see cref="WhiteListFlatFileDiskStore"/>.</param>
    /// <param name="options">The flat file's settings, validated here (<see cref="WhiteListFlatFileOptions.Validate"/>); the checks use
    /// <see cref="WhiteListFlatFileOptions.Profile"/> and <see cref="WhiteListFlatFileOptions.MaxMaskCandidateThreads"/>, read once
    /// here. <see langword="null"/> uses the defaults.</param>
    /// <param name="timeProvider">Clock for the duration of untraced checks in the metrics; <see langword="null"/> uses
    /// <see cref="TimeProvider.System"/>.</param>
    /// <param name="telemetry">Logger, trace source and metrics; <see langword="null"/>, or a property left <see langword="null"/>, uses
    /// the default: no logging, and the <see cref="WhiteListFlatFileTelemetry.SourceName"/> <c>ActivitySource</c> and <c>Meter</c> on .NET 10
    /// and later (none on the netstandard2.0 build: .NET Framework, .NET 8 and .NET 9) (ADR-0025).</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid (see <see cref="WhiteListFlatFileOptions.Validate"/>).</exception>
    public WhiteListFlatFileVerifier(IWhiteListFlatFileStore store, WhiteListFlatFileOptions? options = null, TimeProvider? timeProvider = null,
        OpenUrzednikTelemetry? telemetry = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        options?.Validate();

        _store = store;
        _maskCandidateParallelism = ProfileDefaults.MaxMaskCandidateThreads(options ?? new WhiteListFlatFileOptions(), Environment.ProcessorCount);
        _operations = new WhiteListFlatFileOperations(
            new ClientTelemetry(telemetry?.Logger, telemetry?.TraceSource, WhiteListFlatFileTelemetry.SourceName, telemetry?.Metrics),
            timeProvider ?? TimeProvider.System);
    }

    /// <inheritdoc/>
    /// <exception cref="IOException">A built-in store can't read its files (see <see cref="WhiteListFlatFileDiskStore"/>).</exception>
    /// <exception cref="UnauthorizedAccessException">A built-in store may not read its files.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipBankAccountAsync(string nip, string bankAccount, DateTime date,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nip);
        ArgumentNullException.ThrowIfNull(bankAccount);

        return CheckNipBankAccountCoreAsync(nip, bankAccount, date, cancellationToken);
    }

    /// <inheritdoc/>
    /// <exception cref="IOException">A built-in store can't read its files (see <see cref="WhiteListFlatFileDiskStore"/>).</exception>
    /// <exception cref="UnauthorizedAccessException">A built-in store may not read its files.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipAsync(string nip, DateTime date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nip);

        return CheckNipCoreAsync(nip, date, cancellationToken);
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipBankAccountCoreAsync(string nip, string bankAccount, DateTime date,
        CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(date);
        using var operation = _operations.StartOperation("mf_white_list_flat_file.check.nip_bank_account");
        var span = operation.Span;
        span.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        var nipValidator = new NipValidator(nameof(nip), nip);
        var accountValidator = new AccountFormatValidator(nameof(bankAccount), bankAccount);
        var validation = nipValidator.Validate().And(accountValidator.Validate());
        if (validation.IsFailure)
            return operation.Complete(Invalid(nameof(CheckNipBankAccountAsync), validation.Errors, span));

        var info = await GetDayAsync(nameof(CheckNipBankAccountAsync), day, span, cancellationToken).ConfigureAwait(false);
        if (info.IsFailure)
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(info.Errors));

        var account = accountValidator.Normalized;
        var rounds = info.Value.TransformationCount;
        var prefix = new byte[ChainInput.NipMessageLength];
        ChainInput.WriteNip(prefix, day, nipValidator.Normalized);
        var found = await FindAsync(nameof(CheckNipBankAccountAsync), day, [PairHash(prefix, account, rounds)], span, cancellationToken)
            .ConfigureAwait(false);
        if (found.IsFailure)
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(found.Errors));

        var exact = StatusOf(found.Value);
        if (exact.HasValue)
            return operation.Complete(Checked(exact, virtualAccount: false, day, span));

        // Only after a miss: a virtual account is on the list through one of its bank's masks (ADR-0027).
        var messages = MaskCandidates.Messages(info.Value.Masks, account, prefix, out var count);
        span.SetTag("mf_white_list_flat_file.candidate_count", count);
        if (count == 0)
            return operation.Complete(Checked(null, virtualAccount: false, day, span));

        var candidates = new WhiteListFlatFileHash[count];
        HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, rounds, candidates, _maskCandidateParallelism, cancellationToken);
        var masked = await FindAsync(nameof(CheckNipBankAccountAsync), day, candidates, span, cancellationToken).ConfigureAwait(false);
        if (masked.IsFailure)
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(masked.Errors));

        var status = StatusOf(masked.Value);
        return operation.Complete(Checked(status, virtualAccount: status.HasValue, day, span));
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipCoreAsync(string nip, DateTime date, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(date);
        using var operation = _operations.StartOperation("mf_white_list_flat_file.check.nip");
        var span = operation.Span;
        span.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        var nipValidator = new NipValidator(nameof(nip), nip);
        var validation = nipValidator.Validate();
        if (validation.IsFailure)
            return operation.Complete(Invalid(nameof(CheckNipAsync), validation.Errors, span));

        var info = await GetDayAsync(nameof(CheckNipAsync), day, span, cancellationToken).ConfigureAwait(false);
        if (info.IsFailure)
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(info.Errors));

        var found = await FindAsync(nameof(CheckNipAsync), day, [NipHash(day, nipValidator.Normalized, info.Value.TransformationCount)], span,
            cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(found.Errors));

        return operation.Complete(Checked(StatusOf(found.Value), virtualAccount: false, day, span));
    }

    // The chain of date + NIP + account; the message stays on the stack.
    private static WhiteListFlatFileHash PairHash(byte[] prefix, string account, int rounds)
    {
        Span<byte> message = stackalloc byte[ChainInput.PairMessageLength];
        prefix.CopyTo(message);
        ChainInput.WriteAccount(message, account.AsSpan());
        return HashChain.Compute(message, rounds);
    }

    // The chain of date + NIP.
    private static WhiteListFlatFileHash NipHash(DateOnly day, string nip, int rounds)
    {
        Span<byte> message = stackalloc byte[ChainInput.NipMessageLength];
        ChainInput.WriteNip(message, day, nip);
        return HashChain.Compute(message, rounds);
    }

    private static VatStatus? StatusOf(WhiteListFlatFileMatch match) => match.List switch
    {
        WhiteListFlatFileList.Active => VatStatus.Active,
        WhiteListFlatFileList.Exempt => VatStatus.Exempt,
        _ => null,
    };

    private static OpenUrzednikResult<WhiteListFlatFileCheckResult> Checked(VatStatus? status, bool virtualAccount, DateOnly day, IOpenUrzednikSpan span)
    {
        span.SetTag("mf_white_list_flat_file.list", status switch
        {
            VatStatus.Active => "active",
            VatStatus.Exempt => "exempt",
            _ => "none",
        });
        span.SetTag("mf_white_list_flat_file.virtual_account", virtualAccount);
        return OpenUrzednikResult.Success(new WhiteListFlatFileCheckResult(status, virtualAccount, day.ToPublicDate()));
    }

    // The two store calls return a ValueTask, so one that answers at once, as the built-in stores' usual calls do, allocates no task (#631).
    // They are async methods of their own, not awaits in the checks: an AsyncLocal that a store's synchronous part leaves changed, such as
    // Activity.Current, ends with its call and never reaches the rest of the check.
    private async ValueTask<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(string operation, DateOnly day, IOpenUrzednikSpan span,
        CancellationToken cancellationToken)
    {
        var info = await _store.GetDayAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        if (info.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(StoreFailure(operation, info.Errors, day, span));

        var invalid = DayInfoCheck.Check(info.Value, day);
        if (invalid is not null)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(StoreFailure(operation, [invalid], day, span));

        span.SetTag("mf_white_list_flat_file.transformation_count", info.Value.TransformationCount);
        return info;
    }

    private async ValueTask<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(string operation, DateOnly day, WhiteListFlatFileHash[] hashes,
        IOpenUrzednikSpan span, CancellationToken cancellationToken)
    {
        var found = await _store.FindAsync(day.ToPublicDate(), hashes, cancellationToken).ConfigureAwait(false);
        return found.IsFailure ? OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(StoreFailure(operation, found.Errors, day, span)) : found;
    }

    // A day the store doesn't have becomes the verifier's own error; any other error of the store is returned as it is. Logged while
    // the operation's span is current (ADR-0015), unless an app's own store returned with an activity of its own still current: the entry
    // then belongs to that one. Only the day and the code are logged.
    private IReadOnlyList<OpenUrzednikError> StoreFailure(string operation, IReadOnlyList<OpenUrzednikError> errors, DateOnly day, IOpenUrzednikSpan span)
    {
        var logger = _operations.Telemetry.Logger;
        if (errors[0] is NotFoundError)
        {
            logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.DayNotFound, null, "MF White List flat file of {date} isn't in the hot store ({operation})",
                "date", day.ToIso8601String(), "operation", operation);
            errors = [new WhiteListFlatFileDayNotFoundError("The hot store doesn't have the flat file of the requested day.", day.ToPublicDate())];
        }
        else
        {
            logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoreFailed, null, "MF White List flat file's hot store failed {operation} of {date}: {code}",
                "operation", operation, "date", day.ToIso8601String(), "code", errors[0].Code);
        }

        span.RecordErrors(errors);
        return errors;
    }

    private OpenUrzednikResult<WhiteListFlatFileCheckResult> Invalid(string operation, IReadOnlyList<OpenUrzednikError> errors, IOpenUrzednikSpan span)
    {
        var logger = _operations.Telemetry.Logger;
        if (logger.IsEnabled(OpenUrzednikLogLevel.Debug))
            logger.Log(OpenUrzednikLogLevel.Debug, WhiteListFlatFileEvents.ValidationFailed, null, "Validation failed for {operation}", "operation", operation);
        span.RecordErrors(errors);
        return OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(errors);
    }
}
