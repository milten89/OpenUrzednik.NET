using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileDailyRefreshServiceTest
{
    [Fact]
    public async Task ExecuteAsync_Success_LogsTheDayWithoutIdentifiers()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        (await NextCallAsync()).Succeed(WhiteListFlatFileRefreshSource.Archive, deletedDays: 2);
        await NextTimerAsync();

        // Assert
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Information);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2007, "RefreshSucceeded"));
        entry.Exception.ShouldBeNull();
        entry.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-21",
            ["attempt"] = 1,
            ["source"] = "archive",
            ["activeCount"] = 1234L,
            ["exemptCount"] = 56L,
            ["deletedDays"] = 2,
        }, ignoreOrder: true);
        entry.Template.ShouldContain("{date}");
    }

    [Theory]
    [InlineData(WhiteListFlatFileRefreshSource.HotStore, "hot_store")]
    [InlineData(WhiteListFlatFileRefreshSource.Archive, "archive")]
    [InlineData(WhiteListFlatFileRefreshSource.Download, "download")]
    [InlineData(WhiteListFlatFileRefreshSource.PreviousArchive, "previous_archive")]
    [InlineData(WhiteListFlatFileRefreshSource.MinistryArchive, "ministry_archive")]
    [InlineData((WhiteListFlatFileRefreshSource)99, "unknown")]
    public async Task ExecuteAsync_Success_LogsWhereTheDayCameFrom(WhiteListFlatFileRefreshSource source, string expected)
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        (await NextCallAsync()).Succeed(source);
        await NextTimerAsync();

        // Assert
        _logger.Entries.ShouldHaveSingleItem().Values["source"].ShouldBe(expected);
    }

    [Fact]
    public async Task ExecuteAsync_SuccessOnALaterAttempt_LogsTheAttempt()
    {
        // Arrange
        await StartAsync(Noon);
        _clock.Advance(await FailNextAsync(new TestError("not yet")));

        // Act
        (await NextCallAsync()).Succeed();
        await NextTimerAsync();

        // Assert
        _logger.Entries[1].Values["attempt"].ShouldBe(2);
    }

    [Fact]
    public async Task ExecuteAsync_ReturnedError_LogsAWarningWithTheCodeAndTheNextAttempt()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        await FailNextAsync(new TestError("The day isn't published yet."));

        // Assert
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Warning);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2008, "RefreshAttemptFailed"));
        entry.Exception.ShouldBeNull();
        entry.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-21",
            ["attempt"] = 1,
            ["code"] = TestError.ErrorCode,
            ["nextAttempt"] = "2019-11-21T11:05:00Z",
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task ExecuteAsync_FileSystemFailure_LogsAWarningWithTheException()
    {
        // Arrange
        await StartAsync(Noon);
        var exception = new UnauthorizedAccessException("Access denied.");

        // Act
        (await NextCallAsync()).Throw(exception);
        await NextTimerAsync();

        // Assert
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(OpenUrzednikLogLevel.Warning);
        entry.EventId.ShouldBe(new OpenUrzednikEventId(2009, "RefreshFileSystemFailed"));
        entry.Exception.ShouldBeSameAs(exception);
        entry.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-21",
            ["attempt"] = 1,
            ["nextAttempt"] = "2019-11-21T11:05:00Z",
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task ExecuteAsync_LastAttemptFails_LogsItsWarningThenAnError()
    {
        // Arrange
        await StartAsync(Noon, options => options.MaxRefreshAttempts = 2);
        _clock.Advance(await FailNextAsync(new TestError("not yet")));

        // Act
        await FailNextAsync(new TestError("not yet"));

        // Assert
        var entries = _logger.Entries;
        entries.Select(entry => entry.EventId.Id).ShouldBe([2008, 2008, 2010]);
        entries[1].Values["nextAttempt"].ShouldBe("2019-11-21T23:05:00Z");
        var gaveUp = entries[2];
        gaveUp.Level.ShouldBe(OpenUrzednikLogLevel.Error);
        gaveUp.EventId.ShouldBe(new OpenUrzednikEventId(2010, "RefreshGaveUp"));
        gaveUp.Exception.ShouldBeNull();
        gaveUp.Values.ShouldBe(new Dictionary<string, object?>
        {
            ["date"] = "2019-11-21",
            ["attempts"] = 2,
            ["nextAttempt"] = "2019-11-21T23:05:00Z",
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task ExecuteAsync_FileSystemFailureOnTheLastAttempt_LogsItsWarningThenAnError()
    {
        // Arrange
        await StartAsync(Noon, options => options.MaxRefreshAttempts = 1);

        // Act
        (await NextCallAsync()).Throw(new IOException("The disk is full."));
        await NextTimerAsync();

        // Assert
        _logger.Entries.Select(entry => entry.EventId.Id).ShouldBe([2009, 2010]);
        _logger.Entries[0].Values["nextAttempt"].ShouldBe("2019-11-21T23:05:00Z");
    }

    [Fact]
    public async Task ExecuteAsync_FailureBeforeTheLastAttempt_LogsNoError()
    {
        // Arrange
        await StartAsync(Noon, options => options.MaxRefreshAttempts = 2);

        // Act
        (await NextCallAsync()).Throw(new IOException("The disk is full."));
        await NextTimerAsync();

        // Assert
        _logger.Entries.Select(entry => entry.EventId.Id).ShouldBe([2009]);
    }

    [Fact]
    public async Task ExecuteAsync_Failure_LogsNoMessageOfTheError()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        await FailNextAsync(new TestError("NIP 1120000411 isn't on the list."));

        // Assert
        _logger.Entries.ShouldHaveSingleItem().Values.Values.ShouldNotContain(value => value is string && ((string)value).Contains("1120000411"));
    }
}
