using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

// The mapping on its own, with the request paths a client can't produce too; the client's tests run it inside the executor.
public sealed class WhiteListFlatFileErrorMappingTest
{
    private const string Folder = "https://wykazpodatnikowvat.mf.gov.pl/plikplaski/";

    // 23:00 on 2026-12-13 in Warsaw (CET): one hour before midnight.
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 22, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task MapAsync_NotFoundOfToday_ReturnsNotPublishedWithTheDayAndThePath()
    {
        // Act
        var error = await MapAsync(HttpStatusCode.NotFound, Folder + "20261213.7z");

        // Assert
        var notPublished = error.ShouldBeOfType<WhiteListFlatFileNotPublishedError>();
        notPublished.Date.ShouldBe(new DateTime(2026, 12, 13));
        notPublished.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        notPublished.Message.ShouldBe("The MF White List flat file of 2026-12-13 isn't published yet: " + Folder + "20261213.7z was not found.");
    }

    [Fact]
    public async Task MapAsync_NotFoundOfAnExpiredDay_ReturnsExpiredWithTheDayAndThePath()
    {
        // Act
        var error = await MapAsync(HttpStatusCode.NotFound, Folder + "20261112.7z");

        // Assert
        var expired = error.ShouldBeOfType<WhiteListFlatFileExpiredError>();
        expired.Date.ShouldBe(new DateTime(2026, 11, 12));
        expired.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        expired.Message.ShouldBe("The MF White List flat file of 2026-11-12 is older than the 30 days the ministry keeps: " + Folder + "20261112.7z was not found.");
    }

    [Theory]
    [InlineData("20261212.7z")]
    [InlineData("20261113.7z")]
    public async Task MapAsync_NotFoundOfAKeptDay_ReturnsNull(string name)
    {
        // Act
        var error = await MapAsync(HttpStatusCode.NotFound, Folder + name);

        // Assert
        error.ShouldBeNull();
    }

    [Fact]
    public async Task MapAsync_NotFoundOfJustTheName_ReadsTheDay()
    {
        // Act
        var error = await MapAsync(HttpStatusCode.NotFound, "20261214.7z");

        // Assert
        error.ShouldBeOfType<WhiteListFlatFileNotPublishedError>().Date.ShouldBe(new DateTime(2026, 12, 14));
    }

    [Theory]
    [InlineData("1213.7z")]
    [InlineData(Folder + "20261213.zip")]
    [InlineData(Folder + "2026121x.7z")]
    [InlineData(Folder + "+0261213.7z")]
    [InlineData(Folder + "20261313.7z")]
    [InlineData(Folder)]
    public async Task MapAsync_NotFoundWithoutADayInThePath_ReturnsNull(string path)
    {
        // Act
        var error = await MapAsync(HttpStatusCode.NotFound, path);

        // Assert
        error.ShouldBeNull();
    }

    [Fact]
    public async Task MapAsync_TooManyRequestsWithoutRetryAfter_EstimatesUntilMidnight()
    {
        // Act
        var error = await MapAsync(HttpStatusCode.TooManyRequests, Folder + "20261213.7z");

        // Assert
        var rateLimit = error.ShouldBeOfType<WhiteListFlatFileRateLimitExceededError>();
        rateLimit.RetryAfter.ShouldBe(TimeSpan.FromHours(1));
        rateLimit.RetryAfterEstimated.ShouldBeTrue();
        rateLimit.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rateLimit.Message.ShouldBe("MF White List flat file download limit hit on " + Folder + "20261213.7z.");
    }

    [Fact]
    public async Task MapAsync_TooManyRequestsWithRetryAfter_KeepsTheServersDelay()
    {
        // Act
        var error = await MapAsync(HttpStatusCode.TooManyRequests, Folder + "20261213.7z", TimeSpan.FromMinutes(5));

        // Assert
        var rateLimit = error.ShouldBeOfType<WhiteListFlatFileRateLimitExceededError>();
        rateLimit.RetryAfter.ShouldBe(TimeSpan.FromMinutes(5));
        rateLimit.RetryAfterEstimated.ShouldBeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task MapAsync_OtherStatus_ReturnsNull(HttpStatusCode statusCode)
    {
        // Act
        var error = await MapAsync(statusCode, Folder + "20261213.7z");

        // Assert
        error.ShouldBeNull();
    }

    private static async Task<OpenUrzednikError?> MapAsync(HttpStatusCode statusCode, string requestPath, TimeSpan? retryAfter = null)
    {
        using var response = new HttpResponseMessage(statusCode);
        var context = new ErrorResponseContext(response, requestPath, retryAfter, static () => Task.FromResult<string?>(null), TestContext.Current.CancellationToken);
        return await WhiteListFlatFileErrorMapping.MapAsync(context, new FakeTimeProvider(Now));
    }
}
