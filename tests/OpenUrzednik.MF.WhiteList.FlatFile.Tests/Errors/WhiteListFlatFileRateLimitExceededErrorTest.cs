using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileRateLimitExceededErrorTest
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ctor_Always_KeepsTheDelayAndWhetherItIsEstimated(bool estimated)
    {
        // Act
        var error = new WhiteListFlatFileRateLimitExceededError("Limited.", TimeSpan.FromHours(3), HttpStatusCode.TooManyRequests, estimated);

        // Assert
        error.ShouldBeAssignableTo<HttpRateLimitExceededError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(RateLimitExceededError.ErrorCode);
        error.Message.ShouldBe("Limited.");
        error.RetryAfter.ShouldBe(TimeSpan.FromHours(3));
        error.RetryAfterEstimated.ShouldBe(estimated);
        error.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        error.ToException().ShouldBeOfType<RateLimitExceededException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Metadata_Always_HoldsWhetherTheDelayIsEstimated(bool estimated)
    {
        // Arrange
        var error = new WhiteListFlatFileRateLimitExceededError("Limited.", TimeSpan.FromSeconds(30), HttpStatusCode.TooManyRequests, estimated);

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata[WhiteListFlatFileRateLimitExceededError.RetryAfterEstimatedMetadataKey].ShouldBe(estimated);
        metadata[RateLimitExceededError.RetryAfterDurationMetadataKey].ShouldBe("PT30S");
        metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(429);
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        WhiteListFlatFileRateLimitExceededError.RetryAfterEstimatedMetadataKey.ShouldBe("retryAfterEstimated");
    }
}
