using System.Collections.Concurrent;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A hot store that keeps each day's hashes in managed memory (ADR-0027): both sorted lists as arrays of
/// <see cref="WhiteListFlatFileHash"/>, each with an index of its hashes' 16-bit prefixes, and a lookup searches the bucket of the hash's
/// prefix by interpolation on the hashes' first eight bytes. For tests, short-lived processes and
/// machines without a writable disk; a day of December 2026 takes about 237 MB of the process's own memory, and a restart loses the days.
/// </summary>
/// <remarks>
/// An import reads both lists before it adds the day, so a lookup sees the whole day or none; importing a day the store has keeps the
/// stored one and reads nothing, and a cancelled or failed import leaves the stored days as they were. <see cref="ReplaceAsync"/> reads the
/// new day next to the stored one, so both are in memory until the swap. The store is thread-safe. On .NET Framework an array is limited to 2 GB unless
/// the app sets <c>gcAllowVeryLargeObjects</c>: a list of more than 33,554,431 hashes (ten times today's active list) needs it.
/// <para>
/// A day that <see cref="WhiteListFlatFileRefresher"/> imports from a damaged archive as a last resort (#553,
/// <see cref="WhiteListFlatFileRefreshResult.DamagedBlockCount"/>) keeps only the hashes outside its damaged blocks: a lookup of a hash
/// the store doesn't have that falls where damaged hashes were left out, between the kept hashes around them, returns
/// <see cref="WhiteListFlatFileBlockDamagedError"/> with the first damaged block's offset instead of no match, and the other lookups
/// answer.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileMemoryStore : IWhiteListFlatFileStore, IWhiteListFlatFileReplaceableStore
{
    private readonly ConcurrentDictionary<int, ArrayDayLookup> _days = new();

    /// <summary>Reads a day into memory; tests replace it to make the read complete later.</summary>
    internal Func<WhiteListFlatFileDay, CancellationToken, Task<ArrayDayLookup>> Read { get; set; } = ArrayDayLookup.ReadAsync;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileMemoryStore"/> class, empty.
    /// </summary>
    public WhiteListFlatFileMemoryStore() { }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException"><paramref name="day"/> was disposed.</exception>
    /// <exception cref="IOException">The day's working file can't be read; the stored days are unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">The day's working file can't be opened; the stored days are unchanged.</exception>
    /// <exception cref="OutOfMemoryException">The lists don't fit in memory (see the remarks of the class).</exception>
    public Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(day);

        return ImportCoreAsync(day, cancellationToken);
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException"><paramref name="day"/> was disposed.</exception>
    /// <exception cref="IOException">The day's working file can't be read; the stored day stays.</exception>
    /// <exception cref="UnauthorizedAccessException">The day's working file can't be opened; the stored day stays.</exception>
    /// <exception cref="OutOfMemoryException">The lists don't fit in memory next to the stored day (see the remarks of the class).</exception>
    public Task<OpenUrzednikResult> ReplaceAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(day);

        return ReplaceCoreAsync(day, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult<WhiteListFlatFileDayInfo>>(cancellationToken);

        // The calls of a stored day share its completed task (DayLookup.CompletedInfo, #631).
        var date = DateOnly.FromDateTime(day);
        ArrayDayLookup? lookup;
        return _days.TryGetValue(date.DayNumber, out lookup)
            ? lookup.CompletedInfo
            : Task.FromResult(OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(NotFound(date)));
    }

    /// <inheritdoc/>
    public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count == 0)
            throw new ArgumentException("The list of hashes to look up is empty.", nameof(hashes));
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult<WhiteListFlatFileMatch>>(cancellationToken);

        // The day's usual answers share their completed tasks (DayLookup.Completed, #547).
        var date = DateOnly.FromDateTime(day);
        ArrayDayLookup? lookup;
        return _days.TryGetValue(date.DayNumber, out lookup)
            ? lookup.Completed(lookup.Find(hashes))
            : Task.FromResult(OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(NotFound(date)));
    }

    /// <inheritdoc/>
    public Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult<IReadOnlyList<DateTime>>>(cancellationToken);

        var days = new SortedSet<DateTime>();
        foreach (var day in _days)
            days.Add(day.Value.Info.Date);
        return Task.FromResult(OpenUrzednikResult.Success<IReadOnlyList<DateTime>>(new List<DateTime>(days)));
    }

    /// <inheritdoc/>
    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult>(cancellationToken);

        var date = DateOnly.FromDateTime(day);
        if (!_days.TryRemove(date.DayNumber, out var removed))
            return Task.FromResult(OpenUrzednikResult.Failure(NotFound(date)));

        // Stryker disable once Statement : equivalent, an ArrayDayLookup holds managed arrays only and its Dispose does nothing
        removed.Dispose();
        return Task.FromResult(OpenUrzednikResult.Success());
    }

    private async Task<OpenUrzednikResult> ImportCoreAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        // A day the store has stays (the ministry publishes one file per day); one imported meanwhile wins over this read.
        cancellationToken.ThrowIfCancellationRequested();
        day.ThrowIfDisposed();
        var number = DateOnly.FromDateTime(day.Date).DayNumber;
        if (_days.ContainsKey(number))
            return OpenUrzednikResult.Success();

        var lookup = await Read(day, cancellationToken).ConfigureAwait(false);
        _days.TryAdd(number, lookup);
        return OpenUrzednikResult.Success();
    }

    private async Task<OpenUrzednikResult> ReplaceCoreAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        day.ThrowIfDisposed();
        var date = DateOnly.FromDateTime(day.Date);
        var number = date.DayNumber;
        if (!_days.ContainsKey(number))
            return NotFound(date);

        // A day deleted during the read stays deleted; of two replaces, the later swap wins.
        using var guard = new DisposeGuard<ArrayDayLookup>(await Read(day, cancellationToken).ConfigureAwait(false));
        while (_days.TryGetValue(number, out var stored))
        {
            // A replace or delete of the day between the two calls fails the update: the loop reads the day again. Written without a
            // `continue`, which only such a race reaches and no test can make (ADR-0028).
            if (_days.TryUpdate(number, guard.Value, stored))
            {
                // Stryker disable once Statement : equivalent, the guard's Dispose of the lookup the store has now would do nothing (see below)
                guard.Release();

                // Stryker disable once Statement : equivalent, an ArrayDayLookup holds managed arrays only and its Dispose does nothing
                stored.Dispose();
                return OpenUrzednikResult.Success();
            }
        }

        return NotFound(date);
    }

    private static WhiteListFlatFileDayNotFoundError NotFound(DateOnly day)
        => new("The hot store doesn't have the flat file of the requested day.", day.ToPublicDate());
}
