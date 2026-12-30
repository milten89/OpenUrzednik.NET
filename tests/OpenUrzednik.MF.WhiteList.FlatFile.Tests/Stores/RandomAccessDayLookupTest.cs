using System.Buffers;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// A day read with file reads: the same answers and the same per-block checks (#506) as the mapped day (MappedDayLookupTest), the prefix
// indexes in memory, and every file held and released as the store needs it. These tests open damaged files directly, without the store.
public sealed partial class RandomAccessDayLookupTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    // The ministry's day file in a copy of its own, opened.
    private async Task<(RandomAccessDayLookup Lookup, string Path, List<WhiteListFlatFileHash> Active, List<WhiteListFlatFileHash> Exempt)> OpenMinistryAsync()
    {
        var (path, active, exempt) = await StoreDays.MinistryCopyAsync(_directory);
        return (RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value, path, active, exempt);
    }

    // A pool that counts what the lookup rents and returns.
    private sealed class CountingPool : ArrayPool<byte>
    {
        internal int Rented { get; private set; }

        internal int Returned { get; private set; }

        internal int LargestRequest { get; private set; }

        internal int LastRequest { get; private set; }

        public override byte[] Rent(int minimumLength)
        {
            Rented++;
            LargestRequest = Math.Max(LargestRequest, minimumLength);
            LastRequest = minimumLength;
            return new byte[minimumLength];
        }

        public override void Return(byte[] array, bool clearArray = false) => Returned++;
    }
}
