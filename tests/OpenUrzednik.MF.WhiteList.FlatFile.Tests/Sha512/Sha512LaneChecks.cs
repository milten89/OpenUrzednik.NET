#if NET
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512;

/// <summary>
/// Runs one lane operation of an <see cref="ISha512Lanes{TV}"/> on fixed lanes and returns each lane's result, for the tests to compare
/// with <see cref="ulong"/> arithmetic. The operations run on any CPU: the runtime computes a vector it can't hold in hardware in
/// software.
/// </summary>
internal static class Sha512LaneChecks
{
    /// <summary>
    /// <paramref name="count"/> left operands: odd multiples of a pattern with every nibble, so sums carry across bytes and halves, and
    /// shifts and rotates move set and clear bits alike.
    /// </summary>
    internal static ulong[] Left(int count) => [.. Enumerable.Range(0, count).Select(lane => unchecked(0x0123456789ABCDEFUL * (ulong)((2 * lane) + 1)))];

    /// <summary><paramref name="count"/> right operands, which overlap the left ones in some bits and not in others.</summary>
    internal static ulong[] Right(int count) => [.. Enumerable.Range(0, count).Select(lane => 0xF0E1D2C3B4A59687UL ^ ((ulong)lane << 40))];

    /// <summary>A binary operation lane by lane.</summary>
    internal static ulong[] Apply<TV, TOps>(Func<TV, TV, TV> operation, ulong[] left, ulong[] right)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
    {
        var ops = default(TOps);
        var result = new ulong[ops.Count];
        ops.Store(operation(ops.Load(left), ops.Load(right)), result);
        return result;
    }

    /// <summary>A unary operation lane by lane.</summary>
    internal static ulong[] Apply<TV, TOps>(Func<TV, TV> operation, ulong[] values)
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
    {
        var ops = default(TOps);
        var result = new ulong[ops.Count];
        ops.Store(operation(ops.Load(values)), result);
        return result;
    }

    /// <summary>The rotate of one <see cref="ulong"/>.</summary>
    internal static ulong RotateRight(ulong value, int count) => (value >> count) | (value << (64 - count));
}
#endif
