using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class DisposeGuardTest
{
    [Fact]
    public void Value_HeldObject_ReturnsIt()
    {
        // Arrange
        var (guard, value) = Guarded();

        // Act
        var held = guard.Value;

        // Assert
        held.ShouldBeSameAs(value);
    }

    [Fact]
    public void Value_AfterRelease_Throws()
    {
        // Arrange
        var (guard, _) = Guarded();
        guard.Release();

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => guard.Value);
    }
}
