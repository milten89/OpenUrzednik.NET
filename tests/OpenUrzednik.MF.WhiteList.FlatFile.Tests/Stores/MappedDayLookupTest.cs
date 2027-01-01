using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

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

    // A bucket of the prefix 0x1234: three hashes with the key (the first eight bytes) K + 5, which only their last byte tells apart
    // (1, 3, 5), then one with the key K + 9.
    private static byte[] Bucket(out ulong lowKey, out ulong highKey)
    {
        lowKey = MappedDayLookup.BucketLowKey(0x1234);
        highKey = MappedDayLookup.BucketHighKey(lowKey);
        var bucket = new byte[4 * WhiteListFlatFileHash.Size];
        Hash(bucket, 0, lowKey + 5, 1);
        Hash(bucket, 1, lowKey + 5, 3);
        Hash(bucket, 2, lowKey + 5, 5);
        Hash(bucket, 3, lowKey + 9, 2);
        return bucket;
    }

    private static void Hash(byte[] bucket, int index, ulong key, byte last)
    {
        var hash = bucket.AsSpan(index * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(hash, key);
        hash[WhiteListFlatFileHash.Size - 1] = last;
    }

    private static byte[] HashOf(ulong key, byte last)
    {
        var bucket = new byte[WhiteListFlatFileHash.Size];
        Hash(bucket, 0, key, last);
        return bucket;
    }

    [Theory]
    [InlineData(5UL, 1)]
    [InlineData(5UL, 3)]
    [InlineData(5UL, 5)]
    [InlineData(9UL, 2)]
    public void Search_HashOfTheBucket_IsTrue(ulong keyOffset, byte last)
    {
        // Arrange
        var bucket = Bucket(out var lowKey, out var highKey);

        // Act & Assert
        MappedDayLookup.Search(bucket, WhiteListFlatFileHash.FromBytes(HashOf(lowKey + keyOffset, last)), lowKey, highKey).ShouldBeTrue();
    }

    [Theory]
    [InlineData(5UL, 0)]
    [InlineData(5UL, 2)]
    [InlineData(5UL, 4)]
    [InlineData(5UL, 6)]
    [InlineData(9UL, 1)]
    [InlineData(9UL, 3)]
    [InlineData(0UL, 1)]
    [InlineData(7UL, 1)]
    [InlineData(20UL, 1)]
    public void Search_HashNotInTheBucket_IsFalse(ulong keyOffset, byte last)
    {
        // Arrange
        var bucket = Bucket(out var lowKey, out var highKey);

        // Act & Assert
        MappedDayLookup.Search(bucket, WhiteListFlatFileHash.FromBytes(HashOf(lowKey + keyOffset, last)), lowKey, highKey).ShouldBeFalse();
    }
}
