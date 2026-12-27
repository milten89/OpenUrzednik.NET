using System.Net;
using System.Net.Mime;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.IntegrationTests.Nbp.WireMock;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace OpenUrzednik.IntegrationTests.MF.WhiteList.WireMock;

// The flat-file download client against a server that answers like the ministry's host, and every ADR-0031 error path (ADR-0027). The
// archives are the 7z fixtures built from the ministry's test JSON of 21.11.2019 (no test archive is published); one archive is one
// answer, so there is no empty answer to test.
public sealed class WhiteListFlatFileDownloadClientWireMockTest : IDisposable
{
    private const string Directory = "/plikplaski/";

    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixtures' day, and midnight is 12 hours away.
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly WireMockServer _server = LoopbackWireMockServer.StartHttps();
    private readonly List<HttpClient> _httpClients = [];
    private readonly string _workDirectory = Path.Join(Path.GetTempPath(), "oun-flat-file-wiremock-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        _server.Dispose();
        if (System.IO.Directory.Exists(_workDirectory))
            System.IO.Directory.Delete(_workDirectory, recursive: true);
    }

    private WhiteListFlatFileDownloadClient CreateSut(TimeSpan? timeout = null, FakeTimeProvider? clock = null)
    {
        var handler = new HttpClientHandler
        {
            CheckCertificateRevocationList = true,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        // A plain HttpClient: the directory, timeout and work directory go to the client, the HttpClient isn't configured.
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient,
            new WhiteListFlatFileOptions { DownloadUrl = _server.Urls[0] + Directory, Timeout = timeout, WorkDirectory = _workDirectory }, clock ?? new FakeTimeProvider(Now));
    }

    private static string PathOf(DateTime date) => Directory + date.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".7z";

    private static byte[] Fixture(string name)
    {
        using var resource = typeof(WhiteListFlatFileDownloadClientWireMockTest).Assembly.GetManifestResourceStream("flat-file-" + name)
            ?? throw new InvalidOperationException($"No embedded fixture {name}.");
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }

    private void GivenArchive(string path, string fixture)
        => _server.Given(Request.Create().WithPath(path).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(HttpStatusCode.OK).WithHeader("Content-Type", "application/x-7z-compressed").WithBody(Fixture(fixture)));

    private void GivenStatus(string path, HttpStatusCode statusCode, string? body = null)
    {
        var response = Response.Create().WithStatusCode(statusCode);
        if (body is not null)
            response = response.WithHeader("Content-Type", MediaTypeNames.Text.Plain).WithBody(body);
        _server.Given(Request.Create().WithPath(path).UsingGet()).RespondWith(response);
    }

    // Nothing is left in the work directory: the archive is always deleted, and a day's working file only kept on success.
    private string[] WorkFiles() => System.IO.Directory.Exists(_workDirectory) ? System.IO.Directory.GetFiles(_workDirectory) : [];

    private static Task<OpenUrzednikResult<WhiteListFlatFileDay>> DownloadAsync(WhiteListFlatFileDownloadClient sut, DateTime? date = null)
        => sut.DownloadAsync(date ?? Day, TestContext.Current.CancellationToken);

    [Fact]
    public async Task DownloadAsync_Returns200WithTheArchive_ReturnsTheVerifiedDay()
    {
        // Arrange
        GivenArchive(PathOf(Day), "valid.7z");

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        result.IsSuccess.ShouldBeTrue();
        using var day = result.Value;
        day.Date.ShouldBe(Day);
        day.ActiveCount.ShouldBe(15);
        day.ExemptCount.ShouldBe(2);
        day.TransformationCount.ShouldBe(5000);
        WorkFiles().ShouldHaveSingleItem().ShouldEndWith(".bin");
        var entry = _server.LogEntries.ShouldHaveSingleItem();
        entry.RequestMessage!.Method.ShouldBe(HttpMethod.Get.Method);
        entry.RequestMessage.Path.ShouldBe("/plikplaski/20191121.7z");
        entry.RequestMessage.Headers!["Accept"].ShouldContain("*/*");
    }

    [Fact]
    public async Task DownloadAsync_Returns200WithMalformedJson_ReturnsSerializationError()
    {
        // Arrange: an archive of the right layout whose JSON is cut, hand-built, the ministry can't produce it
        GivenArchive(PathOf(Day), "malformed-json.7z");

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>().ToException().ShouldBeOfType<OpenUrzednikSerializationException>();
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Returns200WithAnotherDay_ReturnsDateMismatch()
    {
        // Arrange
        GivenArchive(PathOf(Day), "another-day.7z");

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>().ExpectedDate.ShouldBe(Day);
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Returns200WithAWrongChecksum_ReturnsChecksumMismatch()
    {
        // Arrange
        GivenArchive(PathOf(Day), "checksum-wrong.7z");

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>().Algorithm.ShouldBe("SHA-512");
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Returns400_ReturnsBadRequestErrorWithTheServersMessage()
    {
        // Arrange
        GivenStatus(PathOf(Day), HttpStatusCode.BadRequest, "Bad request");

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpBadRequestError>();
        error.Message.ShouldEndWith("20191121.7z: Bad request");
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(400);
        WorkFiles().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task DownloadAsync_Returns401Or403_ReturnsUnauthorizedError(HttpStatusCode statusCode)
    {
        // Arrange
        GivenStatus(PathOf(Day), statusCode);

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpUnauthorizedError>().Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe((int)statusCode);
        WorkFiles().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task DownloadAsync_Returns404ForTodayOrTomorrow_ReturnsNotPublishedWithTheDay(int days)
    {
        // Arrange
        GivenStatus(PathOf(Day.AddDays(days)), HttpStatusCode.NotFound);

        // Act
        var result = await DownloadAsync(CreateSut(), Day.AddDays(days));

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileNotPublishedError>();
        error.Date.ShouldBe(Day.AddDays(days));
        error.Metadata[WhiteListFlatFileNotPublishedError.DateMetadataKey].ShouldBe(Day.AddDays(days).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(404);
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Returns404ForADayOver30DaysBack_ReturnsExpiredWithTheDay()
    {
        // Arrange
        var date = Day.AddDays(-31);
        GivenStatus(PathOf(date), HttpStatusCode.NotFound);

        // Act
        var result = await DownloadAsync(CreateSut(), date);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileExpiredError>().Date.ShouldBe(date);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-30)]
    public async Task DownloadAsync_Returns404ForAKeptDay_ReturnsHttpNotFoundError(int days)
    {
        // Arrange
        GivenStatus(PathOf(Day.AddDays(days)), HttpStatusCode.NotFound);

        // Act
        var result = await DownloadAsync(CreateSut(), Day.AddDays(days));

        // Assert
        result.Errors.ShouldHaveSingleItem().GetType().ShouldBe(typeof(HttpNotFoundError));
    }

    [Fact]
    public async Task DownloadAsync_Returns429WithRetryAfter_ReturnsRateLimitErrorWithTheServersDelay()
    {
        // Arrange
        _server.Given(Request.Create().WithPath(PathOf(Day)).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(HttpStatusCode.TooManyRequests).WithHeader("Retry-After", "30"));

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileRateLimitExceededError>();
        error.RetryAfter.ShouldBe(TimeSpan.FromSeconds(30));
        error.RetryAfterEstimated.ShouldBeFalse();
        error.Metadata[WhiteListFlatFileRateLimitExceededError.RetryAfterEstimatedMetadataKey].ShouldBe(false);
    }

    [Fact]
    public async Task DownloadAsync_Returns429WithoutRetryAfter_ReturnsRateLimitErrorUntilMidnight()
    {
        // Arrange
        GivenStatus(PathOf(Day), HttpStatusCode.TooManyRequests);

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileRateLimitExceededError>();
        error.RetryAfter.ShouldBe(TimeSpan.FromHours(12));
        error.RetryAfterEstimated.ShouldBeTrue();
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(429);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task DownloadAsync_Returns5xx_ReturnsServiceUnavailableError(HttpStatusCode statusCode)
    {
        // Arrange
        GivenStatus(PathOf(Day), statusCode);

        // Act
        var result = await DownloadAsync(CreateSut());

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpServiceUnavailableError>().Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe((int)statusCode);
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_ConnectionFails_ReturnsConnectionFailedError()
    {
        // Arrange
        var sut = CreateSut();
        _server.Stop();

        // Act
        var result = await DownloadAsync(sut);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeOfType<HttpRequestException>();
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Timeout_ReturnsRequestTimeoutError()
    {
        // Arrange
        _server.Given(Request.Create().WithPath(PathOf(Day)).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(HttpStatusCode.OK).WithBody(Fixture("valid.7z")).WithDelay(WhiteListWireMockServerExtensions.SlowResponseDelay));
        var clock = new FakeTimeProvider(Now);
        var sut = CreateSut(timeout: TimeSpan.FromSeconds(0.1), clock);

        // Act: the deadline runs on the client's clock, the server's delay on the real one
        var started = TimeProvider.System.GetTimestamp();
        var call = DownloadAsync(sut);
        clock.Advance(TimeSpan.FromSeconds(0.1));
        var result = await call;
        var elapsed = TimeProvider.System.GetElapsedTime(started);

        // Assert
        elapsed.ShouldBeLessThan(WhiteListWireMockServerExtensions.GaveUpWithin);
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromSeconds(0.1));
        WorkFiles().ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_CancelledBeforeTimeout_ThrowsOperationCanceledException()
    {
        // Arrange
        _server.Given(Request.Create().WithPath(PathOf(Day)).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(HttpStatusCode.OK).WithBody(Fixture("valid.7z")).WithDelay(WhiteListWireMockServerExtensions.SlowResponseDelay));
        // The real clock: the caller gives up before the server's real delay ends.
        using var cts = TimeProviderCancellation.CreateSource(TimeProvider.System, TimeSpan.FromMilliseconds(100));
        var sut = CreateSut();

        // Act
        // The real clock: the server answers on it.
        var started = TimeProvider.System.GetTimestamp();
        await Should.ThrowAsync<OperationCanceledException>(async () => _ = await sut.DownloadAsync(Day, cts.Token));
        var elapsed = TimeProvider.System.GetElapsedTime(started);

        // Assert
        elapsed.ShouldBeLessThan(WhiteListWireMockServerExtensions.GaveUpWithin);
        WorkFiles().ShouldBeEmpty();
    }
}
