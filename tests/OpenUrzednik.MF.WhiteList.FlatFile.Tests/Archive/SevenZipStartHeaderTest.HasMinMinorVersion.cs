using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipStartHeaderTest
{
    [Theory]
    [InlineData(3)]     // the oldest accepted
    [InlineData(4)]     // the ministry's and 7-Zip 26.06's
    [InlineData(255)]
    public void HasMinMinorVersion_ThreeOrLater_IsTrue(byte minor)
    {
        // Arrange
        var header = ValidHeader();
        header[7] = minor;

        // Act & Assert
        SevenZipStartHeader.HasMinMinorVersion(header).ShouldBeTrue();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public void HasMinMinorVersion_Older_IsFalse(byte minor)
    {
        // Arrange
        var header = ValidHeader();
        header[7] = minor;

        // Act & Assert
        SevenZipStartHeader.HasMinMinorVersion(header).ShouldBeFalse();
    }
}
