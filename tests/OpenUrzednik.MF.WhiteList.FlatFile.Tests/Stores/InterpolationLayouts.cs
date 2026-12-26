using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

/// <summary>
/// Lists of hashes that make an interpolation search (#481) hard, for the store contract's lookups: where the keys (the first eight
/// bytes) lie in a prefix's bucket, and how many hashes share one. Each layout has its hashes, which the day's two lists share, and the
/// hashes absent from it that probe the edges of its buckets.
/// </summary>
internal static class InterpolationLayouts
{
    internal const string EvenlySpread = "evenly spread";
    internal const string Skewed = "skewed";
    internal const string EqualKeys = "equal keys";
    internal const string TinyBuckets = "tiny buckets";
    internal const string FirstAndLastBucket = "first and last bucket";

    // The bits of a key after the 16-bit prefix.
    private const ulong BucketWidth = 1UL << 48;

    /// <summary>The hashes of <paramref name="layout"/>.</summary>
    internal static byte[][] Hashes(string layout)
    {
        switch (layout)
        {
            case EvenlySpread:
                // 300 hashes in the bucket of 0x1234, keys the same distance apart.
                return Enumerable.Range(0, 300).Select(i => Hash(Bucket(0x1234) + ((ulong)i * (BucketWidth / 300)))).ToArray();
            case Skewed:
                // 150 keys one apart at the bucket's start, then one in the middle and one at the end: a line between the bucket's
                // bounds puts every key but the last two at its start.
                return Enumerable.Range(0, 150).Select(i => Hash(Bucket(0x2222) + (ulong)i))
                    .Append(Hash(Bucket(0x2222) + (BucketWidth / 2)))
                    .Append(Hash(Bucket(0x2222) + BucketWidth - 1))
                    .ToArray();
            case EqualKeys:
                // 100 hashes with one key, told apart by their ninth and tenth bytes, and one hash with the next key below and above.
                var key = Bucket(0x3333) + 0x1234_5678;
                return Enumerable.Range(0, 100).Select(i => Hash(key, (ushort)(i + 1)))
                    .Append(Hash(key - 1, ushort.MaxValue))
                    .Append(Hash(key + 1))
                    .ToArray();
            case TinyBuckets:
                // The lowest and the highest hash, a bucket of one hash, a bucket of two.
                return
                [
                    new byte[WhiteListFlatFileHash.Size],
                    Enumerable.Repeat(byte.MaxValue, WhiteListFlatFileHash.Size).ToArray(),
                    Hash(Bucket(0x0100) + 5),
                    Hash(Bucket(0x0200) + 7),
                    Hash(Bucket(0x0200) + 9, 3),
                ];
            case FirstAndLastBucket:
                // 20 hashes in the first bucket from the lowest possible one up, and 20 in the last bucket up to the highest.
                return Enumerable.Range(0, 20).Select(i => Hash((ulong)i * (BucketWidth / 20)))
                    .Concat(Enumerable.Range(0, 20).Select(i => i == 19
                        ? Enumerable.Repeat(byte.MaxValue, WhiteListFlatFileHash.Size).ToArray()
                        : Hash(Bucket(0xFFFF) + ((ulong)i * (BucketWidth / 20)))))
                    .ToArray();
            default:
                throw new ArgumentOutOfRangeException(nameof(layout), layout, "No such layout.");
        }
    }

    /// <summary>The hashes of the edges of the buckets of <paramref name="layout"/>, and of an empty bucket next to them.</summary>
    internal static byte[][] Absent(string layout)
    {
        var prefixes = Hashes(layout).Select(hash => (ushort)((hash[0] << 8) | hash[1])).Distinct().ToList();
        var empty = (ushort)(prefixes.Max() == ushort.MaxValue ? prefixes.Min() + 1 : prefixes.Max() + 1);
        return prefixes.Append(empty)
            .SelectMany(prefix => new[]
            {
                // The lowest, a middle and the highest key the bucket can hold.
                Hash(Bucket(prefix)), Hash(Bucket(prefix) + (BucketWidth / 2), 1), Hash(Bucket(prefix) + BucketWidth - 1, ushort.MaxValue),
            })
            .ToArray();
    }

    private static ulong Bucket(ushort prefix) => (ulong)prefix << 48;

    // A hash with the key as its first eight bytes (big-endian) and the tail as its ninth and tenth, the rest zeros.
    private static byte[] Hash(ulong key, ushort tail = 0)
    {
        var hash = new byte[WhiteListFlatFileHash.Size];
        BinaryPrimitives.WriteUInt64BigEndian(hash, key);
        BinaryPrimitives.WriteUInt16BigEndian(hash.AsSpan(8), tail);
        return hash;
    }
}
