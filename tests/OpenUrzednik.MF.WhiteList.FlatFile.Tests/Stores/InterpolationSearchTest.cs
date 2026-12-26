using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The interpolation search both hot stores share (#481): it narrows a sorted list of keys to a range for the caller's binary search.
public sealed partial class InterpolationSearchTest
{
    // The keys of a plain array of numbers, recording the index of every probe.
    private readonly struct RecordingKeys(List<int> probes) : IHashKeys<ulong>
    {
        public ulong KeyAt(ReadOnlySpan<ulong> items, int index)
        {
            probes.Add(index);
            return items[index];
        }
    }

    // The range Narrow leaves of the whole array, with the probes it made.
    private static (int Low, int High, List<int> Probes) Narrow(ulong[] keys, ulong lowKey, ulong highKey, ulong key)
    {
        var probes = new List<int>();
        var (low, high) = InterpolationSearch.Narrow(new RecordingKeys(probes), keys, keys.Length, lowKey, highKey, key);
        return (low, high, probes);
    }

    // keys[i] = start + i * step, for a count of them.
    private static ulong[] Evenly(int count, ulong start = 0, ulong step = 1)
        => Enumerable.Range(0, count).Select(i => start + ((ulong)i * step)).ToArray();
}
