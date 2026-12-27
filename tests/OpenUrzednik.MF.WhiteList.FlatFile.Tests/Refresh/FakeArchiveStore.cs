using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

/// <summary>
/// An archive store in memory for the refresher's tests: keeps each day's bytes, returns them through a stream that can't seek (as a
/// store over the network would), keeps a replaced archive as the day's previous one, records the calls, lists newest first (so the
/// refresher must sort), and fails a method on request.
/// With a <see cref="Schedule"/>, each call counts on it and the scheduled one completes late; reads of a returned stream complete at once.
/// </summary>
internal sealed class FakeArchiveStore : IWhiteListFlatFileArchiveStore
{
    private readonly SortedDictionary<DateTime, byte[]> _archives = [];
    private readonly Dictionary<DateTime, byte[]> _previous = [];

    /// <summary>The names of the methods called, in order.</summary>
    internal List<string> Calls { get; } = [];

    /// <summary>The days deleted, in order.</summary>
    internal List<DateTime> Deleted { get; } = [];

    internal OpenUrzednikError? SaveError { get; set; }

    internal OpenUrzednikError? OpenError { get; set; }

    internal OpenUrzednikError? ReplaceError { get; set; }

    internal OpenUrzednikError? OpenPreviousError { get; set; }

    internal OpenUrzednikError? ListError { get; set; }

    /// <summary>The error a delete of the day returns; the day stays.</summary>
    internal Func<DateTime, OpenUrzednikError?> DeleteError { get; set; } = static _ => null;

    internal IReadOnlyCollection<DateTime> Days => _archives.Keys;

    internal YieldSchedule? Schedule { get; init; }

    internal byte[] this[DateTime day] => _archives[day.Date];

    internal void Add(DateTime day, byte[] bytes) => _archives[day.Date] = bytes;

    internal void AddPrevious(DateTime day, byte[] bytes) => _previous[day.Date] = bytes;

    /// <summary>The previous archive of the day, or null.</summary>
    internal byte[]? Previous(DateTime day) => _previous.TryGetValue(day.Date, out var bytes) ? bytes : null;

    public async Task<OpenUrzednikResult> SaveAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(SaveAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        if (SaveError is not null)
            return OpenUrzednikResult.Failure(SaveError);
        if (_archives.ContainsKey(day.Date))
            return OpenUrzednikResult.Success();

        using var copy = new MemoryStream();
        await archive.CopyToAsync(copy, 81_920, cancellationToken).ConfigureAwait(false);
        _archives[day.Date] = copy.ToArray();
        return OpenUrzednikResult.Success();
    }

    public async Task<OpenUrzednikResult> ReplaceAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(ReplaceAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        if (ReplaceError is not null)
            return OpenUrzednikResult.Failure(ReplaceError);

        using var copy = new MemoryStream();
        await archive.CopyToAsync(copy, 81_920, cancellationToken).ConfigureAwait(false);
        if (_archives.TryGetValue(day.Date, out var replaced))
            _previous[day.Date] = replaced;
        _archives[day.Date] = copy.ToArray();
        return OpenUrzednikResult.Success();
    }

    public async Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(OpenAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        return Opened(OpenError, _archives, day);
    }

    public async Task<OpenUrzednikResult<Stream>> OpenPreviousAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(OpenPreviousAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        return Opened(OpenPreviousError, _previous, day);
    }

    public async Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListDaysAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(ListDaysAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        if (ListError is not null)
            return OpenUrzednikResult.Failure<IReadOnlyList<WhiteListFlatFileArchiveInfo>>(ListError);

        IReadOnlyList<WhiteListFlatFileArchiveInfo> listed = _archives.Reverse()
            .Select(pair => new WhiteListFlatFileArchiveInfo(pair.Key, pair.Value.Length + (Previous(pair.Key)?.Length ?? 0)))
            .ToList();
        return OpenUrzednikResult.Success(listed);
    }

    public async Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(DeleteDayAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        var error = DeleteError(day.Date);
        if (error is not null)
            return OpenUrzednikResult.Failure(error);

        Deleted.Add(day.Date);
        var hadPrevious = _previous.Remove(day.Date);
        return _archives.Remove(day.Date) || hadPrevious ? OpenUrzednikResult.Success() : OpenUrzednikResult.Failure(new NotFoundError("No archive."));
    }

    private static OpenUrzednikResult<Stream> Opened(OpenUrzednikError? error, IDictionary<DateTime, byte[]> archives, DateTime day)
    {
        if (error is not null)
            return OpenUrzednikResult.Failure<Stream>(error);

        if (!archives.TryGetValue(day.Date, out var bytes))
            return OpenUrzednikResult.Failure<Stream>(new NotFoundError("No archive."));

#pragma warning disable IDISP004, CA2000 // The result hands the stream to the caller, who disposes it, as a store's OpenAsync does.
        return OpenUrzednikResult.Success<Stream>(new ForwardOnlyStream(bytes));
#pragma warning restore IDISP004, CA2000
    }

    // Late when the schedule says so, otherwise at once.
    private Task LaterAsync(CancellationToken cancellationToken) => Late.Call(Schedule, cancellationToken);

    /// <summary>A read-only stream over bytes that can't seek.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
