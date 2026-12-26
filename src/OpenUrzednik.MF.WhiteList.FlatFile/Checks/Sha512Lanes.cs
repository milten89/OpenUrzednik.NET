#if NET
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// The 64-bit lane operations SHA-512 needs, over a vector of independent lanes, one hash chain per lane (#478).
/// <see cref="MultiBufferSha512"/> is generic over a struct of this interface, so the JIT compiles one copy per width and inlines every
/// call.
/// </summary>
/// <typeparam name="TV">The vector type.</typeparam>
internal interface ISha512Lanes<TV>
    where TV : unmanaged
{
    /// <summary>Gets how many chains one value holds.</summary>
    int Count { get; }

    /// <summary>Every lane <paramref name="value"/>.</summary>
    TV Broadcast(ulong value);

    /// <summary>Lane by lane <paramref name="left"/> + <paramref name="right"/>, modulo 2^64.</summary>
    TV Add(TV left, TV right);

    /// <summary>Lane by lane exclusive or.</summary>
    TV Xor(TV left, TV right);

    /// <summary>Lane by lane and.</summary>
    TV And(TV left, TV right);

    /// <summary>Lane by lane or.</summary>
    TV Or(TV left, TV right);

    /// <summary>Each lane shifted right by <paramref name="count"/> bits, zeros shifted in.</summary>
    TV ShiftRight(TV value, [ConstantExpected(Min = 1, Max = 63)] byte count);

    /// <summary>Each lane shifted left by <paramref name="count"/> bits.</summary>
    TV ShiftLeft(TV value, [ConstantExpected(Min = 1, Max = 63)] byte count);

    /// <summary>Each lane rotated right by <paramref name="count"/> bits.</summary>
    TV RotateRight(TV value, [ConstantExpected(Min = 1, Max = 63)] byte count);

    /// <summary>Lane <c>i</c> from <c>values[i]</c>; <paramref name="values"/> holds at least <see cref="Count"/> values (checked).</summary>
    TV Load(ReadOnlySpan<ulong> values);

    /// <summary>Lane <c>i</c> to <c>values[i]</c>; <paramref name="values"/> holds at least <see cref="Count"/> values (checked).</summary>
    void Store(TV value, Span<ulong> values);
}

/// <summary>
/// Four chains in a 256-bit vector (AVX2), with AVX-512's rotate instruction where the CPU has it (<c>Avx512F.VL</c>). The vector
/// operations run on any CPU: without AVX2 the runtime computes them in software, which the tests use to check this code everywhere.
/// </summary>
internal readonly struct Sha512Lanes256 : ISha512Lanes<Vector256<ulong>>
{
    /// <inheritdoc/>
    public int Count => 4;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Broadcast(ulong value) => Vector256.Create(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Add(Vector256<ulong> left, Vector256<ulong> right) => left + right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Xor(Vector256<ulong> left, Vector256<ulong> right) => left ^ right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> And(Vector256<ulong> left, Vector256<ulong> right) => left & right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Or(Vector256<ulong> left, Vector256<ulong> right) => left | right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> ShiftRight(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
        => Vector256.ShiftRightLogical(value, count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> ShiftLeft(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
        => Vector256.ShiftLeft(value, count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> RotateRight(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
    {
        // One instruction instead of three (.NET 10's JIT doesn't turn the shifts into it).
        // Stryker disable once Boolean : performance only, both branches rotate the same where the CPU has the instruction (elsewhere the
        // negation would throw PlatformNotSupportedException, so the outcome would depend on the runner's CPU)
        if (Avx512F.VL.IsSupported)
            return Avx512F.VL.RotateRight(value, count);
        return RotateRightByShifts(value, count);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector256<ulong> Load(ReadOnlySpan<ulong> values) => Vector256.Create(values);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Store(Vector256<ulong> value, Span<ulong> values) => value.CopyTo(values);

    /// <summary>The rotate without AVX-512: two shifts and an or. Its own method, so the tests reach it on a CPU with AVX-512 too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<ulong> RotateRightByShifts(Vector256<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
        => Vector256.ShiftRightLogical(value, count) | Vector256.ShiftLeft(value, 64 - count);
}

/// <summary>
/// Eight chains in a 512-bit vector (AVX-512), with its rotate instruction. The vector operations run on any CPU: without AVX-512 the
/// runtime computes them in software, which the tests use to check this code everywhere.
/// </summary>
internal readonly struct Sha512Lanes512 : ISha512Lanes<Vector512<ulong>>
{
    /// <inheritdoc/>
    public int Count => 8;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Broadcast(ulong value) => Vector512.Create(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Add(Vector512<ulong> left, Vector512<ulong> right) => left + right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Xor(Vector512<ulong> left, Vector512<ulong> right) => left ^ right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> And(Vector512<ulong> left, Vector512<ulong> right) => left & right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Or(Vector512<ulong> left, Vector512<ulong> right) => left | right;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> ShiftRight(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
        => Vector512.ShiftRightLogical(value, count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> ShiftLeft(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
        => Vector512.ShiftLeft(value, count);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> RotateRight(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
    {
        // One instruction instead of three (.NET 10's JIT doesn't turn the shifts into it).
        // Stryker disable once Boolean : performance only, both branches rotate the same where the CPU has the instruction (elsewhere the
        // negation would throw PlatformNotSupportedException, so the outcome would depend on the runner's CPU)
        if (Avx512F.IsSupported)
            return Avx512F.RotateRight(value, count);
        return RotateRightByShifts(value, count);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector512<ulong> Load(ReadOnlySpan<ulong> values) => Vector512.Create(values);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Store(Vector512<ulong> value, Span<ulong> values) => value.CopyTo(values);

    /// <summary>The rotate without AVX-512: two shifts and an or. Its own method, so the tests reach it on a CPU with AVX-512 too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector512<ulong> RotateRightByShifts(Vector512<ulong> value, [ConstantExpected(Min = 1, Max = 63)] byte count)
        => Vector512.ShiftRightLogical(value, count) | Vector512.ShiftLeft(value, 64 - count);
}
#endif
