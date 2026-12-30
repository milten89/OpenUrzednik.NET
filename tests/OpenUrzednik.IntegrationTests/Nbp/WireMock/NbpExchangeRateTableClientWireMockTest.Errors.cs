using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Nbp;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.IntegrationTests.Nbp.WireMock;

// ADR-0031 error paths, the same set as for the gold price client.
public sealed partial class NbpExchangeRateTableClientWireMockTest
{
    [Fact]
    public async Task GetTopCountAsync_Returns400_ReturnsBadRequestErrorWithServerMessage()
    {
        // Arrange
        // The validators stop over-limit requests, so a valid request gets the captured over-limit response.
        _server.GivenError($"{BasePath}/a/last/10", HttpStatusCode.BadRequest, "error-400-tables-top-count.txt");

        // Act
        var result = await CreateSut().GetTopCountAsync(TableType.A, 10, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpBadRequestError>();
        error.Message.ShouldEndWith(": 400 BadRequest - Przekroczony limit 67 wyników / Maximum size of 67 data series has been exceeded");
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(400);
    }

    [Fact]
    public async Task GetBuySellAsync_DateRange_Returns400_ReturnsBadRequestErrorWithServerMessage()
    {
        // Arrange
        // The validators stop over-limit requests, so a valid request gets the captured over-limit response.
        var from = new DateTime(2026, 9, 29);
        var to = new DateTime(2026, 9, 30);
        _server.GivenError($"{BasePath}/c/{from.ToIso()}/{to.ToIso()}", HttpStatusCode.BadRequest, "error-400-tables-date-range.txt");

        // Act
        var result = await CreateSut().GetBuySellAsync(from, to, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpBadRequestError>();
        error.Message.ShouldEndWith(": 400 BadRequest - Przekroczony limit 93 dni / Limit of 93 days has been exceeded");
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(400);
    }

    [Fact]
    public async Task GetAsync_SpecificDate_Returns404_ReturnsNotFoundError()
    {
        // Arrange
        // The API returns 404 for a day without a publication (here a Sunday).
        var date = new DateTime(2026, 9, 27);
        _server.GivenError($"{BasePath}/a/{date.ToIso()}", HttpStatusCode.NotFound, "error-404.txt");

        // Act
        var result = await CreateSut().GetAsync(TableType.A, date, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpNotFoundError>();
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(404);
    }

    [Fact]
    public async Task GetLatestAsync_Returns200WithEmptyArray_ReturnsNotFoundError()
    {
        // Arrange
        _server.GivenJson($"{BasePath}/a", "[]");

        // Act
        var result = await CreateSut().GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<NotFoundError>();
    }

    [Fact]
    public async Task GetBuySellLatestAsync_Returns200WithEmptyArray_ReturnsNotFoundError()
    {
        // Arrange
        _server.GivenJson($"{BasePath}/c", "[]");

        // Act
        var result = await CreateSut().GetBuySellLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<NotFoundError>();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetLatestAsync_Returns401Or403_ReturnsUnauthorizedError(HttpStatusCode statusCode)
    {
        // Arrange
        _server.GivenError($"{BasePath}/a", statusCode);

        // Act
        var result = await CreateSut().GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpUnauthorizedError>();
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe((int)statusCode);
    }

    [Fact]
    public async Task GetLatestAsync_Returns429WithRetryAfter_ReturnsRateLimitExceededErrorWithDelay()
    {
        // Arrange
        _server.GivenRetryAfter($"{BasePath}/a", "30");

        // Act
        var result = await CreateSut().GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpRateLimitExceededError>();
        error.RetryAfter.ShouldBe(TimeSpan.FromSeconds(30));
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(429);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task GetBuySellLatestAsync_Returns5xx_ReturnsServiceUnavailableError(HttpStatusCode statusCode)
    {
        // Arrange
        _server.GivenError($"{BasePath}/c", statusCode);

        // Act
        var result = await CreateSut().GetBuySellLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpServiceUnavailableError>();
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe((int)statusCode);
    }

    [Fact]
    public async Task GetLatestAsync_Timeout_ReturnsRequestTimeoutError()
    {
        // Arrange
        _server.GivenSlowResponse($"{BasePath}/a");
        var clock = new FakeTimeProvider(Now);
        var sut = CreateSut(timeout: TimeSpan.FromSeconds(0.1), clock);

        // Act: the deadline runs on the client's clock, the server's delay on the real one
        var started = TimeProvider.System.GetTimestamp();
        var call = sut.GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(0.1));
        var result = await call;
        var elapsed = TimeProvider.System.GetElapsedTime(started);

        // Assert
        elapsed.ShouldBeLessThan(NbpWireMockServerExtensions.GaveUpWithin);
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromSeconds(0.1));
    }

    [Fact]
    public async Task GetLatestAsync_CancelledBeforeTimeout_ThrowsOperationCanceledException()
    {
        // Arrange
        _server.GivenSlowResponse($"{BasePath}/a");
        // The real clock: the caller gives up before the server's real delay ends.
        using var cts = TimeProviderCancellation.CreateSource(TimeProvider.System, TimeSpan.FromMilliseconds(100));
        var sut = CreateSut();

        // Act
        // The real clock: the server answers on it.
        var started = TimeProvider.System.GetTimestamp();
        await Should.ThrowAsync<OperationCanceledException>(async () => await sut.GetLatestAsync(TableType.A, cts.Token));
        var elapsed = TimeProvider.System.GetElapsedTime(started);

        // Assert
        elapsed.ShouldBeLessThan(NbpWireMockServerExtensions.GaveUpWithin);
    }

    [Fact]
    public async Task GetLatestAsync_ConnectionFails_ReturnsConnectionFailedError()
    {
        // Arrange
        var sut = CreateSut();
        _server.Stop();

        // Act
        var result = await sut.GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>();
        error.Exception.ShouldBeOfType<HttpRequestException>();
    }

    [Fact]
    public async Task GetLatestAsync_Returns200WithMalformedJson_ReturnsSerializationError()
    {
        // Arrange
        _server.GivenJson($"{BasePath}/a", """[{"table":"A","no":"191/A/NBP/2026","effectiveDate":""");

        // Act
        var result = await CreateSut().GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
    }

    [Fact]
    public async Task GetLatestAsync_Returns200WithNullTable_ReturnsSerializationError()
    {
        // Arrange
        _server.GivenJson($"{BasePath}/a", "[null]");

        // Act
        var result = await CreateSut().GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
    }

    [Fact]
    public async Task GetBuySellLatestAsync_Returns200WithMidRates_ReturnsSerializationError()
    {
        // Arrange
        // A table A body where a table C body is expected: 'tradingDate', 'bid' and 'ask' are missing.
        _server.GivenFixture($"{BasePath}/c", "tables-a-latest.json");

        // Act
        var result = await CreateSut().GetBuySellLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
    }
}
