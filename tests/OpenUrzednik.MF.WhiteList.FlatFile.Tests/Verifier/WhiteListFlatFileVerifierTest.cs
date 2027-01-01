#if NET
using System.Reflection;
using System.Runtime.CompilerServices;

#endif
using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

// The verifier on both built-in stores with the ministry's test data, and on a substitute store for the calls it makes.
public sealed partial class WhiteListFlatFileVerifierTest : IDisposable
{
    // A NIP and an account with valid check digits whose digit runs can't appear in the output by chance.
    private const string LeakNip = "7368125416";
    private const string LeakAccount = "61109010140000071219812874";

    private static readonly DateTime Day = ArchiveFixtures.Day.ToPublicDate();
    private static readonly WhiteListFlatFileDayInfo DayInfo = new(Day, 5000, [ArchiveFixtures.Mask], 15, 2);

    private readonly TempDirectory _work = new();
    private readonly List<IDisposable> _disposables = [];

    public static TheoryData<string> StoreKinds => new() { "disk", "memory" };

    public void Dispose()
    {
        for (var i = _disposables.Count - 1; i >= 0; i--)
            _disposables[i].Dispose();
        _work.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A built-in store holding the ministry's test day.
    private async Task<IWhiteListFlatFileStore> MinistryStoreAsync(string kind)
    {
        IWhiteListFlatFileStore store;
        if (kind == "disk")
        {
            var directory = new TempDirectory();
            _disposables.Add(directory);
            var disk = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath });
            _disposables.Add(disk);
            store = disk;
        }
        else
        {
            store = new WhiteListFlatFileMemoryStore();
        }

        using var day = await StoreDays.MinistryAsync(_work, "ministry-" + Guid.NewGuid().ToString("N") + ".bin");
        (await store.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        return store;
    }

    // A substitute store with the given info and lookup answers, in order.
    private static IWhiteListFlatFileStore SubstituteStore(WhiteListFlatFileDayInfo? info = null, params WhiteListFlatFileMatch[] matches)
    {
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success(info ?? DayInfo));
        var results = matches.Length == 0 ? [OpenUrzednikResult.Success(WhiteListFlatFileMatch.None)] : matches.Select(OpenUrzednikResult.Success).ToArray();
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(results[0], results.Skip(1).ToArray());
        return store;
    }

    private static WhiteListFlatFileVerifier CreateSut(IWhiteListFlatFileStore store, IOpenUrzednikLogger? logger = null,
        IOpenUrzednikTraceSource? traceSource = null, IOpenUrzednikMetrics? metrics = null)
        => new(store, options: null, timeProvider: null, new OpenUrzednikTelemetry { Logger = logger, TraceSource = traceSource, Metrics = metrics });

    // 23 masks of LeakAccount's bank (10901014), as many as the busiest bank has in the real files: mask i shows the account digits
    // where the bits of i + 1 are set, so each gives another candidate.
    private static string[] BankMasks()
        => Enumerable.Range(1, 23).Select(bits => "XX10901014" + new string(Enumerable.Range(0, 16).Select(i => (bits & (1 << i)) != 0 ? 'Y' : 'X').ToArray())).ToArray();

    // The candidate of LeakAccount that `mask` shows: each Y takes the account's digit, each X stays.
    private static string Candidate(string mask)
        => new(mask.Select((c, i) => c == 'Y' ? LeakAccount[i] : c).ToArray());

    // The lists the store was asked for, in order of the calls.
    private static List<IReadOnlyList<WhiteListFlatFileHash>> Lookups(IWhiteListFlatFileStore store)
        => store.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IWhiteListFlatFileStore.FindAsync))
            .Select(call => (IReadOnlyList<WhiteListFlatFileHash>)call.GetArguments()[1]!).ToList();

#if NET
    // The zero-allocation tests (.NET only, ThreadAllocations): a check allocates no task for a store call that answers at once (#631),
    // whoever's store it is. Each test measures the part of a check around its store calls, between two calls to its span, against the
    // objects that part needs anyway.
    private const string TransformationCountTag = "mf_white_list_flat_file.transformation_count";
    private const string ListTag = "mf_white_list_flat_file.list";

    // The compiler's state machine of the verifier's FindAsync: a struct in an optimized build, a class in a Debug build, which each
    // call then allocates, whatever the method returns.
    private static readonly Type FindStateMachine = typeof(WhiteListFlatFileVerifier).GetNestedTypes(BindingFlags.NonPublic)
        .Single(type => type.Name.StartsWith("<FindAsync>", StringComparison.Ordinal));

    // What the measured code makes, kept here so the JIT can't leave the object out.
    private object? _sink;

    public static TheoryData<string> AtOnceStoreKinds => new() { "disk", "memory", "app" };

    // A verifier on a store once it has answered a check, so each answer after it comes at once: the built-in store given, or an
    // app's own that returns its tasks as they are.
    private static async Task<WhiteListFlatFileVerifier> AtOnceSutAsync(string kind, IWhiteListFlatFileStore store, MarkingSpan span)
    {
        var sut = CreateSut(kind == "app" ? new DelegatingStore(store) : store, traceSource: span, metrics: NullOpenUrzednikMetrics.Instance);
        (await sut.CheckNipAsync("1810004094", Day, Token)).IsSuccess.ShouldBeTrue();
        return sut;
    }

    private static IWhiteListFlatFileStore FailingAppStore(bool getDayFails)
    {
        var error = new TestError("The store failed.");
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(getDayFails ? OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(error) : OpenUrzednikResult.Success(DayInfo));
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(error));
        return store;
    }

    private static long MeasurePart(MarkingSpan span, Func<Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>>> check)
    {
        var allocated = ThreadAllocations.MeasureBetween(mark =>
        {
            span.Mark = mark;
            check().IsCompleted.ShouldBeTrue();
        });
        span.Mark = null;
        return allocated;
    }

    private void NewFindStateMachine()
    {
        if (!FindStateMachine.IsValueType)
            _sink = RuntimeHelpers.GetUninitializedObject(FindStateMachine);
    }

    // An app's own store: the calls of another store, whose tasks it returns as they are.
    private sealed class DelegatingStore(IWhiteListFlatFileStore inner) : IWhiteListFlatFileStore
    {
        public Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
            => inner.ImportAsync(day, cancellationToken);

        public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default)
            => inner.GetDayAsync(day, cancellationToken);

        public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes,
            CancellationToken cancellationToken = default)
            => inner.FindAsync(day, hashes, cancellationToken);

        public Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default)
            => inner.ListDaysAsync(cancellationToken);

        public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
            => inner.DeleteDayAsync(day, cancellationToken);
    }
#endif
}
