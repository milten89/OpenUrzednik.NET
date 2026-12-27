#if NET
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.MultiBuffer;

public sealed partial class MultiBufferSha512Test
{
    [Theory]
    [InlineData(true, true, 8)]
    [InlineData(true, false, 8)]
    [InlineData(false, true, 4)]
    [InlineData(false, false, 1)]
    public void WidestFor_HardwareVectors_IsTheWidestPass(bool vector512, bool vector256, int expected)
    {
        // Act
        var widest = MultiBufferSha512.WidestFor(vector512, vector256);

        // Assert
        widest.ShouldBe(expected);
    }
}
#endif
