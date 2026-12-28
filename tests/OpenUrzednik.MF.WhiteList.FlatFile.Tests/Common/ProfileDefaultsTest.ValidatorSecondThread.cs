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
        ProfileDefaults.ValidatorSecondThread(options).ShouldBe(expected);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, false)]
    [InlineData(WhiteListFlatFileProfile.Memory, true)]
    [InlineData(WhiteListFlatFileProfile.Speed, false)]
    [InlineData(WhiteListFlatFileProfile.Speed, true)]
    public void ValidatorSecondThread_Set_WinsOverTheProfile(WhiteListFlatFileProfile profile, bool secondThread)
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = profile, ValidatorSecondThread = secondThread };

        // Act & Assert
        ProfileDefaults.ValidatorSecondThread(options).ShouldBe(secondThread);
    }

    [Fact]
    public void ValidatorSecondThread_Defaults_IsTheSecondThread()
    {
        // Act & Assert: Balanced, the default profile.
        ProfileDefaults.ValidatorSecondThread(new WhiteListFlatFileOptions()).ShouldBeTrue();
    }
}
