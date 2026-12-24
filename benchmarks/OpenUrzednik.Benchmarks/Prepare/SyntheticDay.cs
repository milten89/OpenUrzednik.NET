using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Prepare;

/// <summary>
/// Writes a synthetic day in the ministry's JSON layout, of the real file's shape and size: random 64-byte hashes, sorted and without
/// duplicates, in each list (3,349,272 active and 349,067 exempt at scale 1), 1,510 valid masks and 5,000 rounds. A seeded
/// <see cref="Random"/> makes the same seed give the same bytes on every runtime. The hashes aren't real ones: they are random bytes,
/// like the ministry's SHA-512 digests, so lookups, sizes and compression behave the same.
/// </summary>
internal static class SyntheticDay
{
    internal const long FullActiveCount = 3_349_272;
    internal const long FullExemptCount = 349_067;
    internal const int MaskCount = 1_510;
    internal const int TransformationCount = 5_000;

    // A fixed day: the decoder checks the header's date against the day asked for, not against today.
    internal static readonly DateOnly Day = new(2026, 11, 20);

    // Four spaces, the hash and ",\n": 136 bytes per hash, the real file's size per hash (501,913,574 bytes for 3,690,161 hashes).
    private static readonly byte[] Indent = Encoding.ASCII.GetBytes("    ");
    private static readonly byte[] HexDigits = Encoding.ASCII.GetBytes("0123456789abcdef");

    /// <summary>Writes the JSON and returns its SHA-512 (the content of the <c>.sha512sum</c> entry).</summary>
    internal static byte[] WriteJson(string path, int seed, double scale, out long activeCount, out long exemptCount)
    {
        activeCount = Math.Max(1, (long)(FullActiveCount * scale));
        exemptCount = Math.Max(1, (long)(FullExemptCount * scale));
        var random = new Random(seed);
        var active = SortedHashes(random, activeCount);
        var exempt = SortedHashes(random, exemptCount);
        var masks = Masks(random);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var writer = new HashingWriter(file, sha);
            writer.Write("{\n    \"naglowek\": {\n        \"dataGenerowaniaDanych\": \"" + Day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                + "\",\n        \"liczbaTransformacji\": \"" + TransformationCount.ToString(CultureInfo.InvariantCulture)
                + "\",\n        \"schemat\": \"RRRRMMDDNNNNNNNNNNBBBBBBBBBBBBBBBBBBBBBBBBBB\"\n    },\n");
            WriteList(writer, "skrotyPodatnikowCzynnych", active);
            writer.Write(",\n");
            WriteList(writer, "skrotyPodatnikowZwolnionych", exempt);
            writer.Write(",\n    \"maski\": [\n");
            for (var i = 0; i < masks.Length; i++)
                writer.Write("        \"" + masks[i] + (i + 1 < masks.Length ? "\",\n" : "\"\n"));
            writer.Write("    ]\n}\n");
            writer.Flush();
        }

        return sha.GetHashAndReset();
    }

    /// <summary>The <c>.sha512sum</c> line, GNU format: 128 lowercase hex digits, two spaces, the name, a line feed.</summary>
    internal static string ChecksumLine(byte[] sha512, string jsonName)
    {
        var text = new StringBuilder(200);
        foreach (var b in sha512)
            text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        return text.Append("  ").Append(jsonName).Append('\n').ToString();
    }

    /// <summary>
    /// <paramref name="count"/> random hashes in ascending byte order, in one flat array (64 bytes each): a bucket sort by the 16-bit
    /// prefix, then a sort of each bucket (about 51 hashes at scale 1).
    /// </summary>
    internal static byte[] SortedHashes(Random random, long count)
    {
        var raw = new byte[count * WhiteListFlatFileHash.Size];
        random.NextBytes(raw);
        var starts = BucketStarts(raw, count);
        var sorted = ScatterByPrefix(raw, count, starts);
        SortBuckets(sorted, starts);
        return sorted;
    }

    // starts[p] is the first hash of the bucket with the 16-bit prefix p; starts[65536] is the count.
    private static int[] BucketStarts(byte[] raw, long count)
    {
        const int size = WhiteListFlatFileHash.Size;
        var starts = new int[65537];
        for (long i = 0; i < count; i++)
            starts[((raw[i * size] << 8) | raw[(i * size) + 1]) + 1]++;
        for (var p = 1; p < starts.Length; p++)
            starts[p] += starts[p - 1];
        return starts;
    }

    // Copies each hash into its prefix bucket, keeping the buckets' order unsorted inside.
    private static byte[] ScatterByPrefix(byte[] raw, long count, int[] starts)
    {
        const int size = WhiteListFlatFileHash.Size;
        var sorted = new byte[raw.Length];
        var next = (int[])starts.Clone();
        for (long i = 0; i < count; i++)
        {
            var prefix = (raw[i * size] << 8) | raw[(i * size) + 1];
            Buffer.BlockCopy(raw, (int)(i * size), sorted, next[prefix]++ * size, size);
        }

        return sorted;
    }

    // Sorts every bucket of two or more hashes, reusing one pair of scratch arrays.
    private static void SortBuckets(byte[] sorted, int[] starts)
    {
        var bucket = Array.Empty<byte>();
        var order = Array.Empty<int>();
        for (var p = 0; p < 65536; p++)
        {
            var length = starts[p + 1] - starts[p];
            if (length < 2)
                continue;
            if (order.Length < length)
            {
                order = new int[length * 2];
                bucket = new byte[length * 2 * WhiteListFlatFileHash.Size];
            }

            SortBucket(sorted, starts[p], length, bucket, order);
        }
    }

    // Sorts one prefix bucket of `sorted` (hashes start .. start + length) in place, through the scratch arrays.
    private static void SortBucket(byte[] sorted, int start, int length, byte[] bucket, int[] order)
    {
        const int size = WhiteListFlatFileHash.Size;
        Buffer.BlockCopy(sorted, start * size, bucket, 0, length * size);
        for (var i = 0; i < length; i++)
            order[i] = i;
        Array.Sort(order, 0, length, Comparer<int>.Create((a, b) => bucket.AsSpan(a * size, size).SequenceCompareTo(bucket.AsSpan(b * size, size))));
        for (var i = 0; i < length; i++)
        {
            Buffer.BlockCopy(bucket, order[i] * size, sorted, (start + i) * size, size);
            if (i > 0 && bucket.AsSpan(order[i] * size, size).SequenceEqual(bucket.AsSpan(order[i - 1] * size, size)))
                throw new InvalidOperationException("Two random hashes are equal (a chance of about 2^-500): run prepare with another --seed.");
        }
    }

    // 26 characters: "XX", an 8-digit bank number, then Y (copied from the account) and X (left as is), as the ministry's masks.
    private static string[] Masks(Random random)
    {
        var masks = new string[MaskCount];
        for (var i = 0; i < masks.Length; i++)
        {
            var bank = random.Next(10_000_000, 99_999_999).ToString(CultureInfo.InvariantCulture);
            var copied = random.Next(4, 17);
            masks[i] = "XX" + bank + new string('Y', copied) + new string('X', 16 - copied);
        }

        return masks;
    }

    private static void WriteList(HashingWriter writer, string name, byte[] hashes)
    {
        writer.Write("    \"" + name + "\": [\n");
        var line = new byte[Indent.Length + 2 + 128 + 2];
        Indent.CopyTo(line, 0);
        line[Indent.Length] = (byte)'"';
        line[Indent.Length + 129] = (byte)'"';
        var count = hashes.Length / WhiteListFlatFileHash.Size;
        for (var i = 0; i < count; i++)
        {
            for (var b = 0; b < WhiteListFlatFileHash.Size; b++)
            {
                var value = hashes[(i * WhiteListFlatFileHash.Size) + b];
                line[Indent.Length + 1 + (2 * b)] = HexDigits[value >> 4];
                line[Indent.Length + 2 + (2 * b)] = HexDigits[value & 15];
            }

            var last = i + 1 == count;
            line[Indent.Length + 130] = last ? (byte)'\n' : (byte)',';
            line[Indent.Length + 131] = (byte)'\n';
            writer.Write(line, last ? line.Length - 1 : line.Length);
        }

        writer.Write("    ]");
    }

    /// <summary>Writes to the file and the hash at once.</summary>
    private sealed class HashingWriter(Stream stream, IncrementalHash sha)
    {
        private readonly byte[] _buffer = new byte[1 << 20];
        private int _length;

        internal void Write(string text) => Write(Encoding.ASCII.GetBytes(text), Encoding.ASCII.GetByteCount(text));

        internal void Write(byte[] bytes, int count)
        {
            if (_length + count > _buffer.Length)
                Flush();
            Buffer.BlockCopy(bytes, 0, _buffer, _length, count);
            _length += count;
        }

        internal void Flush()
        {
            sha.AppendData(_buffer, 0, _length);
            stream.Write(_buffer, 0, _length);
            _length = 0;
        }
    }
}
