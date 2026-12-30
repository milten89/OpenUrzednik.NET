using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Fact]
    public async Task ImportAsync_NewDay_ReleasesTheWriteLock()
    {
        // Arrange
        using var days = CreateDays();
        using var day = await MinistryAsync();

        // Act
        var result = await days.ImportAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        File.Exists(MinistryPath).ShouldBeTrue();
        ShouldHaveReleasedTheWriteLock(days);
    }

    [Fact]
    public async Task ImportAsync_RenameFails_ThrowsAndReleasesTheWriteLock()
    {
        // Arrange: every rename is refused, so the day's file can't be moved in, nor the store's copy given the day's name.
        using var days = CreateDays();
        days.MoveFile = static (_, _, _) => throw new IOException("The rename is refused.");
        using var day = await MinistryAsync();

        // Act
        var thrown = await Should.ThrowAsync<IOException>(() => days.ImportAsync(day, Token));

        // Assert
        thrown.Message.ShouldBe("The rename is refused.");
        File.Exists(MinistryPath).ShouldBeFalse();
        ShouldHaveReleasedTheWriteLock(days);
    }
}
