using System.Text;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Synthetic flat-file data for the unit tests: random 64-byte hashes from a seeded <see cref="Faker"/> (never real ones; the ministry's
/// test pairs come with the archive fixtures of #449 and #450), the ministry's JSON layout around them, and binary day files built by
/// the decoder.
/// </summary>
internal static class FlatFileSamples
{
    internal const string ActiveName = "skrotyPodatnikowCzynnych";
    internal const string ExemptName = "skrotyPodatnikowZwolnionych";
    internal const string Mask = "XX10101423YYYYYYYYYYYYYYYY";

    internal static readonly DateOnly SampleDay = new(2026, 12, 12);

    /// <summary>Distinct random hashes in ascending byte order.</summary>
    internal static byte[][] SortedHashes(Faker faker, int count)
    {
        var hashes = new SortedSet<byte[]>(Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b)));
        while (hashes.Count < count)
            hashes.Add(faker.Random.Bytes(WhiteListFlatFileHash.Size));
        return hashes.ToArray();
    }

    /// <summary>A hash of 64 zero bytes with the given bytes set.</summary>
    internal static byte[] HashOf(params (int Index, byte Value)[] bytes)
    {
        var hash = new byte[WhiteListFlatFileHash.Size];
        foreach (var (index, value) in bytes)
            hash[index] = value;
        return hash;
    }

    /// <summary>The hash one above (<paramref name="step"/> 1) or one below (-1) as a 512-bit big-endian number, wrapping around at the ends.</summary>
    internal static byte[] Neighbour(byte[] hash, int step)
    {
        var next = (byte[])hash.Clone();
        for (var i = next.Length - 1; i >= 0; i--)
        {
            var carries = next[i] == (step > 0 ? byte.MaxValue : byte.MinValue);
            next[i] = unchecked((byte)(next[i] + step));
            if (!carries)
                break;
        }

        return next;
    }

    /// <summary>A valid mask, a different one for each index up to 99,999,999: its digits are the index.</summary>
    internal static string MaskOf(int index) => "XX" + index.ToString("D8", System.Globalization.CultureInfo.InvariantCulture) + "YYYYYYYYYYYYYYYY";

    internal static string Hex(byte[] bytes)
    {
        var text = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes)
            text.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        return text.ToString();
    }

    internal static string Header(string date = "\"20261212\"", string rounds = "\"5000\"")
        => "{\"dataGenerowaniaDanych\":" + date + ",\"liczbaTransformacji\":" + rounds + ",\"schemat\":\"PPUSL\"}";

    internal static string List(IEnumerable<byte[]> hashes) => "[" + string.Join(",", hashes.Select(hash => "\"" + Hex(hash) + "\"")) + "]";

    internal static string Masks(params string[] masks) => "[" + string.Join(",", masks.Select(mask => "\"" + mask + "\"")) + "]";

    internal static string Document(params (string Name, string Value)[] properties)
        => "{" + string.Join(",", properties.Select(property => "\"" + property.Name + "\":" + property.Value)) + "}";

    internal static string MinistryJson(IEnumerable<byte[]> active, IEnumerable<byte[]> exempt, string? header = null, string? masks = null)
        => Document(("naglowek", header ?? Header()), (ActiveName, List(active)), (ExemptName, List(exempt)), ("maski", masks ?? Masks(Mask)));

    internal static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));

    /// <summary>Decodes the JSON into a binary day file; the decode must succeed.</summary>
    internal static async Task<BinaryDayInfo> DecodeAsync(string json, string path)
    {
        using var stream = Stream(json);
        var result = await JsonDayDecoder.DecodeAsync(stream, path, SampleDay, TestContext.Current.CancellationToken);
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        return result.Value;
    }

    /// <summary>Reads a whole list through a reader, in batches of the given size.</summary>
    internal static async Task<List<byte[]>> ReadAllAsync(WhiteListFlatFileHashReader reader, int batch)
    {
        var hashes = new List<byte[]>();
        var buffer = new WhiteListFlatFileHash[batch];
        int read;
        while ((read = await reader.ReadAsync(buffer, TestContext.Current.CancellationToken)) != 0)
        {
            for (var i = 0; i < read; i++)
            {
                var bytes = new byte[WhiteListFlatFileHash.Size];
                buffer[i].CopyTo(bytes);
                hashes.Add(bytes);
            }
        }

        return hashes;
    }
}
