using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class ProfileDefaultsTest
{
    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, 1)]
    [InlineData(WhiteListFlatFileProfile.Memory, 1)]
    [InlineData(WhiteListFlatFileProfile.Speed, 24)]
    public void MaskCandidateParallelism_NotSet_IsTheProfilesDefault(WhiteListFlatFileProfile profile, int expected)
    {
        // Arrange: Speed spreads the candidates over every logical processor, the others keep them on the calling thread (ADR-0027).
        var options = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        ProfileDefaults.MaskCandidateParallelism(options, 24).ShouldBe(expected);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, 4)]
    [InlineData(WhiteListFlatFileProfile.Memory, 2)]
    [InlineData(WhiteListFlatFileProfile.Speed, 1)]
    [InlineData(WhiteListFlatFileProfile.Speed, 48)]
    public void MaskCandidateParallelism_Set_WinsOverTheProfile(WhiteListFlatFileProfile profile, int parallelism)
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = profile, MaskCandidateParallelism = parallelism };

        // Act & Assert
        ProfileDefaults.MaskCandidateParallelism(options, 24).ShouldBe(parallelism);
    }

    [Fact]
    public void MaskCandidateParallelism_Defaults_IsOneThread()
    {
        // Act & Assert: Balanced, the default profile.
        ProfileDefaults.MaskCandidateParallelism(new WhiteListFlatFileOptions(), 24).ShouldBe(1);
    }
}
