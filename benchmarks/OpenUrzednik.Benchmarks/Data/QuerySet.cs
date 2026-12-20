using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Data;

/// <summary>
/// The known answers of a data set (<c>queries.bin</c>): hashes drawn from each list (hits) and random hashes confirmed absent from
/// both (misses). Every store and lookup benchmark is checked against them; groups of <see cref="CandidateCount"/> misses stand for
/// the worst case of a virtual account, every mask candidate a miss.
/// </summary>
internal sealed class QuerySet
{
    /// <summary>The exact hash and at most 23 mask candidates (ADR-0027).</summary>
    internal const int CandidateCount = 24;

    private static readonly byte[] Magic = [0x4F, 0x55, 0x4E, 0x51]; // "OUNQ"

    internal QuerySet(WhiteListFlatFileHash[] activeHits, WhiteListFlatFileHash[] exemptHits, WhiteListFlatFileHash[] misses)
    {
        ActiveHits = activeHits;
        ExemptHits = exemptHits;
        Misses = misses;
    }

    internal WhiteListFlatFileHash[] ActiveHits { get; }

    internal WhiteListFlatFileHash[] ExemptHits { get; }

    internal WhiteListFlatFileHash[] Misses { get; }

    /// <summary>How many whole groups of candidates the misses make.</summary>
    internal int CandidateGroups => Misses.Length / CandidateCount;

    internal ReadOnlySpan<WhiteListFlatFileHash> Candidates(int group) => Misses.AsSpan(group * CandidateCount, CandidateCount);

    internal static QuerySet Load(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"{path} is missing: run prepare again.");

        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 16 || !bytes.AsSpan(0, 4).SequenceEqual(Magic))
            throw new InvalidOperationException($"{path} isn't a query file: run prepare again.");

        var activeCount = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
        var exemptCount = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        var missCount = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        if (bytes.Length != 16 + ((long)(activeCount + exemptCount + missCount) * WhiteListFlatFileHash.Size))
            throw new InvalidOperationException($"{path} has the wrong length: run prepare again.");

        var offset = 16;
        return new QuerySet(Read(bytes, ref offset, activeCount), Read(bytes, ref offset, exemptCount), Read(bytes, ref offset, missCount));
    }

    internal void Save(string path)
    {
        var bytes = new byte[16 + ((ActiveHits.Length + ExemptHits.Length + Misses.Length) * WhiteListFlatFileHash.Size)];
        Magic.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), ActiveHits.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), ExemptHits.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), Misses.Length);
        var offset = 16;
        foreach (var list in new[] { ActiveHits, ExemptHits, Misses })
        {
            foreach (var hash in list)
            {
                hash.CopyTo(bytes.AsSpan(offset));
                offset += WhiteListFlatFileHash.Size;
            }
        }

        File.WriteAllBytes(path, bytes);
    }

    private static WhiteListFlatFileHash[] Read(byte[] bytes, ref int offset, int count)
    {
        var hashes = new WhiteListFlatFileHash[count];
        for (var i = 0; i < count; i++)
        {
            hashes[i] = WhiteListFlatFileHash.FromBytes(bytes.AsSpan(offset, WhiteListFlatFileHash.Size));
            offset += WhiteListFlatFileHash.Size;
        }

        return hashes;
    }
}
