using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

/// <summary>
/// Late calls for the fakes of a SynchronizationContext test: <see cref="Call"/> counts each call on a <see cref="YieldSchedule"/> and
/// completes the scheduled one late, as <see cref="YieldingStream"/> does for reads, so every await before it starts on the caller's
/// context. The refresher's tests wrap its store and archive format with <see cref="Store"/> and <see cref="Format"/>; the memory
/// store's and the verifier's tests await <see cref="Call"/> in their own fakes.
/// </summary>
internal static class Late
{
    /// <summary>
    /// A task that completes on the thread pool once the schedule is released when the call is the scheduled one, otherwise one that is
    /// complete.
    /// </summary>
    internal static Task Call(YieldSchedule? schedule, CancellationToken cancellationToken)
        => schedule?.Next() == true
            ? Task.Run(() => schedule.Released, cancellationToken)
            : Task.CompletedTask;

    /// <summary>A hot store that delegates to <c>inner</c>, each call counted on the schedule.</summary>
    internal class Store(IWhiteListFlatFileStore inner, YieldSchedule schedule) : IWhiteListFlatFileStore
    {
        public async Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            return await inner.ImportAsync(day, cancellationToken).ConfigureAwait(false);
        }

        public async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            return await inner.GetDayAsync(day, cancellationToken).ConfigureAwait(false);
        }

        public async Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes,
            CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            return await inner.FindAsync(day, hashes, cancellationToken).ConfigureAwait(false);
        }

        public async Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            return await inner.ListDaysAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            return await inner.DeleteDayAsync(day, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A <see cref="Store"/> that also replaces a day, as <c>inner</c> does.</summary>
    internal sealed class ReplaceableStore(IWhiteListFlatFileStore inner, YieldSchedule schedule) : Store(inner, schedule), IWhiteListFlatFileReplaceableStore
    {
        private readonly IWhiteListFlatFileReplaceableStore _replaceable = (IWhiteListFlatFileReplaceableStore)inner;
        private readonly YieldSchedule _schedule = schedule;

        public async Task<OpenUrzednikResult> ReplaceAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
        {
            await Call(_schedule, cancellationToken).ConfigureAwait(false);
            return await _replaceable.ReplaceAsync(day, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>An archive format that delegates to <c>inner</c>, each call counted on the schedule.</summary>
    internal sealed class Format(IWhiteListFlatFileArchiveFormat inner, YieldSchedule schedule) : IWhiteListFlatFileArchiveFormat
    {
        public async Task<OpenUrzednikResult<Stream>> EncodeAsync(WhiteListFlatFileDay day, Stream ministryArchive, CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            var encoded = await inner.EncodeAsync(day, ministryArchive, cancellationToken).ConfigureAwait(false);

            // The binary format's file reads asynchronously, which would resume the cold cache's save on the thread pool before the
            // calls after it: wrapped, its reads complete at once.
#pragma warning disable CA2000, IDISP001, IDISP004 // The result hands the wrapper, which owns the file, to the caller.
            return encoded.IsSuccess && !ReferenceEquals(encoded.Value, ministryArchive)
                ? OpenUrzednikResult.Success<Stream>(new YieldingStream(encoded.Value, new YieldSchedule(0)))
                : encoded;
#pragma warning restore CA2000, IDISP001, IDISP004
        }

        public async Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(DateTime day, Stream stored, CancellationToken cancellationToken = default)
        {
            await Call(schedule, cancellationToken).ConfigureAwait(false);
            return await inner.DecodeAsync(day, stored, cancellationToken).ConfigureAwait(false);
        }
    }
}
