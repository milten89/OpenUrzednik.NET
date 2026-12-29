using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class ProfileDefaultsTest
{
    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, 24, WhiteListFlatFileDecodeMethod.SingleStream)]
    [InlineData(WhiteListFlatFileProfile.Memory, 24, WhiteListFlatFileDecodeMethod.SingleStream)]
    [InlineData(WhiteListFlatFileProfile.Speed, 24, WhiteListFlatFileDecodeMethod.Pipelined)]
    [InlineData(WhiteListFlatFileProfile.Speed, 3, WhiteListFlatFileDecodeMethod.Pipelined)]
    public void DecodeMethod_NotSet_IsTheProfilesDefault(WhiteListFlatFileProfile profile, int processorCount, WhiteListFlatFileDecodeMethod expected)
    {
        // Arrange: Speed decodes through the pipeline, the others on one stream (ADR-0027).
        var options = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        ProfileDefaults.DecodeMethod(options, processorCount).ShouldBe(expected);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void DecodeMethod_SpeedOnAFewCores_FallsBackToTheSingleStream(int processorCount)
    {
        // Arrange: with fewer than three logical processors the producer has no core of its own.
        var options = new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Speed };

        // Act & Assert
        ProfileDefaults.DecodeMethod(options, processorCount).ShouldBe(WhiteListFlatFileDecodeMethod.SingleStream);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, 24, WhiteListFlatFileDecodeMethod.Pipelined)]
    [InlineData(WhiteListFlatFileProfile.Memory, 24, WhiteListFlatFileDecodeMethod.Pipelined)]
    [InlineData(WhiteListFlatFileProfile.Speed, 24, WhiteListFlatFileDecodeMethod.SingleStream)]
    [InlineData(WhiteListFlatFileProfile.Speed, 2, WhiteListFlatFileDecodeMethod.Pipelined)]
    [InlineData(WhiteListFlatFileProfile.Speed, 1, WhiteListFlatFileDecodeMethod.Pipelined)]
    [InlineData(WhiteListFlatFileProfile.Balanced, 1, WhiteListFlatFileDecodeMethod.SingleStream)]
    public void DecodeMethod_Set_WinsOverTheProfileAndTheCores(WhiteListFlatFileProfile profile, int processorCount, WhiteListFlatFileDecodeMethod method)
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = profile, DecodeMethod = method };

        // Act & Assert
        ProfileDefaults.DecodeMethod(options, processorCount).ShouldBe(method);
    }

    [Fact]
    public void DecodeMethod_Defaults_IsTheSingleStream()
    {
        // Act & Assert: Balanced, the default profile.
        ProfileDefaults.DecodeMethod(new WhiteListFlatFileOptions(), 24).ShouldBe(WhiteListFlatFileDecodeMethod.SingleStream);
    }

    [Fact]
    public void DecodeMethod_PipelinedProcessorCount_IsThree()
    {
        // Act & Assert: the maintainer's decision on #487.
        ProfileDefaults.PipelinedProcessorCount.ShouldBe(3);
    }
}
