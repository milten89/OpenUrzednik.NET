using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

// Moved from the flat-file tests with ProfileDefaults.ReadMethod (#360): the package that builds the disk store applies the profile.
public sealed partial class ProfileDefaultsTest
{
    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileProfile.Memory, WhiteListFlatFileReadMethod.RandomAccess)]
    [InlineData(WhiteListFlatFileProfile.Speed, WhiteListFlatFileReadMethod.MemoryMapped)]
    public void ReadMethod_NotSet_IsTheProfilesDefault(WhiteListFlatFileProfile profile, WhiteListFlatFileReadMethod expected)
    {
        // Arrange: the Memory profile reads with file reads, the others map the day file (ADR-0027).
        var options = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        ProfileDefaults.ReadMethod(options, new WhiteListFlatFileDiskStoreOptions()).ShouldBe(expected);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, WhiteListFlatFileReadMethod.RandomAccess)]
    [InlineData(WhiteListFlatFileProfile.Memory, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileProfile.Speed, WhiteListFlatFileReadMethod.RandomAccess)]
    [InlineData(WhiteListFlatFileProfile.Speed, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileProfile.Memory, WhiteListFlatFileReadMethod.RandomAccess)]
    public void ReadMethod_Set_WinsOverTheProfile(WhiteListFlatFileProfile profile, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        ProfileDefaults.ReadMethod(options, new WhiteListFlatFileDiskStoreOptions { ReadMethod = readMethod }).ShouldBe(readMethod);
    }

    [Fact]
    public void ReadMethod_Defaults_IsTheMapping()
    {
        // Act & Assert: Balanced, the default profile.
        ProfileDefaults.ReadMethod(new WhiteListFlatFileOptions(), new WhiteListFlatFileDiskStoreOptions()).ShouldBe(WhiteListFlatFileReadMethod.MemoryMapped);
    }
}
