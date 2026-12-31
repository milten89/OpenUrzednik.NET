using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The interpolation search both hot stores share (#481): the first index of a sorted list of keys that isn't below a key.
public sealed partial class InterpolationSearchTest
{
    // The keys of a plain array of numbers, recording the index of every read: first the interpolation's probes, then the binary search's.
    // A read past the most a search makes (MostReads) throws, so a search that doesn't end fails its test at once instead of hanging it
    // (Stryker skips the property tests, and a mutant of a loop's condition would otherwise end only at its timeout).
    private readonly struct RecordingKeys(List<int> reads) : IHashKeys<ulong>
    {
        public ulong KeyAt(ReadOnlySpan<ulong> items, int index)
        {
            reads.Add(index);
            if (reads.Count > MostReads(items.Length))
                throw new InvalidOperationException("The search read more keys than a search of this list reads.");
            return items[index];
        }
    }

    // The first index not below the key, with the indexes of every key read.
    private static (int Index, List<int> Reads) Search(ulong[] keys, ulong lowKey, ulong highKey, ulong key)
    {
        var reads = new List<int>();
        var index = InterpolationSearch.LowerBound(new RecordingKeys(reads), keys, keys.Length, lowKey, highKey, key);
        return (index, reads);
    }

    // keys[i] = start + i * step, for a count of them.
    private static ulong[] Evenly(int count, ulong start = 0, ulong step = 1)
        => Enumerable.Range(0, count).Select(i => start + ((ulong)i * step)).ToArray();
}
