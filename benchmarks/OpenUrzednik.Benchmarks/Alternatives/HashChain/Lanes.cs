using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

#if NET
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.HashChain;

/// <summary>
/// The 64-bit lane operations SHA-512 needs, over one value (<see cref="ScalarLanes"/>) or a vector of independent lanes, one chain per
/// lane (<c>Lanes128</c>, <c>Lanes256</c>, <c>Lanes512</c> on .NET). The fused SHA-512 is generic over a struct of this
/// interface, so the JIT compiles one specialized copy per width and inlines every call.
/// </summary>
internal interface ILanes<TV>
    where TV : unmanaged
{
    /// <summary>How many chains one value holds.</summary>
    int Count { get; }

    TV Broadcast(ulong value);

    TV Add(TV left, TV right);

    TV Xor(TV left, TV right);

    TV And(TV left, TV right);

    TV Or(TV left, TV right);

    TV ShiftRight(TV value, [ConstantExpected(Min = 1, Max = 63)] byte count);

    TV ShiftLeft(TV value, [ConstantExpected(Min = 1, Max = 63)] byte count);

    TV RotateRight(TV value, [ConstantExpected(Min = 1, Max = 63)] byte count);

    /// <summary>Lane <c>i</c> from <c>values[i]</c>.</summary>
    TV Load(ReadOnlySpan<ulong> values);

    /// <summary>Lane <c>i</c> to <c>values[i]</c>.</summary>
    void Store(TV value, Span<ulong> values);
}

/// <summary>One chain: plain <see cref="ulong"/> arithmetic, on every target.</summary>
internal readonly struct ScalarLanes : ILanes<ulong>
{
    public int Count => 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Broadcast(ulong value) => value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Add(ulong left, ulong right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Xor(ulong left, ulong right) => left ^ right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong And(ulong left, ulong right) => left & right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Or(ulong left, ulong right) => left | right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong ShiftRight(ulong value, [ConstantExpected(Min = 1, Max = 63)] byte count) => value >> count;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong ShiftLeft(ulong value, [ConstantExpected(Min = 1, Max = 63)] byte count) => value << count;

    // The JIT turns this pattern into one rotate instruction on every runtime.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong RotateRight(ulong value, [ConstantExpected(Min = 1, Max = 63)] byte count) => (value >> count) | (value << (64 - count));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Load(ReadOnlySpan<ulong> values) => values[0];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Store(ulong value, Span<ulong> values) => values[0] = value;
}

#if NET
/// <summary>Two chains in a 128-bit vector (SSE2, AdvSimd).</summary>
internal readonly struct Lanes128 : ILanes<Vector128<ulong>>
{
    public int Count => 2;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> Broadcast(ulong value) => Vector128.Create(value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> Add(Vector128<ulong> left, Vector128<ulong> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> Xor(Vector128<ulong> left, Vector128<ulong> right) => left ^ right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> And(Vector128<ulong> left, Vector128<ulong> right) => left & right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> Or(Vector128<ulong> left, Vector128<ulong> right) => left | right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> ShiftRight(Vector128<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count) => Vector128.ShiftRightLogical(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> ShiftLeft(Vector128<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count) => Vector128.ShiftLeft(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> RotateRight(Vector128<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
    {
        if (Avx512F.VL.IsSupported)
            return Avx512F.VL.RotateRight(value, count);
        return Vector128.ShiftRightLogical(value, count) | Vector128.ShiftLeft(value, 64 - count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<ulong> Load(ReadOnlySpan<ulong> values) => Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(values));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Store(Vector128<ulong> value, Span<ulong> values) => value.StoreUnsafe(ref MemoryMarshal.GetReference(values));
}

/// <summary>Four chains in a 256-bit vector (AVX2), the multi-buffer layout of the issue.</summary>
internal readonly struct Lanes256 : ILanes<Vector256<ulong>>
{
    public int Count => 4;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Broadcast(ulong value) => Vector256.Create(value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Add(Vector256<ulong> left, Vector256<ulong> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Xor(Vector256<ulong> left, Vector256<ulong> right) => left ^ right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> And(Vector256<ulong> left, Vector256<ulong> right) => left & right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Or(Vector256<ulong> left, Vector256<ulong> right) => left | right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> ShiftRight(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count) => Vector256.ShiftRightLogical(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> ShiftLeft(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count) => Vector256.ShiftLeft(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> RotateRight(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
    {
        if (Avx512F.VL.IsSupported)
            return Avx512F.VL.RotateRight(value, count);
        return Vector256.ShiftRightLogical(value, count) | Vector256.ShiftLeft(value, 64 - count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Load(ReadOnlySpan<ulong> values) => Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(values));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Store(Vector256<ulong> value, Span<ulong> values) => value.StoreUnsafe(ref MemoryMarshal.GetReference(values));
}

/// <summary>Eight chains in a 512-bit vector (AVX-512, with its rotate instruction).</summary>
internal readonly struct Lanes512 : ILanes<Vector512<ulong>>
{
    public int Count => 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Broadcast(ulong value) => Vector512.Create(value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Add(Vector512<ulong> left, Vector512<ulong> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Xor(Vector512<ulong> left, Vector512<ulong> right) => left ^ right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> And(Vector512<ulong> left, Vector512<ulong> right) => left & right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Or(Vector512<ulong> left, Vector512<ulong> right) => left | right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> ShiftRight(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count) => Vector512.ShiftRightLogical(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> ShiftLeft(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count) => Vector512.ShiftLeft(value, count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> RotateRight(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
    {
        if (Avx512F.IsSupported)
            return Avx512F.RotateRight(value, count);
        return Vector512.ShiftRightLogical(value, count) | Vector512.ShiftLeft(value, 64 - count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Load(ReadOnlySpan<ulong> values) => Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(values));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Store(Vector512<ulong> value, Span<ulong> values) => value.StoreUnsafe(ref MemoryMarshal.GetReference(values));
}
#endif
