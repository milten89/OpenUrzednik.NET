using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileRepairServiceTest
{
    [Fact]
    public async Task ExecuteAsync_Success_LogsTheRepair()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);

        // Act
        (await NextRepairAsync()).Succeed(WhiteListFlatFileRefreshSource.MinistryArchive);
        var entry = await NextEntryAsync();

        // Assert
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Information);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2012, "RepairSucceeded"));
        entry.Exception.ShouldBeNull();
        entry.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-20",
            ["attempt"] = 1,
            ["source"] = "ministry_archive",
            ["activeCount"] = 1234L,
            ["exemptCount"] = 56L,
        }, ignoreOrder: true);
        entry.Template.ShouldContain("{date}");
    }

    [Fact]
    public async Task ExecuteAsync_ReturnedError_LogsAWarningWithTheCodeAndTheNextAttempt()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);

        // Act
        await FailNextAsync(new TestError("NIP 1120000411 isn't on the list."));
        var entry = await NextEntryAsync();

        // Assert: the error's message stays out.
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Warning);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2013, "RepairAttemptFailed"));
        entry.Exception.ShouldBeNull();
        entry.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-20",
            ["attempt"] = 1,
            ["code"] = TestError.ErrorCode,
            ["nextAttempt"] = "2019-11-21T11:05:00Z",
        }, ignoreOrder: true);
        entry.Template.ShouldContain("{date}");
        Logger.Entries.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ExecuteAsync_FileSystemFailure_LogsAWarningWithTheException()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        var exception = new UnauthorizedAccessException("Access denied.");

        // Act
        (await NextRepairAsync()).Throw(exception);
        var entry = await NextEntryAsync();

        // Assert
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Warning);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2014, "RepairFileSystemFailed"));
        entry.Exception.ShouldBeSameAs(exception);
        entry.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-20",
            ["attempt"] = 1,
            ["nextAttempt"] = "2019-11-21T11:05:00Z",
        }, ignoreOrder: true);
        entry.Template.ShouldContain("{date}");
    }

    [Fact]
    public async Task ExecuteAsync_DayGoneAfterAFailedAttempt_LogsThatItIsMissing()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        (await NextRepairAsync()).Throw(new IOException("The disk is full."));
        Clock.Advance(await NextTimerAsync());
        await NextEntryAsync();

        // Act
        (await NextRepairAsync()).Fail(new WhiteListFlatFileDayNotFoundError("The hot store doesn't have the day.", Day));
        var entry = await NextEntryAsync();

        // Assert
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Warning);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2016, "RepairDayMissing"));
        entry.Exception.ShouldBeNull();
        entry.Values.ShouldBe(new Dictionary<string, object?> { ["date"] = "2019-11-20", ["attempt"] = 2 }, ignoreOrder: true);
        entry.Template.ShouldContain("{date}");
    }

    [Fact]
    public async Task ExecuteAsync_LastAttemptFails_LogsItsWarningThenAnError()
    {
        // Arrange
        await StartAsync(options => options.MaxRefreshAttempts = 2);
        _store.Report(Day);
        Clock.Advance(await FailNextAsync(new TestError("not now")));
        await NextEntryAsync();

        // Act
        (await NextRepairAsync()).Fail(new TestError("not now"));
        var warning = await NextEntryAsync();
        var gaveUp = await NextEntryAsync();

        // Assert
        warning.EventId.Id.ShouldBe(2013);
        warning.Values["attempt"].ShouldBe(2);
        warning.Values["nextAttempt"].ShouldBe("none");
        gaveUp.Level.ShouldBe(OpenUrzednikLogLevel.Error);
        gaveUp.EventId.ShouldBe(new OpenUrzednikEventId(2015, "RepairGaveUp"));
        gaveUp.Exception.ShouldBeNull();
        gaveUp.Values.ShouldBe(new Dictionary<string, object?> { ["date"] = "2019-11-20", ["attempts"] = 2 }, ignoreOrder: true);
        gaveUp.Template.ShouldContain("{date}");
    }

    [Fact]
    public async Task ExecuteAsync_FileSystemFailureOnTheLastAttempt_LogsItsWarningThenAnError()
    {
        // Arrange
        await StartAsync(options => options.MaxRefreshAttempts = 1);
        _store.Report(Day);

        // Act
        (await NextRepairAsync()).Throw(new IOException("The disk is full."));
        var warning = await NextEntryAsync();
        var gaveUp = await NextEntryAsync();

        // Assert
        warning.EventId.Id.ShouldBe(2014);
        warning.Values["nextAttempt"].ShouldBe("none");
        gaveUp.EventId.Id.ShouldBe(2015);
    }
}
