using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// Writes a day's lists, held in memory, through the package's <see cref="BinaryDayWriter"/> in batches: the active list first (each
/// list in place) or the exempt list first (to a side file, copied after the active list on completion).
/// </summary>
internal static class DayWriting
{
    internal static async Task<BinaryDayInfo> WriteAsync(string path, byte[] active, byte[] exempt, bool exemptFirst, int batchHashes, DayFile source)
    {
        using var writer = new BinaryDayWriter(path, static stream => stream);
        if (exemptFirst)
        {
            writer.BeginExempt();
            await WriteListAsync(writer, exempt, batchHashes).ConfigureAwait(false);
            writer.BeginActive();
            await WriteListAsync(writer, active, batchHashes).ConfigureAwait(false);
        }
        else
        {
            writer.BeginActive();
            await WriteListAsync(writer, active, batchHashes).ConfigureAwait(false);
            writer.BeginExempt();
            await WriteListAsync(writer, exempt, batchHashes).ConfigureAwait(false);
        }

        if (!writer.Active.IsSorted || !writer.Exempt.IsSorted)
            throw new InvalidOperationException("The writer found a list out of order.");
        return await writer.CompleteAsync(source.Header.Date, source.Header.TransformationCount, source.Masks, CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task WriteListAsync(BinaryDayWriter writer, byte[] hashes, int batchHashes)
    {
        var batch = batchHashes * WhiteListFlatFileHash.Size;
        for (var offset = 0; offset < hashes.Length; offset += batch)
            await writer.WriteAsync(hashes, offset, Math.Min(batch, hashes.Length - offset), CancellationToken.None).ConfigureAwait(false);
    }
}
