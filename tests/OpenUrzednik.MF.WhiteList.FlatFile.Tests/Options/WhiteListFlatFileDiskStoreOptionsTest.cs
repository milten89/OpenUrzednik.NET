using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

// The disk store's settings; the store's own tests check what each setting does.
public sealed partial class WhiteListFlatFileDiskStoreOptionsTest
{
    [Fact]
    public void DamagedDay_NotSet_IsKeep()
    {
        // Act
        var damagedDay = new WhiteListFlatFileDiskStoreOptions().DamagedDay;

        // Assert
        damagedDay.ShouldBe(WhiteListFlatFileDamagedDay.Keep);
    }

    [Fact]
    public void ReadMethod_NotSet_IsNull()
    {
        // Act & Assert
        new WhiteListFlatFileDiskStoreOptions().ReadMethod.ShouldBeNull();
    }
}
