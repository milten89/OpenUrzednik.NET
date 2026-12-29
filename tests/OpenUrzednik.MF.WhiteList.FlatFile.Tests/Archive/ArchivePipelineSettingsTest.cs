using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed class ArchivePipelineSettingsTest
{
    [Fact]
    public void Defaults_Always_AreOneMebibyteBlocksEightDeep()
    {
        // Act
        var sut = new ArchivePipelineSettings();

        // Assert: 8 MiB of buffers (#487).
        sut.BlockLength.ShouldBe(1024 * 1024);
        sut.Depth.ShouldBe(8);
        sut.Started.ShouldBeNull();
    }
}
