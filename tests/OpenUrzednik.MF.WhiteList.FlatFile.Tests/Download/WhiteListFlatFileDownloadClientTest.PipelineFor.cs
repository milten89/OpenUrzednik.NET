using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public void PipelineFor_NoOptions_IsNull()
    {
        // Act & Assert: the Balanced profile's single stream.
        WhiteListFlatFileDownloadClient.PipelineFor(null, 24).ShouldBeNull();
    }

    [Fact]
    public void PipelineFor_SpeedOnEnoughCores_IsTheDefaultPipeline()
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Speed };

        // Act
        var pipeline = WhiteListFlatFileDownloadClient.PipelineFor(options, 3);

        // Assert
        pipeline.ShouldNotBeNull();
        pipeline.BlockLength.ShouldBe(1024 * 1024);
        pipeline.Depth.ShouldBe(8);
        pipeline.Sha512.ShouldBe(ArchivePipelineSettings.DefaultSha512Placement);
    }

    [Fact]
    public void PipelineFor_SpeedOnTwoCores_IsNull()
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Speed };

        // Act & Assert: the profile falls back to the single stream.
        WhiteListFlatFileDownloadClient.PipelineFor(options, 2).ShouldBeNull();
    }

    [Fact]
    public void PipelineFor_PipelinedOnTwoCores_IsTheDefaultPipeline()
    {
        // Arrange: an explicit option wins over the core count.
        var options = new WhiteListFlatFileOptions { DecodeMethod = WhiteListFlatFileDecodeMethod.Pipelined };

        // Act & Assert
        WhiteListFlatFileDownloadClient.PipelineFor(options, 2).ShouldNotBeNull();
    }

    [Fact]
    public void PipelineFor_SingleStreamOnSpeed_IsNull()
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Speed, DecodeMethod = WhiteListFlatFileDecodeMethod.SingleStream };

        // Act & Assert
        WhiteListFlatFileDownloadClient.PipelineFor(options, 24).ShouldBeNull();
    }
}
