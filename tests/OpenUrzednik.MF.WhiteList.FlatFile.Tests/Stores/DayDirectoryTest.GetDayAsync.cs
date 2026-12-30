using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task GetDayAsync_DamagedFileRemovedOrQuarantined_ReleasesTheWriteLock(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange
        using var days = CreateDays(damagedDay);
        WriteShortDayFile();

        // Act
        var result = await days.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>();
        File.Exists(MinistryPath).ShouldBeFalse();
        ShouldHaveReleasedTheWriteLock(days);
    }

    [Fact]
    public async Task GetDayAsync_DamagedFileCannotBeRenamed_ThrowsAndReleasesTheWriteLock()
    {
        // Arrange: the quarantine's rename is refused, so the failure propagates (ADR-0027) and the file stays.
        using var days = CreateDays(WhiteListFlatFileDamagedDay.Quarantine);
        days.MoveFile = static (_, _, _) => throw new IOException("The rename is refused.");
        WriteShortDayFile();

        // Act
        var thrown = await Should.ThrowAsync<IOException>(() => days.GetDayAsync(MinistryDay, Token));

        // Assert
        thrown.Message.ShouldBe("The rename is refused.");
        File.Exists(MinistryPath).ShouldBeTrue();
        ShouldHaveReleasedTheWriteLock(days);
    }

    [Fact]
    public async Task GetDayAsync_DayStored_MapsItOnce()
    {
        // Arrange: a second mapping of the day fails the call at once, where a lookup that maps the day again and again would never end.
        using var days = CreateDays();
        using var day = await MinistryAsync();
        (await days.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        var mappings = 0;
        days.AfterMapping = (_, _) => Interlocked.Increment(ref mappings) == 1
            ? Task.CompletedTask
            : throw new InvalidOperationException("The day was mapped a second time.");

        // Act
        var result = await days.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Value.Date.ShouldBe(new DateTime(2019, 11, 21));
        Volatile.Read(ref mappings).ShouldBe(1);
    }
}
