using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

/// <summary>
/// An archive store in memory for the refresher's tests: keeps each day's bytes, returns them through a stream that can't seek (as a
/// store over the network would), records the calls, lists newest first (so the refresher must sort), and fails a method on request.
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

    internal byte[] this[DateTime day] => _archives[day.Date];

    internal void Add(DateTime day, byte[] bytes) => _archives[day.Date] = bytes;

    public async Task<OpenUrzednikResult> SaveAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(SaveAsync));
        if (SaveError is not null)
            return OpenUrzednikResult.Failure(SaveError);
        if (_archives.ContainsKey(day.Date))
            return OpenUrzednikResult.Success();

        using var copy = new MemoryStream();
        await archive.CopyToAsync(copy, 81_920, cancellationToken);
        _archives[day.Date] = copy.ToArray();
        return OpenUrzednikResult.Success();
    }

    public Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(OpenAsync));
        if (OpenError is not null)
            return Task.FromResult(OpenUrzednikResult.Failure<Stream>(OpenError));

        if (!_archives.TryGetValue(day.Date, out var bytes))
            return Task.FromResult(OpenUrzednikResult.Failure<Stream>(new NotFoundError("No archive.")));

#pragma warning disable IDISP004, CA2000 // The result hands the stream to the caller, who disposes it, as a store's OpenAsync does.
        return Task.FromResult(OpenUrzednikResult.Success<Stream>(new ForwardOnlyStream(bytes)));
#pragma warning restore IDISP004, CA2000
    }

    public Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(ListAsync));
        if (ListError is not null)
            return Task.FromResult(OpenUrzednikResult.Failure<IReadOnlyList<WhiteListFlatFileArchiveInfo>>(ListError));

        IReadOnlyList<WhiteListFlatFileArchiveInfo> listed = _archives.Reverse().Select(pair => new WhiteListFlatFileArchiveInfo(pair.Key, pair.Value.Length)).ToList();
        return Task.FromResult(OpenUrzednikResult.Success(listed));
    }

    public Task<OpenUrzednikResult> DeleteAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(DeleteAsync));
        var error = DeleteError(day.Date);
        if (error is not null)
            return Task.FromResult(OpenUrzednikResult.Failure(error));

        Deleted.Add(day.Date);
        return Task.FromResult(_archives.Remove(day.Date) ? OpenUrzednikResult.Success() : OpenUrzednikResult.Failure(new NotFoundError("No archive.")));
    }

    /// <summary>A read-only stream over bytes that can't seek.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
