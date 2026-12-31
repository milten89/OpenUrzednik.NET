using System.Net;
using System.Net.Http.Headers;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    // Days from today (Warsaw) and the error a 404 of that day is: not published (today, tomorrow), expired (more than 30 days back),
    // or the plain HttpNotFoundError in between.
    public static TheoryData<int, Type> NotFoundDays => new()
    {
        { 1, typeof(WhiteListFlatFileNotPublishedError) },
        { 0, typeof(WhiteListFlatFileNotPublishedError) },
        { -1, typeof(HttpNotFoundError) },
        { -30, typeof(HttpNotFoundError) },
        { -31, typeof(WhiteListFlatFileExpiredError) },
    };

    [Fact]
    public async Task DownloadAsync_ValidArchive_ReturnsTheDayAndDeletesTheArchive()
    {
        // Arrange
        var sut = CreateSut(Archive("valid.7z"), out var handler);

        // Act
        var result = await sut.DownloadAsync(Day.AddHours(18), TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        handler.Request!.RequestUri.ShouldBe(new Uri("https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20191121.7z"));
        handler.Request.Method.ShouldBe(HttpMethod.Get);
    }

    [Fact]
    public async Task DownloadAsync_WrittenFileDamaged_ReturnsBlockDamagedAndLeavesNoFile()
    {
        // Arrange: the archive is fine, but the day file decoded from it changes before the client checks it.
        var sut = CreateSut(Archive("valid.7z"), Damage);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileBlockDamagedError>(result);
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_DayDisposed_DeletesTheWorkingFile()
    {
        // Arrange
        var sut = CreateSut(Archive("valid.7z"), out _);
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Act
        result.Value.Dispose();

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_ValidArchive_DecodesTheHashesInOrder()
    {
        // Arrange
        var sut = CreateSut(Archive("valid.7z"), out _);
        using var day = (await sut.DownloadAsync(Day, TestContext.Current.CancellationToken)).Value;
        var hashes = new WhiteListFlatFileHash[ArchiveFixtures.ActiveCount + 1];

        // Act
        int read;
        using (var reader = day.OpenActive())
            read = await reader.ReadAsync(hashes, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(ArchiveFixtures.ActiveCount);
        hashes.Take(read).ShouldBe(hashes.Take(read).OrderBy(h => h));
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(2, 23)]
    [InlineData(400, 0)]
    public async Task DownloadAsync_AfterTomorrow_ReturnsValidationErrorWithoutARequest(int days, int hours)
    {
        // Arrange
        var sut = CreateSut(Archive("valid.7z"), out var handler);
        var date = Day.AddDays(days).AddHours(hours);

        // Act
        var result = await sut.DownloadAsync(date, TestContext.Current.CancellationToken);

        // Assert
        var error = ShouldFailWith<ValidationError<DateTime>>(result);
        error.Value.ShouldBe(Day.AddDays(days));
        error.Name.ShouldBe("date");
        handler.Request.ShouldBeNull();
    }

    [Fact]
    public async Task DownloadAsync_Tomorrow_SendsTheRequest()
    {
        // Arrange
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.NotFound), out var handler);

        // Act
        await sut.DownloadAsync(Day.AddDays(1).AddHours(23), TestContext.Current.CancellationToken);

        // Assert
        handler.Request!.RequestUri!.AbsolutePath.ShouldBe("/plikplaski/20191122.7z");
    }

    [Theory]
    [MemberData(nameof(NotFoundDays))]
    public async Task DownloadAsync_NotFound_ReturnsTheErrorOfTheDay(int days, Type errorType)
    {
        // Arrange
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.NotFound), out _);

        // Act
        var result = await sut.DownloadAsync(Day.AddDays(days), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        _directory.Files().ShouldBeEmpty();
        var error = result.Errors.ShouldHaveSingleItem();
        error.GetType().ShouldBe(errorType);
        error.ShouldBeAssignableTo<HttpNotFoundError>()!.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var date = error switch
        {
            WhiteListFlatFileNotPublishedError notPublished => notPublished.Date,
            WhiteListFlatFileExpiredError expired => expired.Date,
            _ => Day.AddDays(days),
        };
        date.ShouldBe(Day.AddDays(days));
    }

    [Fact]
    public async Task DownloadAsync_RateLimitedWithoutRetryAfter_ReturnsRateLimitErrorUntilMidnight()
    {
        // Arrange
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.TooManyRequests), out _);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        var error = ShouldFailWith<WhiteListFlatFileRateLimitExceededError>(result);
        error.RetryAfter.ShouldBe(TimeSpan.FromHours(12));
        error.RetryAfterEstimated.ShouldBeTrue();
        error.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task DownloadAsync_RateLimitedWithRetryAfter_ReturnsRateLimitErrorWithTheServersDelay()
    {
        // Arrange
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
        var sut = CreateSut(response, out _);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        var error = ShouldFailWith<WhiteListFlatFileRateLimitExceededError>(result);
        error.RetryAfter.ShouldBe(TimeSpan.FromSeconds(30));
        error.RetryAfterEstimated.ShouldBeFalse();
    }

    [Fact]
    public async Task DownloadAsync_ServiceUnavailable_ReturnsTheSharedError()
    {
        // Arrange
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), out _);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<HttpServiceUnavailableError>(result);
    }

    [Fact]
    public async Task DownloadAsync_ArchiveOverTheLimit_ReturnsSerializationError()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var sut = CreateSut(Archive("valid.7z"), out _, maxArchiveLength: archive.Length - 1);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<SerializationError>(result).Message.ShouldContain("exceeds the limit");
    }

    [Fact]
    public async Task DownloadAsync_ArchiveAtTheLimit_ReturnsTheDay()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var sut = CreateSut(Archive("valid.7z"), out _, maxArchiveLength: archive.Length);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
    }

    [Fact]
    public async Task DownloadAsync_ArchiveOfAnotherDay_ReturnsDateMismatch()
    {
        // Arrange
        var sut = CreateSut(Archive("another-day.7z"), out _);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileDateMismatchError>(result).ExpectedDate.ShouldBe(Day);
    }

    [Theory]
    [InlineData("malformed-json.7z", typeof(SerializationError))]
    [InlineData("checksum-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError))]
    [InlineData("unsorted.7z", typeof(WhiteListFlatFileNotSortedError))]
    public async Task DownloadAsync_DamagedArchive_ReturnsItsErrorAndLeavesNoFile(string fixture, Type errorType)
    {
        // Arrange
        var sut = CreateSut(Archive(fixture), out _);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().GetType().ShouldBe(errorType);
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Cancelled_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut(Archive("valid.7z"), out _);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.DownloadAsync(Day, cts.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_CancelledWhileDecoding_ThrowsAndLeavesNoFile()
    {
        // Arrange: the token is cancelled when the body has been read, so the download succeeds and the decoding is cancelled
        using var cts = new CancellationTokenSource();
        using var body = new CancellingStream(ArchiveFixtures.Bytes("valid.7z"), cts);
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(body),
        };
        var sut = CreateSut(response, out _);

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.DownloadAsync(Day, cts.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_WorkDirectoryMissing_CreatesIt()
    {
        // Arrange
        var handler = new OpenUrzednik.TestCommon.StubHttpMessageHandler(Archive("valid.7z"));
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        var workDirectory = Path.Join(_directory.File("nested"), "work");
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = workDirectory },
            new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now));

        // Act
        using var day = (await sut.DownloadAsync(Day, TestContext.Current.CancellationToken)).Value;

        // Assert
        Directory.GetFiles(workDirectory).ShouldHaveSingleItem().ShouldEndWith(".bin");
    }

    [Fact]
    public async Task DownloadAsync_OtherLayoutAccepted_LogsLayoutAcceptedForTheDownload()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateLayoutSut(acceptOtherArchiveLayouts: true, logger, tracer, Archive("plain-header.7z"));

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveLayoutAccepted, null, LayoutAcceptedTemplate,
            "date", "2019-11-21", "operation", "DownloadAsync", "refusal", SevenZipPackedHeader.PlainMessage);
        span.Received(1).SetTag("mf_white_list_flat_file.layout_accepted", true);
    }
}
