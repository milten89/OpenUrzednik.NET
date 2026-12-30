using System.Security.Cryptography;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.TestCommon;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Days to import into a hot store: the ministry's test day (<c>valid.7z</c>, 21.11.2019) and synthetic days of
/// <see cref="FlatFileSamples.SampleDay"/> with chosen lists, plus a plain reference of the hash chain to compute expected hashes.
/// </summary>
internal static class StoreDays
{
    /// <summary>The ministry's test day, decoded from <c>valid.7z</c> into <paramref name="directory"/>.</summary>
    internal static async Task<WhiteListFlatFileDay> MinistryAsync(TempDirectory directory, string name = "ministry.bin")
    {
        var path = directory.File(name);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var result = await ArchiveDecoder.DecodeAsync(archive, path, ArchiveFixtures.Day, TestContext.Current.CancellationToken);
        result.IsSuccess.ShouldBeTrue();
        return new WhiteListFlatFileDay(path, result.Value);
    }

    /// <summary>
    /// A copy of the ministry's test day file of its own in <paramref name="directory"/> (the lookups' tests damage it), with both of its
    /// lists.
    /// </summary>
    internal static async Task<(string Path, List<WhiteListFlatFileHash> Active, List<WhiteListFlatFileHash> Exempt)> MinistryCopyAsync(TempDirectory directory)
    {
        using var day = await MinistryAsync(directory, "day-" + Guid.NewGuid().ToString("N") + ".bin");
        using var activeReader = day.OpenActive();
        using var exemptReader = day.OpenExempt();
        var active = (await ReadAllAsync(activeReader, 8)).Select(Hash).ToList();
        var exempt = (await ReadAllAsync(exemptReader, 8)).Select(Hash).ToList();
        var path = directory.File("copy-" + Guid.NewGuid().ToString("N") + ".bin");
        File.Copy(day.CurrentPath, path);
        return (path, active, exempt);
    }

    /// <summary>A day of <see cref="FlatFileSamples.SampleDay"/> with the given hashes (sorted here) and masks.</summary>
    internal static async Task<WhiteListFlatFileDay> SyntheticAsync(TempDirectory directory, byte[][] active, byte[][] exempt, string name = "synthetic.bin",
        int rounds = 5000, params string[] masks)
    {
        var path = directory.File(name);
        var json = MinistryJson(Sorted(active), Sorted(exempt), header: Header(rounds: "\"" + rounds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\""),
            masks: Masks(masks));
        var info = await DecodeAsync(json, path);
        return new WhiteListFlatFileDay(path, info);
    }

    /// <summary>The hash of 64 bytes.</summary>
    internal static WhiteListFlatFileHash Hash(byte[] bytes) => WhiteListFlatFileHash.FromBytes(bytes);

    /// <summary>
    /// The hash chain as the ministry's specification writes it: <paramref name="rounds"/> rounds of SHA-512 over the lowercase hex of
    /// the previous round, from the ASCII of <paramref name="message"/>; the last digest's bytes.
    /// </summary>
    internal static byte[] ReferenceChain(string message, int rounds) => ReferenceChain(Encoding.ASCII.GetBytes(message), rounds);

    /// <summary>The same chain from the bytes of <paramref name="message"/>.</summary>
    internal static byte[] ReferenceChain(byte[] message, int rounds)
    {
        var digest = SHA512.HashData(message);
        for (var round = 1; round < rounds; round++)
            digest = SHA512.HashData(Encoding.ASCII.GetBytes(Hex(digest)));
        return digest;
    }

    /// <summary>The hashes in ascending byte order, the order of a day's lists.</summary>
    internal static byte[][] Sorted(byte[][] hashes)
        => hashes.OrderBy(hash => hash, Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b))).ToArray();
}
