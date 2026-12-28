using System.Buffers;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// A day read with file reads: the same answers as the mapped day (MappedDayLookupTest), the prefix indexes in memory, and every file
// held and released as the store needs it. The store checks a file in full before its first lookup; these tests open damaged files
// directly, without that check.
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

    private static BinaryDayLayout Layout(string path)
    {
        var header = File.ReadAllBytes(path).AsSpan(0, BinaryDayFormat.HeaderLength);
        BinaryDayHeader.TryRead(header, out var read).ShouldBeNull();
        return read.Layout;
    }

    private static void Overwrite(string path, long offset, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = offset;
        file.Write(bytes, 0, bytes.Length);
    }

    // A pool that counts what the lookup rents and returns.
    private sealed class CountingPool : ArrayPool<byte>
    {
        internal int Rented { get; private set; }

        internal int Returned { get; private set; }

        internal int LargestRequest { get; private set; }

        public override byte[] Rent(int minimumLength)
        {
            Rented++;
            LargestRequest = Math.Max(LargestRequest, minimumLength);
            return new byte[minimumLength];
        }

        public override void Return(byte[] array, bool clearArray = false) => Returned++;
    }
}
