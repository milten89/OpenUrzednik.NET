#if NET
using System.Runtime.Intrinsics;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.MultiBuffer;

// Each lane operation of Sha512Lanes512 (width 8) and Sha512Lanes256 (width 4) against ulong arithmetic, each test once with the width
// as a parameter. They run on every CPU: the runtime computes a vector it can't hold in hardware in software, so the operations are
// checked, and their mutants killed, whatever vectors the machine has (#478).
public sealed class Sha512LanesTest
{
    // The operations of one width over ulong arrays, one lane per element.
    private interface ILaneOperations
    {
        ulong[] Add(ulong[] left, ulong[] right);

        ulong[] Xor(ulong[] left, ulong[] right);

        ulong[] And(ulong[] left, ulong[] right);

        ulong[] Or(ulong[] left, ulong[] right);

        ulong[] ShiftRight7(ulong[] values);

        ulong[] ShiftLeft5(ulong[] values);

        ulong[] RotateRight14(ulong[] values);

        ulong[] RotateRightByShifts1(ulong[] values);

        ulong[] RotateRightByShifts41(ulong[] values);

        ulong[] Broadcast(ulong value);
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void Add_TwoVectors_AddsEachLaneModulo2To64(int width)
    {
        // Arrange
        var left = Left(width);
        var right = Right(width);

        // Act
        var result = Lanes(width).Add(left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => unchecked(l + r)));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void Xor_TwoVectors_XorsEachLane(int width)
    {
        // Arrange
        var left = Left(width);
        var right = Right(width);

        // Act
        var result = Lanes(width).Xor(left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => l ^ r));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void And_TwoVectors_AndsEachLane(int width)
    {
        // Arrange
        var left = Left(width);
        var right = Right(width);

        // Act
        var result = Lanes(width).And(left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => l & r));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void Or_TwoVectors_OrsEachLane(int width)
    {
        // Arrange
        var left = Left(width);
        var right = Right(width);

        // Act
        var result = Lanes(width).Or(left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => l | r));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void ShiftRight_Vector_ShiftsEachLaneInZeros(int width)
    {
        // Arrange
        var values = Left(width);

        // Act
        var result = Lanes(width).ShiftRight7(values);

        // Assert
        result.ShouldBe(values.Select(value => value >> 7));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void ShiftLeft_Vector_ShiftsEachLane(int width)
    {
        // Arrange
        var values = Left(width);

        // Act
        var result = Lanes(width).ShiftLeft5(values);

        // Assert
        result.ShouldBe(values.Select(value => value << 5));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void RotateRight_Vector_RotatesEachLane(int width)
    {
        // Arrange
        var values = Left(width);

        // Act: with AVX-512's instruction where the CPU has it, else the shifts.
        var result = Lanes(width).RotateRight14(values);

        // Assert
        result.ShouldBe(values.Select(value => RotateRight(value, 14)));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void RotateRightByShifts_Vector_RotatesEachLane(int width)
    {
        // Arrange
        var values = Left(width);

        // Act: the shifts, also on a CPU with AVX-512, whose RotateRight takes the instruction.
        var one = Lanes(width).RotateRightByShifts1(values);
        var many = Lanes(width).RotateRightByShifts41(values);

        // Assert
        one.ShouldBe(values.Select(value => RotateRight(value, 1)));
        many.ShouldBe(values.Select(value => RotateRight(value, 41)));
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void Broadcast_Value_FillsEveryLane(int width)
    {
        // Act
        var result = Lanes(width).Broadcast(0x0123456789ABCDEF);

        // Assert
        result.ShouldBe(Enumerable.Repeat(0x0123456789ABCDEFUL, width));
    }

    private static ILaneOperations Lanes(int width) => width == MultiBufferSha512.Lanes512 ? new Lanes512() : new Lanes256();

    // Left operands: odd multiples of a pattern with every nibble, so sums carry across bytes and halves, and shifts and rotates move set
    // and clear bits alike.
    private static ulong[] Left(int width) => [.. Enumerable.Range(0, width).Select(lane => unchecked(0x0123456789ABCDEFUL * (ulong)((2 * lane) + 1)))];

    // Right operands, which overlap the left ones in some bits and not in others.
    private static ulong[] Right(int width) => [.. Enumerable.Range(0, width).Select(lane => 0xF0E1D2C3B4A59687UL ^ ((ulong)lane << 40))];

    private static ulong RotateRight(ulong value, int count) => (value >> count) | (value << (64 - count));

    // Every operation but the struct's own RotateRightByShifts, written once for both widths.
    private abstract class LaneOperations<TV, TOps> : ILaneOperations
        where TV : unmanaged
        where TOps : struct, ISha512Lanes<TV>
    {
        protected static TOps Ops => default;

        public ulong[] Add(ulong[] left, ulong[] right) => Store(Ops.Add(Ops.Load(left), Ops.Load(right)));

        public ulong[] Xor(ulong[] left, ulong[] right) => Store(Ops.Xor(Ops.Load(left), Ops.Load(right)));

        public ulong[] And(ulong[] left, ulong[] right) => Store(Ops.And(Ops.Load(left), Ops.Load(right)));

        public ulong[] Or(ulong[] left, ulong[] right) => Store(Ops.Or(Ops.Load(left), Ops.Load(right)));

        public ulong[] ShiftRight7(ulong[] values) => Store(Ops.ShiftRight(Ops.Load(values), 7));

        public ulong[] ShiftLeft5(ulong[] values) => Store(Ops.ShiftLeft(Ops.Load(values), 5));

        public ulong[] RotateRight14(ulong[] values) => Store(Ops.RotateRight(Ops.Load(values), 14));

        public abstract ulong[] RotateRightByShifts1(ulong[] values);

        public abstract ulong[] RotateRightByShifts41(ulong[] values);

        public ulong[] Broadcast(ulong value) => Store(Ops.Broadcast(value));

        protected static ulong[] Store(TV value)
        {
            var result = new ulong[Ops.Count];
            Ops.Store(value, result);
            return result;
        }
    }

    private sealed class Lanes512 : LaneOperations<Vector512<ulong>, Sha512Lanes512>
    {
        public override ulong[] RotateRightByShifts1(ulong[] values) => Store(Sha512Lanes512.RotateRightByShifts(Ops.Load(values), 1));

        public override ulong[] RotateRightByShifts41(ulong[] values) => Store(Sha512Lanes512.RotateRightByShifts(Ops.Load(values), 41));
    }

    private sealed class Lanes256 : LaneOperations<Vector256<ulong>, Sha512Lanes256>
    {
        public override ulong[] RotateRightByShifts1(ulong[] values) => Store(Sha512Lanes256.RotateRightByShifts(Ops.Load(values), 1));

        public override ulong[] RotateRightByShifts41(ulong[] values) => Store(Sha512Lanes256.RotateRightByShifts(Ops.Load(values), 41));
    }
}
#endif
