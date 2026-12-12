using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

public class WhiteListFlatFileTelemetryTest
{
    [Fact]
    public void SourceName_Always_EqualsThePackageId()
    {
        // Arrange
        var packageId = typeof(WhiteListFlatFileTelemetry).Assembly.GetName().Name;

        // Act
        var sourceName = WhiteListFlatFileTelemetry.SourceName;

        // Assert
        sourceName.ShouldBe("OpenUrzednik.MF.WhiteList.FlatFile");
        sourceName.ShouldBe(packageId);
    }
}
