using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

/// <summary>
/// An archive store in memory for the refresher's tests: keeps each day's bytes, returns them through a stream that can't seek (as a
/// store over the network would), records the calls, lists newest first (so the refresher must sort), and fails a method on request.
/// With a <see cref="Schedule"/>, each call and each read of a returned stream counts on it, and the scheduled one completes late.
/// </summary>
internal sealed class FakeArchiveStore : IWhiteListFlatFileArchiveStore
{
    private readonly SortedDictionary<DateTime, byte[]> _archives = [];

    /// <summary>The names of the methods called, in order.</summary>
    internal List<string> Calls { get; } = [];

    /// <summary>The days deleted, in order.</summary>
    internal List<DateTime> Deleted { get; } = [];

    internal OpenUrzednikError? SaveError { get; set; }

    internal OpenUrzednikError? OpenError { get; set; }

    internal OpenUrzednikError? ListError { get; set; }

    /// <summary>The error a delete of the day returns; the day stays.</summary>
    internal Func<DateTime, OpenUrzednikError?> DeleteError { get; set; } = static _ => null;

    internal IReadOnlyCollection<DateTime> Days => _archives.Keys;

    internal YieldSchedule? Schedule { get; init; }

    internal byte[] this[DateTime day] => _archives[day.Date];

    internal void Add(DateTime day, byte[] bytes) => _archives[day.Date] = bytes;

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

    public async Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(OpenAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        if (OpenError is not null)
            return OpenUrzednikResult.Failure<Stream>(OpenError);

        if (!_archives.TryGetValue(day.Date, out var bytes))
            return OpenUrzednikResult.Failure<Stream>(new NotFoundError("No archive."));

#pragma warning disable IDISP004, CA2000 // The result hands the stream to the caller, who disposes it, as a store's OpenAsync does.
        Stream stream = Schedule is null ? new ForwardOnlyStream(bytes) : new YieldingStream(new ForwardOnlyStream(bytes), Schedule);
#pragma warning restore IDISP004, CA2000
        return OpenUrzednikResult.Success(stream);
    }

    public async Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(ListAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        if (ListError is not null)
            return OpenUrzednikResult.Failure<IReadOnlyList<WhiteListFlatFileArchiveInfo>>(ListError);

        IReadOnlyList<WhiteListFlatFileArchiveInfo> listed = _archives.Reverse().Select(pair => new WhiteListFlatFileArchiveInfo(pair.Key, pair.Value.Length)).ToList();
        return OpenUrzednikResult.Success(listed);
    }

    public async Task<OpenUrzednikResult> DeleteAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(DeleteAsync));
        await LaterAsync(cancellationToken).ConfigureAwait(false);
        var error = DeleteError(day.Date);
        if (error is not null)
            return OpenUrzednikResult.Failure(error);

        Deleted.Add(day.Date);
        return _archives.Remove(day.Date) ? OpenUrzednikResult.Success() : OpenUrzednikResult.Failure(new NotFoundError("No archive."));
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
