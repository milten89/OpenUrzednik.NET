#if NET
using System.Runtime.Intrinsics;
using System.Security.Cryptography;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
using OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512;
using OpenUrzednik.TestCommon;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.MultiBuffer;

// The multi-buffer SHA-512 of the mask candidates (#478), .NET only. Two kinds of tests per pass:
// - The software-or-hardware tests (a few rounds) force each width on every CPU: Vector512 and Vector256 compute in software where the
//   CPU lacks them, so they check this code, and kill its mutants, on any machine, whatever vectors the CI runner has.
// - The hardware tests (the CAVP vectors, the ministry's 17 pairs at 5,000 rounds, the property) run a width only where the CPU has it
//   in hardware, the path the package takes there (Assert.SkipUnless says which CPU feature is missing). Stryker.NET skips them: they
//   would kill no mutant the software tests leave, and would only make the shard's time depend on the runner's CPU.
public sealed partial class MultiBufferSha512Test
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 100;
    private const ulong FixedSeed = 478;

    // The reason a hardware test is skipped under Stryker.NET (see the class comment).
    private const string SkippedUnderStryker = "Under Stryker.NET: the software tests kill the mutants on any CPU; this hardware test would only make the shard's time depend on the runner's CPU.";

    // NIST's CAVP SHA-512 vectors (CavpVectors) whose message fits one block: message length in bits, message, digest.
    private static readonly Dictionary<int, (byte[] Message, string Digest)> Cavp = CavpVectors.Load(FusedSha512.MaxTailInOneBlock);

    private static readonly int[] Widths = [MultiBufferSha512.Lanes512, MultiBufferSha512.Lanes256];

    /// <summary>Each width with each lane count (3 rounds), and the full width with 1 and 2 rounds.</summary>
    public static TheoryData<int, int, int> LaneCounts()
    {
        var data = new TheoryData<int, int, int>();
        foreach (var width in Widths)
        {
            for (var count = 1; count <= width; count++)
                data.Add(width, count, 3);
            data.Add(width, width, 1);
            data.Add(width, width, 2);
        }

        return data;
    }

    /// <summary>
    /// Each width with message lengths from none to the most one block holds with its padding (111), each side of the 64-byte half,
    /// one round, and the shortest and longest with two.
    /// </summary>
    public static TheoryData<int, int, int> BlockBoundaries()
    {
        var data = new TheoryData<int, int, int>();
        foreach (var width in Widths)
        {
            foreach (var length in new[] { 0, 1, 18, 55, 56, 63, 64, 110, 111 })
                data.Add(width, length, 1);
            data.Add(width, 0, 2);
            data.Add(width, 111, 2);
        }

        return data;
    }

    /// <summary>Each width with the message length in bits of each CAVP one-block vector.</summary>
    public static TheoryData<int, int> CavpCases()
    {
        var data = new TheoryData<int, int>();
        foreach (var width in Widths)
        {
            foreach (var bits in Cavp.Keys.OrderBy(bits => bits))
                data.Add(width, bits);
        }

        return data;
    }

    // Skips the test unless the CPU runs the pass of `width` lanes in hardware, as the package does there.
    private static void SkipUnlessHardware(int width)
    {
        if (width == MultiBufferSha512.Lanes512)
            Assert.SkipUnless(Vector512.IsHardwareAccelerated, "This CPU has no hardware Vector512 (AVX-512): the package doesn't run 8 lanes here; the software tests cover the code.");
        else
            Assert.SkipUnless(Vector256.IsHardwareAccelerated, "This CPU has no hardware Vector256 (AVX2): the package doesn't run 4 lanes here; the software tests cover the code.");
    }

    // One pass of `width` lanes over `count` messages of `length` bytes, one after another in `messages`.
    private static byte[][] Pass(int width, byte[] messages, int length, int count, int rounds)
    {
        var hashes = new WhiteListFlatFileHash[count];
        if (width == MultiBufferSha512.Lanes512)
            MultiBufferSha512.Compute512(messages, length, rounds, hashes);
        else
            MultiBufferSha512.Compute256(messages, length, rounds, hashes);
        return hashes.Select(Bytes).ToArray();
    }

    // `count` messages of `length` bytes, joined: bytes that differ from position to position and from message to message (and from
    // the 0x80 padding byte), so a lane that hashes another lane's bytes, or a byte twice, gives another digest.
    private static byte[] Messages(int count, int length)
    {
        var bytes = new byte[count * length];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)((i * 31) + (i / Math.Max(length, 1) * 17) + 7);
        return bytes;
    }

    private static byte[] Message(byte[] messages, int length, int index) => messages.AsSpan(index * length, length).ToArray();

    // The chain the specification writes (StoreDays.ReferenceChain, the BCL's SHA-512) and FusedSha512's, which must agree.
    private static string Expected(byte[] message, int rounds)
    {
        var fused = new byte[WhiteListFlatFileHash.Size];
        FusedSha512.Compute(message, rounds, fused);
        var reference = rounds == 1 ? SHA512.HashData(message) : StoreDays.ReferenceChain(message, rounds);
        Hex(fused).ShouldBe(Hex(reference));
        return Hex(reference);
    }

    // The 17 pairs' first messages (a virtual account's as the day's one mask shows it), each pair's list of the ministry's day, and the
    // day's rounds.
    private static async Task<(byte[] Messages, List<HashSet<string>> Lists, int Rounds)> MinistryChainsAsync()
    {
        using var directory = new TempDirectory();
        using var day = await StoreDays.MinistryAsync(directory);
        using var active = day.OpenActive();
        using var exempt = day.OpenExempt();
        var activeHashes = (await ReadAllAsync(active, 32)).Select(Hex).ToHashSet();
        var exemptHashes = (await ReadAllAsync(exempt, 32)).Select(Hex).ToHashSet();
        var messages = new List<byte>();
        var lists = new List<HashSet<string>>();
        foreach (var pair in MinistryTestPairs.All)
        {
            var prefix = Encoding.ASCII.GetBytes("20191121" + pair.Nip);
            if (pair.VirtualAccount)
            {
                messages.AddRange(MaskCandidates.Messages(day.Masks, pair.Account, prefix, out var count));
                count.ShouldBe(1);
            }
            else
            {
                messages.AddRange(Encoding.ASCII.GetBytes("20191121" + pair.Nip + pair.Account));
            }

            lists.Add(pair.Status == VatStatus.Active ? activeHashes : exemptHashes);
        }

        return (messages.ToArray(), lists, day.TransformationCount);
    }

    // The property's check of one pass of `width` lanes: 1 to `width` messages of up to 111 bytes, each lane's a rotation of the
    // random data with its own bytes changed, and 1 to 3 rounds.
    private static void CheckRandomPass(int width, byte[] data, byte countSeed, byte roundsSeed)
    {
        var count = 1 + (countSeed % width);
        var length = Math.Min(data.Length, FusedSha512.MaxTailInOneBlock);
        var rounds = 1 + (roundsSeed % 3);
        var messages = new byte[count * length];
        for (var lane = 0; lane < count; lane++)
        {
            for (var i = 0; i < length; i++)
                messages[(lane * length) + i] = (byte)(data[(lane + i) % length] ^ lane);
        }

        var hashes = Pass(width, messages, length, count, rounds);
        hashes.Select(Hex).ShouldBe(Enumerable.Range(0, count).Select(i => Expected(Message(messages, length, i), rounds)));
    }

    private static byte[] Bytes(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        return bytes;
    }
}
#endif
