using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class DisposeGuardTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public void Dispose_HeldObject_DisposesIt()
    {
        // Arrange
        var (guard, value) = Guarded();

        // Act
        guard.Dispose();

        // Assert
        value.DisposeCount.ShouldBe(1);
        guard.HasValue.ShouldBeFalse();
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public void Dispose_Twice_DisposesTheObjectOnce()
    {
        // Arrange
        var (guard, value) = Guarded();
        guard.Dispose();

        // Act
        guard.Dispose();

        // Assert
        value.DisposeCount.ShouldBe(1);
    }

    [Fact]
    public void Dispose_AfterRelease_LeavesTheObject()
    {
        // Arrange
        var (guard, value) = Guarded();
        guard.Release();

        // Act
        guard.Dispose();

        // Assert
        value.DisposeCount.ShouldBe(0);
    }

    [Fact]
    public void Dispose_Null_DoesNothing()
    {
        // Arrange
        using var guard = new DisposeGuard<CountingDisposable>(null);

        // Act & Assert
        Should.NotThrow(guard.Dispose);
    }
}
