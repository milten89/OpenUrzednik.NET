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

    [Fact]
    public void Sha512_Default_IsThePlacementThatMeasuredFasterOnThisBuild()
    {
        // Act
        var sut = new ArchivePipelineSettings();

        // Assert: both builds start inline; the benchmark of #487 may move one of them to the thread (a per-build constant).
#if NET
        sut.Sha512.ShouldBe(Sha512Placement.Inline);
#else
        sut.Sha512.ShouldBe(Sha512Placement.Inline);
#endif
        ArchivePipelineSettings.DefaultSha512Placement.ShouldBe(sut.Sha512);
    }
}
