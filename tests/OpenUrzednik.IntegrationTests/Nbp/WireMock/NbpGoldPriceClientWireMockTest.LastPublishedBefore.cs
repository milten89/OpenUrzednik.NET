using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Nbp;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.IntegrationTests.Nbp.WireMock;

// GetLastPublishedBeforeAsync: the success path and the ADR-0031 error paths. The request is the 14 days before the date.
public sealed partial class NbpGoldPriceClientWireMockTest
{
    private static readonly DateTime LastBeforeDate = new(2026, 10, 1);
    private const string LastBeforePath = $"{BasePath}/2026-09-17/2026-09-30";

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns200WithData_MapsToLatestGoldPrice()
    {
        // Arrange
        _server.GivenFixture(LastBeforePath, "gold-range.json");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(new GoldPrice(new DateTime(2026, 9, 30), 512.85m));
        _server.ShouldHaveReceivedGet(LastBeforePath);
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns400_ReturnsBadRequestErrorWithServerMessage()
    {
        // Arrange
        // The window is always within the API's limits, so a valid request gets the captured over-limit response.
        _server.GivenError(LastBeforePath, HttpStatusCode.BadRequest, "error-400-date-range.txt");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpBadRequestError>();
        error.Message.ShouldEndWith(": 400 BadRequest - Przekroczony limit 367 dni / Limit of 367 days has been exceeded");
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(400);
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns404_ReturnsNotFoundError()
    {
        // Arrange
        // The API returns 404 for a range without a publication.
        _server.GivenError(LastBeforePath, HttpStatusCode.NotFound, "error-404.txt");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpNotFoundError>().Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(404);
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns200WithEmptyArray_ReturnsNotFoundError()
    {
        // Arrange
        _server.GivenJson(LastBeforePath, "[]");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<NotFoundError>().Metadata.ContainsKey(HttpStatusExtensions.StatusCodeMetadataKey).ShouldBeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetLastPublishedBeforeAsync_Returns401Or403_ReturnsUnauthorizedError(HttpStatusCode statusCode)
    {
        // Arrange
        _server.GivenError(LastBeforePath, statusCode);

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpUnauthorizedError>().Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe((int)statusCode);
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns429WithRetryAfter_ReturnsRateLimitExceededErrorWithDelay()
    {
        // Arrange
        _server.GivenRetryAfter(LastBeforePath, "30");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpRateLimitExceededError>();
        error.RetryAfter.ShouldBe(TimeSpan.FromSeconds(30));
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(429);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetLastPublishedBeforeAsync_Returns5xx_ReturnsServiceUnavailableError(HttpStatusCode statusCode)
    {
        // Arrange
        _server.GivenError(LastBeforePath, statusCode);

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpServiceUnavailableError>().Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe((int)statusCode);
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns200WithMalformedJson_ReturnsSerializationError()
    {
        // Arrange
        _server.GivenJson(LastBeforePath, "[{\"data\":\"2026-09-30\",\"cena\":");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Returns200WithNullItem_ReturnsSerializationError()
    {
        // Arrange
        _server.GivenJson(LastBeforePath, "[{\"data\":\"2026-09-30\",\"cena\":512.85},null]");

        // Act
        var result = await CreateSut().GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_Timeout_ReturnsRequestTimeoutError()
    {
        // Arrange
        _server.GivenSlowResponse(LastBeforePath);
        var clock = new FakeTimeProvider(Now);
        var sut = CreateSut(timeout: TimeSpan.FromSeconds(0.1), clock);

        // Act: the deadline runs on the client's clock, the server's delay on the real one
        var started = TimeProvider.System.GetTimestamp();
        var call = sut.GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(0.1));
        var result = await call;
        var elapsed = TimeProvider.System.GetElapsedTime(started);

        // Assert
        elapsed.ShouldBeLessThan(NbpWireMockServerExtensions.GaveUpWithin);
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromSeconds(0.1));
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_CancelledBeforeTimeout_ThrowsOperationCanceledException()
    {
        // Arrange
        _server.GivenSlowResponse(LastBeforePath);
        // The real clock: the caller gives up before the server's real delay ends.
        using var cts = TimeProviderCancellation.CreateSource(TimeProvider.System, TimeSpan.FromMilliseconds(100));
        var sut = CreateSut();

        // Act
        // The real clock: the server answers on it.
        var started = TimeProvider.System.GetTimestamp();
        await Should.ThrowAsync<OperationCanceledException>(async () => await sut.GetLastPublishedBeforeAsync(LastBeforeDate, cts.Token));
        var elapsed = TimeProvider.System.GetElapsedTime(started);

        // Assert
        elapsed.ShouldBeLessThan(NbpWireMockServerExtensions.GaveUpWithin);
    }

    [Fact]
    public async Task GetLastPublishedBeforeAsync_ConnectionFails_ReturnsConnectionFailedError()
    {
        // Arrange
        var sut = CreateSut();
        _server.Stop();

        // Act
        var result = await sut.GetLastPublishedBeforeAsync(LastBeforeDate, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeOfType<HttpRequestException>();
    }
}
