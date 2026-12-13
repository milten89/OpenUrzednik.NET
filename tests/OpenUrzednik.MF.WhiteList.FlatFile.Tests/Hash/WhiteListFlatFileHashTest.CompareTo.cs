using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    // The greater hash has a greater byte at index; the smaller one has 0xFF in every later byte, so a comparison that skipped the
    // field of index would give the opposite answer.
    [Theory]
    [MemberData(nameof(FieldBytes))]
    public void CompareTo_FirstDifferenceAtIndex_DecidesTheOrder(int index)
    {
        // Arrange
        var greater = HashOf((index, 2));
        var smaller = HashOf((index, 1));
        for (var i = index + 1; i < WhiteListFlatFileHash.Size; i++)
            smaller[i] = 0xFF;

        // Act
        var forward = WhiteListFlatFileHash.FromBytes(greater).CompareTo(WhiteListFlatFileHash.FromBytes(smaller));
        var backward = WhiteListFlatFileHash.FromBytes(smaller).CompareTo(WhiteListFlatFileHash.FromBytes(greater));

        // Assert
        forward.ShouldBePositive();
        backward.ShouldBeNegative();
    }

    [Fact]
    public void CompareTo_EqualHashes_IsZero()
    {
        // Arrange
        var hash = Create((0, 1), (63, 1));

        // Act & Assert
        hash.CompareTo(Create((0, 1), (63, 1))).ShouldBe(0);
    }

    [Fact]
    public void CompareTo_HighBitSet_SortsAfterLowerBytes()
    {
        // Arrange: unsigned bytes, as the ministry's hex order: 0x80 comes after 0x7F.
        var high = Create((0, 0x80));
        var low = Create((0, 0x7F));

        // Act & Assert
        high.CompareTo(low).ShouldBePositive();
    }

    [Fact]
    public void CompareTo_RandomHashes_SortsAsTheirBytes()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var bytes = Enumerable.Range(0, 200).Select(_ => faker.Random.Bytes(WhiteListFlatFileHash.Size)).ToList();

        // Act
        var sorted = bytes.Select(b => WhiteListFlatFileHash.FromBytes(b)).OrderBy(hash => hash).Select(ToBytes).ToList();

        // Assert
        sorted.ShouldBe(bytes.OrderBy(b => b, Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b))).ToList());
    }

    private static byte[] ToBytes(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        return bytes;
    }
}
