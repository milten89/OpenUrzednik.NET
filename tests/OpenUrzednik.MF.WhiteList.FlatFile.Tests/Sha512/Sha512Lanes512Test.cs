#if NET
using System.Runtime.Intrinsics;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512.Sha512LaneChecks;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512;

// Each lane operation against ulong arithmetic, on every CPU (software without AVX-512), so the operations are checked, and their
// mutants killed, whatever vectors the machine has (#478).
public sealed class Sha512Lanes512Test
{
    private const int Lanes = 8;

    private static Sha512Lanes512 Ops => default;

    [Fact]
    public void Add_TwoVectors_AddsEachLaneModulo2To64()
    {
        // Arrange
        var left = Left(Lanes);
        var right = Right(Lanes);

        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(Ops.Add, left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => unchecked(l + r)));
    }

    [Fact]
    public void Xor_TwoVectors_XorsEachLane()
    {
        // Arrange
        var left = Left(Lanes);
        var right = Right(Lanes);

        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(Ops.Xor, left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => l ^ r));
    }

    [Fact]
    public void And_TwoVectors_AndsEachLane()
    {
        // Arrange
        var left = Left(Lanes);
        var right = Right(Lanes);

        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(Ops.And, left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => l & r));
    }

    [Fact]
    public void Or_TwoVectors_OrsEachLane()
    {
        // Arrange
        var left = Left(Lanes);
        var right = Right(Lanes);

        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(Ops.Or, left, right);

        // Assert
        result.ShouldBe(left.Zip(right, (l, r) => l | r));
    }

    [Fact]
    public void ShiftRight_Vector_ShiftsEachLaneInZeros()
    {
        // Arrange
        var values = Left(Lanes);

        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(value => Ops.ShiftRight(value, 7), values);

        // Assert
        result.ShouldBe(values.Select(value => value >> 7));
    }

    [Fact]
    public void ShiftLeft_Vector_ShiftsEachLane()
    {
        // Arrange
        var values = Left(Lanes);

        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(value => Ops.ShiftLeft(value, 5), values);

        // Assert
        result.ShouldBe(values.Select(value => value << 5));
    }

    [Fact]
    public void RotateRight_Vector_RotatesEachLane()
    {
        // Arrange
        var values = Left(Lanes);

        // Act: with AVX-512's instruction where the CPU has it, else the shifts.
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(value => Ops.RotateRight(value, 14), values);

        // Assert
        result.ShouldBe(values.Select(value => RotateRight(value, 14)));
    }

    [Fact]
    public void RotateRightByShifts_Vector_RotatesEachLane()
    {
        // Arrange
        var values = Left(Lanes);

        // Act: the shifts, also on a CPU with AVX-512, whose RotateRight takes the instruction.
        var one = Apply<Vector512<ulong>, Sha512Lanes512>(value => Sha512Lanes512.RotateRightByShifts(value, 1), values);
        var many = Apply<Vector512<ulong>, Sha512Lanes512>(value => Sha512Lanes512.RotateRightByShifts(value, 41), values);

        // Assert
        one.ShouldBe(values.Select(value => RotateRight(value, 1)));
        many.ShouldBe(values.Select(value => RotateRight(value, 41)));
    }

    [Fact]
    public void Broadcast_Value_FillsEveryLane()
    {
        // Act
        var result = Apply<Vector512<ulong>, Sha512Lanes512>(_ => Ops.Broadcast(0x0123456789ABCDEF), Left(Lanes));

        // Assert
        result.ShouldBe(Enumerable.Repeat(0x0123456789ABCDEFUL, Lanes));
    }
}
#endif
