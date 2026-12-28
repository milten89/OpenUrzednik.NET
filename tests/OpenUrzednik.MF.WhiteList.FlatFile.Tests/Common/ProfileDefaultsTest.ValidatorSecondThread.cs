using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class ProfileDefaultsTest
{
    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, true)]
    [InlineData(WhiteListFlatFileProfile.Memory, false)]
    [InlineData(WhiteListFlatFileProfile.Speed, true)]
    public void ValidatorSecondThread_NotSet_IsTheProfilesDefault(WhiteListFlatFileProfile profile, bool expected)
    {
        // Arrange: Memory checks on one thread, the other profiles run the structural checks on a second one (ADR-0027).
        var options = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        ProfileDefaults.ValidatorSecondThread(options, 24).ShouldBe(expected);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, false, 24)]
    [InlineData(WhiteListFlatFileProfile.Memory, true, 24)]
    [InlineData(WhiteListFlatFileProfile.Speed, false, 24)]
    [InlineData(WhiteListFlatFileProfile.Speed, true, 24)]
    [InlineData(WhiteListFlatFileProfile.Balanced, true, 1)]
    [InlineData(WhiteListFlatFileProfile.Speed, true, 2)]
    [InlineData(WhiteListFlatFileProfile.Balanced, false, 1)]
    public void ValidatorSecondThread_Set_WinsOverTheProfileAndTheProcessorCount(WhiteListFlatFileProfile profile, bool secondThread, int processors)
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = profile, ValidatorSecondThread = secondThread };

        // Act & Assert
        ProfileDefaults.ValidatorSecondThread(options, processors).ShouldBe(secondThread);
    }

    [Fact]
    public void ValidatorSecondThread_Defaults_IsTheSecondThread()
    {
        // Act & Assert: Balanced, the default profile.
        ProfileDefaults.ValidatorSecondThread(new WhiteListFlatFileOptions(), 24).ShouldBeTrue();
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, 1, false)]
    [InlineData(WhiteListFlatFileProfile.Balanced, 2, false)]
    [InlineData(WhiteListFlatFileProfile.Balanced, 3, true)]
    [InlineData(WhiteListFlatFileProfile.Speed, 2, false)]
    [InlineData(WhiteListFlatFileProfile.Speed, 3, true)]
    [InlineData(WhiteListFlatFileProfile.Memory, 3, false)]
    [InlineData(WhiteListFlatFileProfile.Memory, 64, false)]
    public void ValidatorSecondThread_NotSetOnFewCores_StaysOnOneThreadBelowThree(WhiteListFlatFileProfile profile, int processors, bool expected)
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        ProfileDefaults.ValidatorSecondThread(options, processors).ShouldBe(expected);
    }

    [Fact]
    public void ValidatorSecondThread_MinProcessors_IsThree()
    {
        // Act & Assert: the maintainer's decision of 28.12.2026 (ADR-0027).
        ProfileDefaults.MinProcessorsForValidatorSecondThread.ShouldBe(3);
    }
}
