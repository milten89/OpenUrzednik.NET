using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using SharpCompress.Crypto;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The 7z fixtures (<c>Fixtures/</c>, built by <c>generate_archives.py</c> from the ministry's test JSON of 21.11.2019; provenance in
/// <c>Fixtures/PROVENANCE.md</c>), embedded in the test assembly, and helpers to damage them.
/// </summary>
internal static class ArchiveFixtures
{
    /// <summary>The day of the ministry's test data, in the archive's entry names and the JSON's header.</summary>
    internal static readonly DateOnly Day = new(2019, 11, 21);

    /// <summary>The JSON's counts: 15 active and 2 exempt hashes, 1 mask, 5,000 rounds.</summary>
    internal const int ActiveCount = 15;

    internal const int ExemptCount = 2;

    /// <summary>The size of the ministry's test JSON in bytes.</summary>
    internal const int JsonLength = 2818;

    internal const string Mask = "XX10205561YYYYXXXXXXXXXXXX";

    /// <summary>The SHA-512 of the ministry's test JSON (its <c>.sha512sum</c> in <c>valid.7z</c>).</summary>
    internal const string JsonSha512 =
        "578111d227c44abc5b9fcd3424cb614a0a78fd2c6513f38f856d0e7bc486cbbe2a631a925ceacdd12332aeac089f55749cc7f67de627642ed8aed60408f849aa";

    /// <summary>The SHA-512 the archives with a wrong checksum declare: that of <c>"not the flat file's JSON"</c>.</summary>
    internal const string WrongSha512 =
        "ac28977589312700a5c6d23548da84f750a404e1a6d9adcf4d862c4b6e3b7521ea92d8b902035bfe5180761076a387e25dcff25a943d3193d6f88e406bc059c3";

    /// <summary>The bytes of a fixture, e.g. <c>valid.7z</c>.</summary>
    internal static byte[] Bytes(string name)
    {
        using var resource = typeof(ArchiveFixtures).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"No embedded fixture {name}.");
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The offset of the next header (the archive's file list) from the archive's start.</summary>
    internal static int NextHeaderStart(byte[] archive)
        => SevenZipStartHeader.Length + (int)BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(12));

    /// <summary>Recomputes the next header's CRC and then the start header's, after a test changed the next header.</summary>
    internal static void FixCrcs(byte[] archive)
    {
        var start = NextHeaderStart(archive);
        var size = (int)BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(20));
        BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(28), Crc32Stream.Compute(Crc32Stream.DEFAULT_POLYNOMIAL, Crc32Stream.DEFAULT_SEED, archive.AsSpan(start, size)));
        FixStartHeaderCrc(archive);
    }

    /// <summary>The archive with its next header (at the end) replaced, and the start header's size and both CRCs to match.</summary>
    internal static byte[] WithNextHeader(byte[] archive, byte[] nextHeader)
    {
        var start = NextHeaderStart(archive);
        var changed = new byte[start + nextHeader.Length];
        archive.AsSpan(0, start).CopyTo(changed);
        nextHeader.CopyTo(changed, start);
        BinaryPrimitives.WriteUInt64LittleEndian(changed.AsSpan(20), (ulong)nextHeader.Length);
        FixCrcs(changed);
        return changed;
    }

    /// <summary>The next header (at the end of the archive).</summary>
    internal static byte[] NextHeader(byte[] archive)
        => archive.AsSpan(NextHeaderStart(archive), (int)BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(20))).ToArray();

    /// <summary>Recomputes the start header's CRC, after a test changed bytes 12 to 31.</summary>
    internal static void FixStartHeaderCrc(byte[] archive)
        => BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(8), Crc32Stream.Compute(Crc32Stream.DEFAULT_POLYNOMIAL, Crc32Stream.DEFAULT_SEED, archive.AsSpan(12, 20)));
}
