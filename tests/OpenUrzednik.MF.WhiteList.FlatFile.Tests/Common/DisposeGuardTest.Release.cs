using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class DisposeGuardTest
{
    [Fact]
    public void Release_HeldObject_EmptiesTheGuard()
    {
        // Arrange
        var (guard, value) = Guarded();

        // Act
        guard.Release();

        // Assert
        guard.HasValue.ShouldBeFalse();
        value.DisposeCount.ShouldBe(0);
    }
}
