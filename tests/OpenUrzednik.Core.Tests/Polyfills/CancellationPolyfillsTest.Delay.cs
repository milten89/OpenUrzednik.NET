using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

// TestCommon's Task.Delay(TimeSpan, TimeProvider, CancellationToken) for .NET Framework behaves as .NET's own, which runs on .NET.
public partial class CancellationPolyfillsTest
{
    [Fact]
    public void Delay_NullTimeProvider_ThrowsBeforeReturningATask()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = Task.Delay(TimeSpan.Zero, null!, TestContext.Current.CancellationToken); });
    }
}
