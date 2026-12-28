using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class MappedDayLookupTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    // The most hashes one span holds: int.MaxValue / 64 bytes, 2^25 - 1.
    private const long MaxBucket = 33_554_431;

    public void Dispose() => _directory.Dispose();

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 9, 9)]
    [InlineData(0, MaxBucket, 1L << 26)]
    [InlineData(1, MaxBucket + 1, 1L << 26)]
    public void IsBucket_InsideTheListAndASpan_IsTrue(long start, long end, long count)
    {
        // Act & Assert
        MappedDayLookup.IsBucket(start, end, count).ShouldBeTrue();
    }

    [Theory]
    [InlineData(6, 5, 9)]
    [InlineData(5, 10, 9)]
    [InlineData(0, MaxBucket + 1, 1L << 26)]
    public void IsBucket_ReversedPastTheListOrTooLongForASpan_IsFalse(long start, long end, long count)
    {
        // Act & Assert
        MappedDayLookup.IsBucket(start, end, count).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 0x0000_0000_0000_0000UL)]
    [InlineData(1, 0x0001_0000_0000_0000UL)]
    [InlineData(0x1234, 0x1234_0000_0000_0000UL)]
    [InlineData(0xFFFF, 0xFFFF_0000_0000_0000UL)]
    public void BucketLowKey_Prefix_IsThePrefixThenZeros(int prefix, ulong expected)
    {
        // Act & Assert
        MappedDayLookup.BucketLowKey(prefix).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0x0000_0000_0000_0000UL, 0x0000_FFFF_FFFF_FFFFUL)]
    [InlineData(0x0001_0000_0000_0000UL, 0x0001_FFFF_FFFF_FFFFUL)]
    [InlineData(0x1234_0000_0000_0000UL, 0x1234_FFFF_FFFF_FFFFUL)]
    [InlineData(0xFFFF_0000_0000_0000UL, 0xFFFF_FFFF_FFFF_FFFFUL)]
    public void BucketHighKey_LowKey_IsThePrefixThenOnes(ulong lowKey, ulong expected)
    {
        // Act & Assert
        MappedDayLookup.BucketHighKey(lowKey).ShouldBe(expected);
    }
}
