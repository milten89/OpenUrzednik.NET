using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class DisposeGuardTest
{
    [Fact]
    public void HasValue_HeldObject_IsTrue()
    {
        // Arrange
        var (guard, _) = Guarded();

        // Act
        var hasValue = guard.HasValue;

        // Assert
        hasValue.ShouldBeTrue();
    }

    [Fact]
    public void HasValue_Null_IsFalse()
    {
        // Arrange
        using var guard = new DisposeGuard<CountingDisposable>(null);

        // Act
        var hasValue = guard.HasValue;

        // Assert
        hasValue.ShouldBeFalse();
    }
}
