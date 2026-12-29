using System.Buffers.Binary;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public class SortedHashScannerTest
{
    [Fact]
    public void Add_AscendingHashesInChunks_CountsThemAsSorted()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 10);
        var scanner = new SortedHashScanner();

        // Act
        scanner.Add(hashes.Take(3).SelectMany(h => h).ToArray());
        scanner.Add(hashes.Skip(3).SelectMany(h => h).ToArray());

        // Assert
        scanner.Count.ShouldBe(10);
        scanner.IsSorted.ShouldBeTrue();
    }

    [Fact]
    public void Add_ZeroHashFirst_IsSorted()
    {
        // Arrange
        var scanner = new SortedHashScanner();

        // Act
        scanner.Add(HashOf());
        scanner.Add(HashOf((63, 1)));

        // Assert
        scanner.IsSorted.ShouldBeTrue();
        scanner.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Add_DuplicateOrSmaller_RecordsTheFirstPosition(bool duplicate)
    {
        // Arrange
        var scanner = new SortedHashScanner();
        var second = duplicate ? HashOf((1, 5)) : HashOf((1, 4), (2, 0xFF));

        // Act
        scanner.Add([.. HashOf((1, 1)), .. HashOf((1, 5)), .. second, .. HashOf((1, 6)), .. HashOf((1, 2))]);

        // Assert
        scanner.IsSorted.ShouldBeFalse();
        scanner.FirstUnsortedIndex.ShouldBe(2);
        scanner.Count.ShouldBe(5);
    }

    [Fact]
    public void Add_OrderBrokenAcrossChunks_IsFound()
    {
        // Arrange
        var scanner = new SortedHashScanner();
        scanner.Add(HashOf((0, 9)));

        // Act
        scanner.Add(HashOf((0, 8)));

        // Assert
        scanner.IsSorted.ShouldBeFalse();
        scanner.FirstUnsortedIndex.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(EveryByte))]
    public void Add_HashesDifferingInOneByte_AreOrderedByThatByte(int position)
    {
        // Arrange: a hash whose byte at `position` is 5 and the same hash with 4 (lower) and 6 (higher), in the same span and across calls.
        byte[] Hash(byte value) => HashOf((position, value));
        var inOneSpan = new SortedHashScanner();
        var acrossCalls = new SortedHashScanner();

        // Act
        inOneSpan.Add([.. Hash(4), .. Hash(5), .. Hash(6)]);
        acrossCalls.Add(Hash(4));
        acrossCalls.Add(Hash(5));
        acrossCalls.Add(Hash(6));
        var descendingInOneSpan = new SortedHashScanner();
        descendingInOneSpan.Add([.. Hash(6), .. Hash(5)]);
        var descendingAcrossCalls = new SortedHashScanner();
        descendingAcrossCalls.Add(Hash(6));
        descendingAcrossCalls.Add(Hash(5));

        // Assert
        inOneSpan.IsSorted.ShouldBeTrue();
        acrossCalls.IsSorted.ShouldBeTrue();
        descendingInOneSpan.IsSorted.ShouldBeFalse();
        descendingInOneSpan.FirstUnsortedIndex.ShouldBe(1);
        descendingAcrossCalls.IsSorted.ShouldBeFalse();
        descendingAcrossCalls.FirstUnsortedIndex.ShouldBe(1);
    }

    [Fact]
    public void Add_CallAfterAMultiHashCall_ComparesWithTheLastHashOfTheCallBefore()
    {
        // Arrange: the third hash is above the first and below the second.
        var scanner = new SortedHashScanner();
        scanner.Add([.. HashOf((1, 1)), .. HashOf((1, 9))]);

        // Act
        scanner.Add(HashOf((1, 5)));

        // Assert
        scanner.IsSorted.ShouldBeFalse();
        scanner.FirstUnsortedIndex.ShouldBe(2);
    }

    [Fact]
    public void Add_NoHashes_KeepsTheLastHash()
    {
        // Arrange
        var scanner = new SortedHashScanner();
        scanner.Add(HashOf((1, 9)));

        // Act
        scanner.Add([]);
        scanner.Add(HashOf((1, 5)));

        // Assert
        scanner.IsSorted.ShouldBeFalse();
        scanner.FirstUnsortedIndex.ShouldBe(1);
    }

    public static TheoryData<int> EveryByte() => new(Enumerable.Range(0, WhiteListFlatFileHash.Size));

    [Fact]
    public void WriteIndex_Hashes_GivesTheFirstPositionOfEachPrefix()
    {
        // Arrange: prefixes 0x0000, 0x0001 (twice), 0x0100, 0xFFFF.
        var scanner = new SortedHashScanner();
        scanner.Add([.. HashOf((2, 1)), .. HashOf((1, 1)), .. HashOf((1, 1), (2, 1)), .. HashOf((0, 1)), .. HashOf((0, 0xFF), (1, 0xFF))]);
        var index = new byte[BinaryDayFormat.IndexLength];

        // Act
        scanner.WriteIndex(index);

        // Assert
        uint Entry(int prefix) => BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(prefix * 4));
        Entry(0x0000).ShouldBe(0u);
        Entry(0x0001).ShouldBe(1u);
        Entry(0x0002).ShouldBe(3u);
        Entry(0x00FF).ShouldBe(3u);
        Entry(0x0100).ShouldBe(3u);
        Entry(0x0101).ShouldBe(4u);
        Entry(0xFFFE).ShouldBe(4u);
        Entry(0xFFFF).ShouldBe(4u);
        scanner.PrefixCounts[0x0001].ShouldBe(2);
        scanner.PrefixCounts[0xFFFF].ShouldBe(1);
    }
}
