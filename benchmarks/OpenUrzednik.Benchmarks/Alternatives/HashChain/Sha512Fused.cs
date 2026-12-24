using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

#if NET
using System.Runtime.Intrinsics;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.HashChain;

/// <summary>How many chains one pass of <see cref="Sha512Fused"/> runs side by side.</summary>
internal enum LaneWidth
{
    /// <summary>One chain in <see cref="ulong"/> registers (every target).</summary>
    Scalar = 1,

    /// <summary>Two chains in 128-bit vectors (.NET).</summary>
    V128 = 2,

    /// <summary>Four chains in 256-bit vectors (.NET, AVX2): the issue's multi-buffer SHA-512.</summary>
    V256 = 4,

    /// <summary>Eight chains in 512-bit vectors (.NET, AVX-512).</summary>
    V512 = 8,
}

/// <summary>
/// A managed SHA-512 specialized for the flat file's hash chain (#464, ADR-0027: <c>s = lowercase_hex(SHA-512(UTF-8(s)))</c>, 5,000
/// rounds), one chain per lane of a vector so several chains (the mask candidates) run side by side.
/// </summary>
/// <remarks>
/// <para>
/// Every round after the first hashes 128 bytes of lowercase hex, so its input is exactly one 128-byte block followed by a padding
/// block that never changes. The digest's eight words go straight into the next round's sixteen message words, without bytes in
/// between: each 32-bit half of a word spreads its eight nibbles into eight bytes (three shift-or-mask steps) and becomes ASCII by
/// adding <c>'0'</c>, and 39 more where the nibble is above 9 (<c>'a'</c> - <c>'0'</c> - 10). The padding block's message schedule is a
/// constant, so its 80 round constants already include it (<c>K[t] + W[t]</c>). Only the first round (the date, NIP and account,
/// at most 111 bytes) goes through a general block.
/// </para>
/// <para>
/// Generic over a struct of <see cref="ILanes{TV}"/>, so the JIT compiles one specialized copy per width and inlines every lane
/// operation: <see cref="ScalarLanes"/> on every target, the vector widths on .NET only (.NET Framework has no hardware intrinsics).
/// </para>
/// </remarks>
internal static class Sha512Fused
{
    /// <summary>The longest first message that fits one block with its padding.</summary>
    internal const int MaxMessageLength = 111;

    private const int BlockLength = 128;

    private static readonly ulong[] K =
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

    private static readonly ulong[] Iv =
    [
        0x6a09e667f3bcc908, 0xbb67ae8584caa73b, 0x3c6ef372fe94f82b, 0xa54ff53a5f1d36f1,
        0x510e527fade682d1, 0x9b05688c2b3e6c1f, 0x1f83d9abfb41bd6b, 0x5be0cd19137e2179,
    ];

    // K[t] + W[t] of the padding block after a 128-byte message: 0x80, zeros, and the length 1,024 bits.
    private static readonly ulong[] PaddingKw = CreatePaddingKw();

    /// <summary>Whether this process can run <paramref name="width"/> with hardware vectors.</summary>
    internal static bool IsSupported(LaneWidth width)
    {
#if NET
        return width switch
        {
            LaneWidth.Scalar => true,
            LaneWidth.V128 => Vector128.IsHardwareAccelerated,
            LaneWidth.V256 => Vector256.IsHardwareAccelerated,
            LaneWidth.V512 => Vector512.IsHardwareAccelerated,
            _ => false,
        };
#else
        return width == LaneWidth.Scalar;
#endif
    }

    /// <summary>One chain on the scalar path: <paramref name="rounds"/> rounds from <paramref name="message"/>, the last digest's 64 bytes.</summary>
    internal static void Chain(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
        => Chains<ulong, ScalarLanes>(default, message, message.Length, 1, rounds, digest);

    /// <summary>
    /// <paramref name="count"/> chains of <paramref name="rounds"/> rounds, <paramref name="width"/> at a time. Message <c>i</c> is
    /// <c>messages[i * length .. (i + 1) * length)</c>, at most <see cref="MaxMessageLength"/> bytes; digest <c>i</c> goes to
    /// <c>digests[i * 64 ..]</c>.
    /// </summary>
    internal static void Chains(LaneWidth width, ReadOnlySpan<byte> messages, int length, int count, int rounds, Span<byte> digests)
    {
        switch (width)
        {
            case LaneWidth.Scalar:
                Chains<ulong, ScalarLanes>(default, messages, length, count, rounds, digests);
                return;
#if NET
            case LaneWidth.V128:
                Chains<Vector128<ulong>, Lanes128>(default, messages, length, count, rounds, digests);
                return;
            case LaneWidth.V256:
                Chains<Vector256<ulong>, Lanes256>(default, messages, length, count, rounds, digests);
                return;
            case LaneWidth.V512:
                Chains<Vector512<ulong>, Lanes512>(default, messages, length, count, rounds, digests);
                return;
#endif
            default:
                throw new NotSupportedException(width + " needs hardware intrinsics (.NET).");
        }
    }

    private static void Chains<TV, TOps>(TOps ops, ReadOnlySpan<byte> messages, int length, int count, int rounds, Span<byte> digests)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
    {
        if (length > MaxMessageLength || rounds < 1 || messages.Length < length * count || digests.Length < 64 * count)
            throw new ArgumentException("A message longer than one block, no round, or buffers too short.");

        for (var first = 0; first < count; first += ops.Count)
            Group<TV, TOps>(ops, messages, length, first, Math.Min(ops.Count, count - first), rounds, digests);
    }

    // Up to ops.Count chains from message `first` on; lanes past `used` repeat the first message and are thrown away.
    private static void Group<TV, TOps>(TOps ops, ReadOnlySpan<byte> messages, int length, int first, int used, int rounds, Span<byte> digests)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
    {
        var lanes = ops.Count;
        Span<ulong> words = stackalloc ulong[16 * 8];
        Span<byte> block = stackalloc byte[BlockLength];
        for (var lane = 0; lane < lanes; lane++)
        {
            var message = messages.Slice((first + (lane < used ? lane : 0)) * length, length);
            block.Clear();
            message.CopyTo(block);
            block[length] = 0x80;
            BinaryPrimitives.WriteUInt64BigEndian(block.Slice(BlockLength - 8), (ulong)length * 8);
            for (var t = 0; t < 16; t++)
                words[(t * lanes) + lane] = BinaryPrimitives.ReadUInt64BigEndian(block.Slice(t * 8));
        }

        Span<TV> w = stackalloc TV[80];
        Span<TV> state = stackalloc TV[8];
        for (var t = 0; t < 16; t++)
            w[t] = ops.Load(words.Slice(t * lanes, lanes));
        for (var i = 0; i < 8; i++)
            state[i] = ops.Broadcast(Iv[i]);
        Compress(ops, state, w);

        var lowHalf = ops.Broadcast(0xFFFFFFFF);
        for (var round = 1; round < rounds; round++)
        {
            for (var i = 0; i < 8; i++)
            {
                var word = state[i];
                w[2 * i] = HexWord(ops, ops.ShiftRight(word, 32));
                w[(2 * i) + 1] = HexWord(ops, ops.And(word, lowHalf));
                state[i] = ops.Broadcast(Iv[i]);
            }

            Compress(ops, state, w);
            CompressPadding<TV, TOps>(ops, state);
        }

        for (var i = 0; i < 8; i++)
        {
            ops.Store(state[i], words.Slice(0, lanes));
            for (var lane = 0; lane < used; lane++)
                BinaryPrimitives.WriteUInt64BigEndian(digests.Slice(((first + lane) * 64) + (i * 8)), words[lane]);
        }
    }

    // The eight hex digits of a 32-bit value (in the low half of each lane) as a big-endian message word: digit i in byte 7 - i.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV HexWord<TV, TOps>(TOps ops, TV value)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
    {
        var t = ops.And(ops.Or(value, ops.ShiftLeft(value, 16)), ops.Broadcast(0x0000FFFF0000FFFF));
        t = ops.And(ops.Or(t, ops.ShiftLeft(t, 8)), ops.Broadcast(0x00FF00FF00FF00FF));
        t = ops.And(ops.Or(t, ops.ShiftLeft(t, 4)), ops.Broadcast(0x0F0F0F0F0F0F0F0F));
        // 1 in each byte whose nibble is 10 or more (nibble + 6 carries into bit 4), times 39 by shifts: 32 + 4 + 2 + 1.
        var letters = ops.And(ops.ShiftRight(ops.Add(t, ops.Broadcast(0x0606060606060606)), 4), ops.Broadcast(0x0101010101010101));
        var offset = ops.Add(ops.Add(ops.ShiftLeft(letters, 5), ops.ShiftLeft(letters, 2)), ops.Add(ops.ShiftLeft(letters, 1), letters));
        return ops.Add(ops.Add(t, ops.Broadcast(0x3030303030303030)), offset);
    }

    // One block: the message schedule from w[0..16), then 80 rounds, added to the state.
    private static void Compress<TV, TOps>(TOps ops, Span<TV> state, Span<TV> w)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
    {
        for (var t = 16; t < 80; t++)
        {
            var w15 = w[t - 15];
            var w2 = w[t - 2];
            var s0 = ops.Xor(ops.Xor(ops.RotateRight(w15, 1), ops.RotateRight(w15, 8)), ops.ShiftRight(w15, 7));
            var s1 = ops.Xor(ops.Xor(ops.RotateRight(w2, 19), ops.RotateRight(w2, 61)), ops.ShiftRight(w2, 6));
            w[t] = ops.Add(ops.Add(s1, w[t - 7]), ops.Add(s0, w[t - 16]));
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
            var t1 = ops.Add(ops.Add(h, Sigma1(ops, e)), ops.Add(Choose(ops, e, f, g), ops.Add(ops.Broadcast(k[t]), w[t])));
            var t2 = ops.Add(Sigma0(ops, a), Majority(ops, a, b, c));
            h = g;
            g = f;
            f = e;
            e = ops.Add(d, t1);
            d = c;
            c = b;
            b = a;
            a = ops.Add(t1, t2);
        }

        Finish(ops, state, a, b, c, d, e, f, g, h);
    }

    // The constant padding block after a 128-byte message: its schedule is folded into PaddingKw.
    private static void CompressPadding<TV, TOps>(TOps ops, Span<TV> state)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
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
            var t1 = ops.Add(ops.Add(h, Sigma1(ops, e)), ops.Add(Choose(ops, e, f, g), ops.Broadcast(kw[t])));
            var t2 = ops.Add(Sigma0(ops, a), Majority(ops, a, b, c));
            h = g;
            g = f;
            f = e;
            e = ops.Add(d, t1);
            d = c;
            c = b;
            b = a;
            a = ops.Add(t1, t2);
        }

        Finish(ops, state, a, b, c, d, e, f, g, h);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification = "The eight SHA-512 working variables stay separate arguments of this inlined hot-path helper: a parameter struct would change the registers and code the benchmark measures.")]
    private static void Finish<TV, TOps>(TOps ops, Span<TV> state, TV a, TV b, TV c, TV d, TV e, TV f, TV g, TV h)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
    {
        state[0] = ops.Add(state[0], a);
        state[1] = ops.Add(state[1], b);
        state[2] = ops.Add(state[2], c);
        state[3] = ops.Add(state[3], d);
        state[4] = ops.Add(state[4], e);
        state[5] = ops.Add(state[5], f);
        state[6] = ops.Add(state[6], g);
        state[7] = ops.Add(state[7], h);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Sigma0<TV, TOps>(TOps ops, TV a)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
        => ops.Xor(ops.Xor(ops.RotateRight(a, 28), ops.RotateRight(a, 34)), ops.RotateRight(a, 39));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Sigma1<TV, TOps>(TOps ops, TV e)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
        => ops.Xor(ops.Xor(ops.RotateRight(e, 14), ops.RotateRight(e, 18)), ops.RotateRight(e, 41));

    // g ^ (e & (f ^ g)): (e & f) | (~e & g) in three operations.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Choose<TV, TOps>(TOps ops, TV e, TV f, TV g)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
        => ops.Xor(g, ops.And(e, ops.Xor(f, g)));

    // (a & b) | (c & (a | b)).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Majority<TV, TOps>(TOps ops, TV a, TV b, TV c)
        where TV : unmanaged
        where TOps : struct, ILanes<TV>
        => ops.Or(ops.And(a, b), ops.And(c, ops.Or(a, b)));

    private static ulong[] CreatePaddingKw()
    {
        var w = new ulong[80];
        w[0] = 0x8000000000000000;
        w[15] = BlockLength * 8;
        for (var t = 16; t < 80; t++)
        {
            var s0 = Rotate(w[t - 15], 1) ^ Rotate(w[t - 15], 8) ^ (w[t - 15] >> 7);
            var s1 = Rotate(w[t - 2], 19) ^ Rotate(w[t - 2], 61) ^ (w[t - 2] >> 6);
            w[t] = s1 + w[t - 7] + s0 + w[t - 16];
        }

        var kw = new ulong[80];
        for (var t = 0; t < 80; t++)
            kw[t] = K[t] + w[t];
        return kw;
    }

    private static ulong Rotate(ulong value, int count) => (value >> count) | (value << (64 - count));
}
