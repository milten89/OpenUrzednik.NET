using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Fact]
    public async Task ReplaceAsync_StoredDay_ReleasesTheWriteLock()
    {
        // Arrange
        using var days = CreateDays();
        WriteShortDayFile();
        using var day = await MinistryAsync();

        // Act
        var result = await days.ReplaceAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        new FileInfo(MinistryPath).Length.ShouldBeGreaterThan(3);
        ShouldHaveReleasedTheWriteLock(days);
    }

    [Fact]
    public async Task ReplaceAsync_DayNotStored_ReleasesTheWriteLock()
    {
        // Arrange
        using var days = CreateDays();
        using var day = await MinistryAsync();

        // Act
        var result = await days.ReplaceAsync(day, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        File.Exists(MinistryPath).ShouldBeFalse();
        ShouldHaveReleasedTheWriteLock(days);
    }

    [Fact]
    public async Task ReplaceAsync_RenameFails_ThrowsAndReleasesTheWriteLock()
    {
        // Arrange: every rename is refused, so the move of the day's file into the store fails and the replace throws.
        using var days = CreateDays();
        WriteShortDayFile();
        days.MoveFile = static (_, _, _) => throw new IOException("The rename is refused.");
        using var day = await MinistryAsync();

        // Act
        var thrown = await Should.ThrowAsync<IOException>(() => days.ReplaceAsync(day, Token));

        // Assert
        thrown.Message.ShouldBe("The rename is refused.");
        new FileInfo(MinistryPath).Length.ShouldBe(3);
        ShouldHaveReleasedTheWriteLock(days);
    }
}
