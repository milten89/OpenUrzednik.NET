#if NET
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// Several hash chains at once (#478): SHA-512 in vector lanes, one chain per lane, eight with <see cref="Vector512"/> (AVX-512) and four
/// with <see cref="Vector256"/> (AVX2). <see cref="HashChain.ComputeAll"/>'s implementation on .NET, for a lookup's mask candidates.
/// </summary>
/// <remarks>
/// <para>
/// The same fused chain as <see cref="FusedSha512"/>, in vectors: every round after the first hashes the 128 bytes of lowercase hex of
/// the last digest, so the digest's words become the next block's message words without bytes in between, and the constant padding
/// block's schedule is folded into <see cref="FusedSha512.PaddingKw"/>. A first message is at most
/// <see cref="FusedSha512.MaxTailInOneBlock"/> bytes (one block with its padding); <see cref="GroupWidth"/> sends longer ones to the
/// chain of one message.
/// </para>
/// <para>
/// One pass of eight lanes costs about 1.35 passes of four and 1.9 chains of one (#464's benchmark, AMD Zen 5: 3.42, 2.53 and 1.79 ms
/// per 5,000-round pass), so <see cref="GroupWidth"/> runs eight lanes for five or more chains, four for two to four, and the chain of
/// one message (<see cref="HashChain.Compute"/>) for the last one.
/// </para>
/// </remarks>
internal static class MultiBufferSha512
{
    /// <summary>The chains of one pass of <see cref="Vector512"/>.</summary>
    internal const int Lanes512 = 8;

    /// <summary>The chains of one pass of <see cref="Vector256"/>.</summary>
    internal const int Lanes256 = 4;

    /// <summary>Gets the most chains one pass runs on this CPU: <see cref="WidestFor"/> of its hardware vectors.</summary>
    internal static int Widest => WidestFor(Vector512.IsHardwareAccelerated, Vector256.IsHardwareAccelerated);

    /// <summary>
    /// The most chains one pass runs: <see cref="Lanes512"/> with hardware <see cref="Vector512"/>, <see cref="Lanes256"/> with
    /// hardware <see cref="Vector256"/>, else 1 (the chain of one message).
    /// </summary>
    internal static int WidestFor(bool vector512, bool vector256) => vector512 ? Lanes512 : vector256 ? Lanes256 : 1;

    /// <summary>
    /// The lanes of the next pass over <paramref name="remaining"/> chains (at least 1) of <paramref name="messageLength"/>-byte
    /// messages, with at most <paramref name="widest"/> lanes: the cheapest per chain (see the remarks); 1 is the chain of one message.
    /// </summary>
    internal static int GroupWidth(int remaining, int messageLength, int widest)
    {
        if (messageLength > FusedSha512.MaxTailInOneBlock)
            return 1;
        if (widest == Lanes512 && remaining > Lanes256)
            return Lanes512;
        if (widest >= Lanes256 && remaining > 1)
            return Lanes256;
        return 1;
    }

    /// <summary>
    /// Computes the chain of each message, <paramref name="widest"/> at a time at most (<see cref="Widest"/> in the package, any width
    /// in the tests): <paramref name="messages"/> holds them one after another, <paramref name="messageLength"/> bytes each, and
    /// <paramref name="hashes"/> gets one hash per message, in their order.
    /// </summary>
    internal static void ComputeAll(ReadOnlySpan<byte> messages, int messageLength, int rounds, Span<WhiteListFlatFileHash> hashes, int widest)
    {
        var first = 0;
        while (first < hashes.Length)
        {
            var remaining = hashes.Length - first;
            var width = GroupWidth(remaining, messageLength, widest);
            var used = Math.Min(width, remaining);
            var group = messages.Slice(first * messageLength, used * messageLength);
            var output = hashes.Slice(first, used);
            if (width == Lanes512)
                Compute512(group, messageLength, rounds, output);
            else if (width == Lanes256)
                Compute256(group, messageLength, rounds, output);
            else
                output[0] = HashChain.Compute(group, rounds);
            first += used;
        }
    }

    /// <summary>
    /// One pass of <see cref="Vector512"/>: the chains of up to <see cref="Lanes512"/> messages of at most
    /// <see cref="FusedSha512.MaxTailInOneBlock"/> bytes, one hash per message of <paramref name="messages"/> into
    /// <paramref name="hashes"/>.
    /// </summary>
    internal static void Compute512(ReadOnlySpan<byte> messages, int messageLength, int rounds, Span<WhiteListFlatFileHash> hashes)
        => Group<Vector512<ulong>, Sha512Lanes512>(default, messages, messageLength, rounds, hashes);

    /// <summary>One pass of <see cref="Vector256"/>: as <see cref="Compute512"/>, for up to <see cref="Lanes256"/> messages.</summary>
    internal static void Compute256(ReadOnlySpan<byte> messages, int messageLength, int rounds, Span<WhiteListFlatFileHash> hashes)
        => Group<Vector256<ulong>, Sha512Lanes256>(default, messages, messageLength, rounds, hashes);

    // The chains of hashes.Length messages, one per lane; the lanes past them hash a block of zeros, and their digests are dropped.
    private static void Group<TV, TOps>(TOps ops, ReadOnlySpan<byte> messages, int messageLength, int rounds, Span<WhiteListFlatFileHash> hashes)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
    {
        // Word t of lane l at words[t * lanes + l], so each word's lanes load as one vector; stackalloc memory starts zeroed (no
        // SkipLocalsInit in this project).
        Span<ulong> words = stackalloc ulong[16 * Lanes512];
        LoadFirstBlocks(messages, messageLength, hashes.Length, ops.Count, words);

        Span<TV> w = stackalloc TV[80];
        Span<TV> state = stackalloc TV[8];
        var iv = FusedSha512.Iv;
        for (var t = 0; t < 16; t++)
            w[t] = ops.Load(words.Slice(t * ops.Count, ops.Count));
        for (var i = 0; i < 8; i++)
            state[i] = ops.Broadcast(iv[i]);
        Compress(ops, state, w);

        var lowHalf = ops.Broadcast(0xFFFFFFFF);
        for (var round = 1; round < rounds; round++)
        {
            for (var i = 0; i < 8; i++)
            {
                var word = state[i];
                w[2 * i] = HexWord(ops, ops.ShiftRight(word, 32));
                w[(2 * i) + 1] = HexWord(ops, ops.And(word, lowHalf));
                state[i] = ops.Broadcast(iv[i]);
            }

            Compress(ops, state, w);
            CompressPadding<TV, TOps>(ops, state);
        }

        for (var i = 0; i < 8; i++)
            ops.Store(state[i], words.Slice(i * ops.Count, ops.Count));
        StoreDigests(words, ops.Count, hashes);
    }

    // Each message's padded block (section 5.1.2: the 0x80 byte, zeros, the length in bits) as big-endian words, lane by lane. The
    // messages have one length, so the padding is written once and each message overwrites the bytes before it.
    private static void LoadFirstBlocks(ReadOnlySpan<byte> messages, int messageLength, int count, int lanes, Span<ulong> words)
    {
        Span<byte> block = stackalloc byte[FusedSha512.BlockLength];
        block[messageLength] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(block.Slice(FusedSha512.BlockLength - 8), (ulong)messageLength * 8);
        for (var lane = 0; lane < count; lane++)
        {
            messages.Slice(lane * messageLength, messageLength).CopyTo(block);
            for (var t = 0; t < 16; t++)
                words[(t * lanes) + lane] = BinaryPrimitives.ReadUInt64BigEndian(block.Slice(t * 8));
        }
    }

    // Lane l's digest from words[i * lanes + l], i = 0..8, as the 64 big-endian bytes of a hash.
    private static void StoreDigests(ReadOnlySpan<ulong> words, int lanes, Span<WhiteListFlatFileHash> hashes)
    {
        Span<byte> digest = stackalloc byte[WhiteListFlatFileHash.Size];
        for (var lane = 0; lane < hashes.Length; lane++)
        {
            for (var i = 0; i < 8; i++)
                BinaryPrimitives.WriteUInt64BigEndian(digest.Slice(i * 8), words[(i * lanes) + lane]);
            hashes[lane] = WhiteListFlatFileHash.FromBytes(digest);
        }
    }

    // The eight lowercase hex digits of a 32-bit value (the low half of each lane) as a big-endian message word, as FusedSha512.HexWord.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV HexWord<TV, TOps>(TOps ops, TV value)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
    {
        var t = ops.And(ops.Or(value, ops.ShiftLeft(value, 16)), ops.Broadcast(0x0000FFFF0000FFFF));
        t = ops.And(ops.Or(t, ops.ShiftLeft(t, 8)), ops.Broadcast(0x00FF00FF00FF00FF));
        t = ops.And(ops.Or(t, ops.ShiftLeft(t, 4)), ops.Broadcast(0x0F0F0F0F0F0F0F0F));

        // 1 in each byte whose nibble is 10 or more (nibble + 6 carries into bit 4), times 39 by shifts: 32 + 4 + 2 + 1.
        var letters = ops.And(ops.ShiftRight(ops.Add(t, ops.Broadcast(0x0606060606060606)), 4), ops.Broadcast(0x0101010101010101));
        var offset = ops.Add(ops.Add(ops.ShiftLeft(letters, 5), ops.ShiftLeft(letters, 2)), ops.Add(ops.ShiftLeft(letters, 1), letters));
        return ops.Add(ops.Add(t, ops.Broadcast(0x3030303030303030)), offset);
    }

    // One block (section 6.4.2): the message schedule from w[0..16), then 80 rounds, added to the state.
    private static void Compress<TV, TOps>(TOps ops, Span<TV> state, Span<TV> w)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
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
        var k = FusedSha512.K;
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

        state[0] = ops.Add(state[0], a);
        state[1] = ops.Add(state[1], b);
        state[2] = ops.Add(state[2], c);
        state[3] = ops.Add(state[3], d);
        state[4] = ops.Add(state[4], e);
        state[5] = ops.Add(state[5], f);
        state[6] = ops.Add(state[6], g);
        state[7] = ops.Add(state[7], h);
    }

    // The constant padding block after a 128-byte message: its schedule is folded into FusedSha512.PaddingKw.
    private static void CompressPadding<TV, TOps>(TOps ops, Span<TV> state)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
    {
        var a = state[0];
        var b = state[1];
        var c = state[2];
        var d = state[3];
        var e = state[4];
        var f = state[5];
        var g = state[6];
        var h = state[7];
        var kw = FusedSha512.PaddingKw;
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
        where TOps : struct, ISha512Lanes<TV>
        => ops.Xor(ops.Xor(ops.RotateRight(a, 28), ops.RotateRight(a, 34)), ops.RotateRight(a, 39));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Sigma1<TV, TOps>(TOps ops, TV e)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
        => ops.Xor(ops.Xor(ops.RotateRight(e, 14), ops.RotateRight(e, 18)), ops.RotateRight(e, 41));

    // (e & f) ^ (~e & g) in three operations.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Choose<TV, TOps>(TOps ops, TV e, TV f, TV g)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
        => ops.Xor(g, ops.And(e, ops.Xor(f, g)));

    // (a & b) ^ (a & c) ^ (b & c) in four operations.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TV Majority<TV, TOps>(TOps ops, TV a, TV b, TV c)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
        => ops.Or(ops.And(a, b), ops.And(c, ops.Or(a, b)));
}
#endif
