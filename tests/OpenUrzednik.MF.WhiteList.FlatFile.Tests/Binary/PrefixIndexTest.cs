using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The prefix index the binary day file and the memory store share (#541); the file's form is SortedHashScannerTest's WriteIndex test.
public class PrefixIndexTest
{
    [Theory]
    [InlineData(0x0000_0000_0000_0000UL, 0x0000)]
    [InlineData(0x0001_FFFF_FFFF_FFFFUL, 0x0001)]
    [InlineData(0x1234_5678_9ABC_DEF0UL, 0x1234)]
    [InlineData(0xFFFF_0000_0000_0000UL, 0xFFFF)]
    [InlineData(0xFFFF_FFFF_FFFF_FFFFUL, 0xFFFF)]
    public void Of_Key_IsItsFirstTwoBytes(ulong key, int expected)
    {
        // Act
        var prefix = PrefixIndex.Of(key);

        // Assert
        prefix.ShouldBe(expected);
    }

    [Fact]
    public void Count_Hashes_AddsOneToTheCountOfEachHashsPrefix()
    {
        // Arrange: prefixes 0x0000, 0x0001 (twice), 0xFFFF, onto counts from an earlier batch.
        var hashes = Hashes(HashOf(), HashOf((1, 1)), HashOf((1, 1), (2, 1)), HashOf((0, 0xFF), (1, 0xFF)));
        var counts = new int[PrefixIndex.BoundsLength];
        counts[0x0001] = 5;

        // Act
        PrefixIndex.Count(hashes, counts);

        // Assert
        counts[0x0000].ShouldBe(1);
        counts[0x0001].ShouldBe(7);
        counts[0x0002].ShouldBe(0);
        counts[0x0100].ShouldBe(0);
        counts[0xFFFF].ShouldBe(1);
        counts.Sum().ShouldBe(9);
    }

    [Fact]
    public void WriteBounds_EmptyList_HasEveryBucketEmpty()
    {
        // Arrange
        var index = new int[PrefixIndex.BoundsLength];

        // Act
        PrefixIndex.WriteBounds(index, 0);

        // Assert
        index.ShouldAllBe(entry => entry == 0);
    }

    [Fact]
    public void WriteBounds_FirstAndLastBucket_StartAtZeroAndEndAtTheCount()
    {
        // Arrange: two hashes in the first bucket and three in the last, every bucket between them empty.
        var hashes = Hashes(HashOf(), HashOf((7, 1)), HashOf((0, 0xFF), (1, 0xFF)), HashOf((0, 0xFF), (1, 0xFF), (7, 1)),
            HashOf((0, 0xFF), (1, 0xFF), (7, 2)));
        var index = new int[PrefixIndex.BoundsLength];
        PrefixIndex.Count(hashes, index);

        // Act
        PrefixIndex.WriteBounds(index, hashes.Length);

        // Assert
        index[0x0000].ShouldBe(0);
        index.Skip(1).Take(0xFFFF).ShouldAllBe(entry => entry == 2);
        index[0x10000].ShouldBe(5);
    }

    [Fact]
    public void WriteBounds_OneHashPerBucket_StartsEachBucketAtItsPrefix()
    {
        // Arrange
        var hashes = Hashes(Enumerable.Range(0, 0x10000).Select(prefix => HashOf((0, (byte)(prefix >> 8)), (1, (byte)prefix))).ToArray());
        var index = new int[PrefixIndex.BoundsLength];
        PrefixIndex.Count(hashes, index);

        // Act
        PrefixIndex.WriteBounds(index, hashes.Length);

        // Assert
        index.ShouldBe(Enumerable.Range(0, PrefixIndex.BoundsLength).ToArray());
    }

    [Fact]
    public void WriteBounds_BucketsOfDifferentSizes_StartsEachAfterTheOnesBelow()
    {
        // Arrange: the counts are read in place, each before its own entry is written.
        var index = new int[PrefixIndex.BoundsLength];
        index[0x0000] = 3;
        index[0x0001] = 1;
        index[0x0005] = 4;
        index[0xFFFE] = 2;

        // Act
        PrefixIndex.WriteBounds(index, 10);

        // Assert
        index.Take(8).ShouldBe([0, 3, 4, 4, 4, 4, 8, 8]);
        index[0xFFFE].ShouldBe(8);
        index[0xFFFF].ShouldBe(10);
        index[0x10000].ShouldBe(10);
    }

    private static WhiteListFlatFileHash[] Hashes(params byte[][] hashes) => hashes.Select(hash => WhiteListFlatFileHash.FromBytes(hash)).ToArray();
}
