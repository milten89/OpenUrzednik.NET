#if NET
using OpenUrzednik.TestCommon;
#endif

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
        // Arrange: a second mapping of the day fails the call at once (CreateDays), where a lookup that maps the day again and again would
        // never end.
        using var days = CreateDays();
        using var day = await MinistryAsync();
        (await days.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await days.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Value.Date.ShouldBe(new DateTime(2019, 11, 21));
        Volatile.Read(ref _mappings.Value).ShouldBe(1);
    }

    [Fact]
    public async Task GetDayAsync_DayMapped_ReturnsTheDaysOwnCompletedTask()
    {
        // Arrange: the first call maps the day; every later one answers with the stored day's completed task (#631).
        using var days = CreateDays();
        using var day = await MinistryAsync();
        (await days.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        var mapped = (await days.GetDayAsync(MinistryDay, Token)).Value;

        // Act
        var first = days.GetDayAsync(MinistryDay, Token);
        var second = days.GetDayAsync(MinistryDay, Token);

        // Assert
        second.ShouldBeSameAs(first);
        first.Status.ShouldBe(TaskStatus.RanToCompletion);
        (await first).Value.ShouldBeSameAs(mapped);
    }

#if NET
    [Fact]
    public async Task GetDayAsync_DayMapped_AllocatesOnlyTheFileCheck()
    {
        // Arrange: a mapped day. A call checks its file through the lease's path (#630) and returns the day's own completed task (#631),
        // so it allocates what that check allocates, and no path or task.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        using var days = CreateDays();
        using var day = await MinistryAsync();
        (await days.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        (await days.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
        var path = MinistryPath;
        // The expected side makes the same file reads as the call (Exists, then Length and LastWriteTimeUtc in DayLease.Maps): on Linux
        // the time read allocates too.
        var expected = ThreadAllocations.Measure(() =>
        {
            var file = new FileInfo(path);
            file.Exists.ShouldBeTrue();
            (file.Length > 0 && file.LastWriteTimeUtc != default).ShouldBeTrue();
        });

        // Act
        var allocated = ThreadAllocations.Measure(() => days.GetDayAsync(MinistryDay, Token).IsCompleted.ShouldBeTrue());

        // Assert
        allocated.ShouldBe(expected, "a call of a mapped day builds no path and no task (performance.md)");
        expected.ShouldBeGreaterThan(0);
    }
#endif
}
