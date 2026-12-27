using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// SHA-512 (FIPS 180-4) in managed code, fused with the flat file's hash chain (ADR-0027: <c>s = lowercase_hex(SHA-512(UTF-8(s)))</c>):
/// <see cref="HashChain"/>'s implementation on netstandard2.0. On .NET Framework it runs a chain 2.1 times as fast as the fastest
/// provider there (CNG) and 2.3 times as fast as a reused <c>SHA512.Create()</c>, with no allocation (#464's benchmarks, #477).
/// </summary>
/// <remarks>
/// <para>
/// The first round is a plain SHA-512 of a message of any length. Every later round hashes the 128 bytes of lowercase hex of the last
/// digest: exactly one block, followed by a padding block that never changes. So the digest's eight words go straight into the next
/// block's sixteen message words, without bytes in between: each 32-bit half of a word spreads its eight nibbles into eight bytes
/// (three shift-or-mask steps) and becomes ASCII by adding <c>'0'</c>, and 39 more where the nibble is above 9 (<c>'a'</c> - <c>'0'</c>
/// - 10). The padding block's message schedule is a constant, so its 80 round constants include it (<see cref="PaddingKw"/>).
/// </para>
/// <para>
/// It is compiled on every target, so the tests compare it with the BCL's SHA-512 and with the .NET chain in one process, and the
/// mutation shard (net10.0) mutates it. Its tests: FIPS 180-4's examples, a subset of NIST's CAVP vectors, the BCL on random messages
/// and on the block boundaries, and the ministry's test pairs.
/// </para>
/// </remarks>
internal static class FusedSha512
{
    internal const int BlockLength = 128;

    // The most message bytes a last block holds: the 0x80 byte and the 16-byte message length follow them. MultiBufferSha512 takes
    // first messages of at most this length.
    internal const int MaxTailInOneBlock = BlockLength - 1 - 16;

    // FIPS 180-4, section 4.2.3: the round constants (MultiBufferSha512 uses them too).
    internal static readonly ulong[] K =
    [
        0x428a2f98d728ae22, 0x7137449123ef65cd, 0xb5c0fbcfec4d3b2f, 0xe9b5dba58189dbbc, 0x3956c25bf348b538, 0x59f111f1b605d019,
        0x923f82a4af194f9b, 0xab1c5ed5da6d8118, 0xd807aa98a3030242, 0x12835b0145706fbe, 0x243185be4ee4b28c, 0x550c7dc3d5ffb4e2,
        0x72be5d74f27b896f, 0x80deb1fe3b1696b1, 0x9bdc06a725c71235, 0xc19bf174cf692694, 0xe49b69c19ef14ad2, 0xefbe4786384f25e3,
        0x0fc19dc68b8cd5b5, 0x240ca1cc77ac9c65, 0x2de92c6f592b0275, 0x4a7484aa6ea6e483, 0x5cb0a9dcbd41fbd4, 0x76f988da831153b5,
        0x983e5152ee66dfab, 0xa831c66d2db43210, 0xb00327c898fb213f, 0xbf597fc7beef0ee4, 0xc6e00bf33da88fc2, 0xd5a79147930aa725,
        0x06ca6351e003826f, 0x142929670a0e6e70, 0x27b70a8546d22ffc, 0x2e1b21385c26c926, 0x4d2c6dfc5ac42aed, 0x53380d139d95b3df,
        0x650a73548baf63de, 0x766a0abb3c77b2a8, 0x81c2c92e47edaee6, 0x92722c851482353b, 0xa2bfe8a14cf10364, 0xa81a664bbc423001,
        0xc24b8b70d0f89791, 0xc76c51a30654be30, 0xd192e819d6ef5218, 0xd69906245565a910, 0xf40e35855771202a, 0x106aa07032bbd1b8,
        0x19a4c116b8d2d0c8, 0x1e376c085141ab53, 0x2748774cdf8eeb99, 0x34b0bcb5e19b48a8, 0x391c0cb3c5c95a63, 0x4ed8aa4ae3418acb,
        0x5b9cca4f7763e373, 0x682e6ff3d6b2b8a3, 0x748f82ee5defb2fc, 0x78a5636f43172f60, 0x84c87814a1f0ab72, 0x8cc702081a6439ec,
        0x90befffa23631e28, 0xa4506cebde82bde9, 0xbef9a3f7b2c67915, 0xc67178f2e372532b, 0xca273eceea26619c, 0xd186b8c721c0c207,
        0xeada7dd6cde0eb1e, 0xf57d4f7fee6ed178, 0x06f067aa72176fba, 0x0a637dc5a2c898a6, 0x113f9804bef90dae, 0x1b710b35131c471b,
        0x28db77f523047d84, 0x32caab7b40c72493, 0x3c9ebe0a15c9bebc, 0x431d67c49c100d4c, 0x4cc5d4becb3e42b6, 0x597f299cfc657e2a,
        0x5fcb6fab3ad6faec, 0x6c44198c4a475817,
    ];

    // FIPS 180-4, section 5.3.5: the initial hash value.
    internal static readonly ulong[] Iv =
    [
        0x6a09e667f3bcc908, 0xbb67ae8584caa73b, 0x3c6ef372fe94f82b, 0xa54ff53a5f1d36f1,
        0x510e527fade682d1, 0x9b05688c2b3e6c1f, 0x1f83d9abfb41bd6b, 0x5be0cd19137e2179,
    ];

    // K[t] + W[t] of the padding block after a 128-byte message (0x80, zeros, the length 1,024 bits): W[0] = 0x80 << 56, W[15] = 1,024,
    // W[16..80) from them by section 6.4.2's schedule. Precomputed, so no static constructor runs it; every chain of two rounds or more
    // goes through each of them, which the tests against the BCL check.
    internal static readonly ulong[] PaddingKw =
    [
        0xc28a2f98d728ae22, 0x7137449123ef65cd, 0xb5c0fbcfec4d3b2f, 0xe9b5dba58189dbbc, 0x3956c25bf348b538, 0x59f111f1b605d019,
        0x923f82a4af194f9b, 0xab1c5ed5da6d8118, 0xd807aa98a3030242, 0x12835b0145706fbe, 0x243185be4ee4b28c, 0x550c7dc3d5ffb4e2,
        0x72be5d74f27b896f, 0x80deb1fe3b1696b1, 0x9bdc06a725c71235, 0xc19bf174cf692a94, 0x649b69c19ef14ad2, 0xf03e4786384f45f3,
        0x11c1adc68b8cd5b9, 0x240ca1dc77ad9c65, 0x3df12c6f5b2b0295, 0x6a74852aaeb0e883, 0xdcb4cbddcd4a0114, 0x36f988da845153c5,
        0x9b4761d2eea727cb, 0xad33ee6d37b932c2, 0xc143c7fbb90f6167, 0x577487c7d5ef1fd6, 0xe9250da555d6c804, 0x1652326c7c6f319c,
        0x9c73c1308a6abe80, 0xedcb859d96f4174f, 0x05992bbc5302ea46, 0xc0515d8c72d32b21, 0xe27760859b58b01c, 0xbd776eecd97e28bf,
        0xfec461e497d05dfb, 0x8c65848a09b42f15, 0x1d93677302646f8d, 0x71d7625be0029f9b, 0xed8c8b143b918647, 0x5813345c6ddd5e95,
        0x44837edc639f1da6, 0x65309e51db9245d4, 0xa4de07e39af7c84c, 0xea208293cb3b3d17, 0x33abda924feb6a30, 0x8965f30d8a442337,
        0x90808dcdb29ea41b, 0xe2d6d8dad96f92ca, 0xfd690c3258486648, 0xddb95f897e662ce2, 0x6b2b08dcc03f02bc, 0x261c68ddf66cc62c,
        0xa4f0eddd57c1364d, 0xe35537ec1f29acd2, 0x27e70659eef7b721, 0xdabbb3bf5db9f4c8, 0x34436c1241ad0e37, 0x0302752801d6306b,
        0xbf77d7d65bedd8cd, 0xa9871d46c85cd973, 0x5fdbae1fae40e068, 0x468af1bb676f47b0, 0x809520bd379dac58, 0x2766590af071ca9c,
        0xff96fca3577ecade, 0x1c490d6456b3b489, 0xe85734c184192ce6, 0x2ba01930bbb71001, 0xabe1acaf661e43eb, 0x120f3b5f15bf003d,
        0xfd7d4cd1515c8209, 0x9cfa18c629a0c327, 0x7e39ff2d2a3f2fae, 0x2ff0a5398e575356, 0xc9117833006d097e, 0x09d40c7849733ff8,
        0x774d7c8f5f3aa6bd, 0xe04b4161aa09de75,
    ];

    /// <summary>
    /// Computes one chain of <paramref name="rounds"/> rounds (at least 1) from <paramref name="message"/> into the first
    /// <see cref="WhiteListFlatFileHash.Size"/> bytes of <paramref name="digest"/>: one round is the SHA-512 of the message.
    /// </summary>
    internal static void Compute(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
        Span<ulong> state = stackalloc ulong[8];
        Span<ulong> w = stackalloc ulong[80];
        Hash(message, state, w);
        for (var round = 1; round < rounds; round++)
        {
            for (var i = 0; i < 8; i++)
            {
                var word = state[i];
                // Stryker disable once Bitwise : equivalent, >> on a ulong is already the unsigned shift that >>> would make it
                w[2 * i] = HexWord((uint)(word >> 32));
                w[(2 * i) + 1] = HexWord((uint)word);
            }

            Iv.AsSpan().CopyTo(state);
            Compress(state, w);
            CompressPadding(state);
        }

        for (var i = 0; i < 8; i++)
            BinaryPrimitives.WriteUInt64BigEndian(digest.Slice(i * 8), state[i]);
    }

    // The plain SHA-512 of the message into state: its whole blocks, then the last one or two with the padding (section 5.1.2).
    private static void Hash(ReadOnlySpan<byte> message, Span<ulong> state, Span<ulong> w)
    {
        Iv.AsSpan().CopyTo(state);
        var whole = message.Length - (message.Length % BlockLength);
        for (var offset = 0; offset < whole; offset += BlockLength)
        {
            Load(message.Slice(offset, BlockLength), w);
            Compress(state, w);
        }

        // stackalloc memory starts zeroed (no SkipLocalsInit in this project), so the padding's zeros are already there.
        var tail = message.Slice(whole);
        Span<byte> last = stackalloc byte[2 * BlockLength];
        tail.CopyTo(last);
        last[tail.Length] = 0x80;
        var length = tail.Length <= MaxTailInOneBlock ? BlockLength : 2 * BlockLength;

        // The message length in bits is a 128-bit big-endian number; a span's length fits its low 64 bits, the high ones stay zero.
        BinaryPrimitives.WriteUInt64BigEndian(last.Slice(length - 8), (ulong)message.Length * 8);
        for (var offset = 0; offset < length; offset += BlockLength)
        {
            Load(last.Slice(offset, BlockLength), w);
            Compress(state, w);
        }
    }

    private static void Load(ReadOnlySpan<byte> block, Span<ulong> w)
    {
        for (var t = 0; t < 16; t++)
            w[t] = BinaryPrimitives.ReadUInt64BigEndian(block.Slice(t * 8));
    }

    // The eight lowercase hex digits of a 32-bit value as a big-endian message word: the first digit in the highest byte.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HexWord(uint value)
    {
        ulong t = value;
        t = (t | (t << 16)) & 0x0000FFFF0000FFFF;
        t = (t | (t << 8)) & 0x00FF00FF00FF00FF;
        t = (t | (t << 4)) & 0x0F0F0F0F0F0F0F0F;

        // 1 in each byte whose nibble is 10 or more (nibble + 6 carries into bit 4), times 39 by shifts: 32 + 4 + 2 + 1.
        // Stryker disable once Bitwise : equivalent, >> on a ulong is already the unsigned shift that >>> would make it
        var carries = (t + 0x0606060606060606) >> 4;
        var letters = carries & 0x0101010101010101;
        return t + 0x3030303030303030 + (letters << 5) + (letters << 2) + (letters << 1) + letters;
    }

    // One block (section 6.4.2): the message schedule from w[0..16), then 80 rounds, added to the state.
    private static void Compress(Span<ulong> state, Span<ulong> w)
    {
        for (var t = 16; t < 80; t++)
        {
            var w15 = w[t - 15];
            var w2 = w[t - 2];
            // Stryker disable once Bitwise : equivalent, >> on a ulong is already the unsigned shift that >>> would make it
            var w15Shifted = w15 >> 7;
            var s0 = RotateRight(w15, 1) ^ RotateRight(w15, 8) ^ w15Shifted;
            // Stryker disable once Bitwise : equivalent, >> on a ulong is already the unsigned shift that >>> would make it
            var w2Shifted = w2 >> 6;
            var s1 = RotateRight(w2, 19) ^ RotateRight(w2, 61) ^ w2Shifted;
            w[t] = s1 + w[t - 7] + s0 + w[t - 16];
        }

        var a = state[0];
        var b = state[1];
        var c = state[2];
        var d = state[3];
        var e = state[4];
        var f = state[5];
        var g = state[6];
        var h = state[7];
        var k = K;
        for (var t = 0; t < 80; t++)
        {
            var t1 = h + Sigma1(e) + Choose(e, f, g) + k[t] + w[t];
            var t2 = Sigma0(a) + Majority(a, b, c);
            h = g;
            g = f;
            f = e;
            e = d + t1;
            d = c;
            c = b;
            b = a;
            a = t1 + t2;
        }

        state[0] += a;
        state[1] += b;
        state[2] += c;
        state[3] += d;
        state[4] += e;
        state[5] += f;
        state[6] += g;
        state[7] += h;
    }

    // The constant padding block after a 128-byte message: its schedule is folded into PaddingKw.
    private static void CompressPadding(Span<ulong> state)
    {
        var a = state[0];
        var b = state[1];
        var c = state[2];
        var d = state[3];
        var e = state[4];
        var f = state[5];
        var g = state[6];
        var h = state[7];
        var kw = PaddingKw;
        for (var t = 0; t < 80; t++)
        {
            var t1 = h + Sigma1(e) + Choose(e, f, g) + kw[t];
            var t2 = Sigma0(a) + Majority(a, b, c);
            h = g;
            g = f;
            f = e;
            e = d + t1;
            d = c;
            c = b;
            b = a;
            a = t1 + t2;
        }

        state[0] += a;
        state[1] += b;
        state[2] += c;
        state[3] += d;
        state[4] += e;
        state[5] += f;
        state[6] += g;
        state[7] += h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Sigma0(ulong a) => RotateRight(a, 28) ^ RotateRight(a, 34) ^ RotateRight(a, 39);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Sigma1(ulong e) => RotateRight(e, 14) ^ RotateRight(e, 18) ^ RotateRight(e, 41);

    // (e & f) ^ (~e & g) in three operations.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Choose(ulong e, ulong f, ulong g) => g ^ (e & (f ^ g));

    // (a & b) ^ (a & c) ^ (b & c) in four operations.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Majority(ulong a, ulong b, ulong c) => (a & b) | (c & (a | b));

    // The same code on every target (BitOperations came in .NET Core 3.0), so the mutation shard (net10.0) mutates what netstandard2.0
    // runs; the JIT turns this pattern into one rotate instruction on .NET and .NET Framework.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong RotateRight(ulong value, int offset)
    {
        // Stryker disable once Bitwise : equivalent, >> on a ulong is already the unsigned shift that >>> would make it
        var right = value >> offset;
        return right | (value << (64 - offset));
    }
}
