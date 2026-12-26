using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Errors;

public class RateLimitExceededErrorTest
{
    [Fact]
    public void Metadata_WithRetryAfter_HasOnlyTheIsoDuration()
    {
        // Act
        var error = new RateLimitExceededError("message", TimeSpan.FromSeconds(90));

        // Assert
        error.Metadata.Keys.ShouldBe([RateLimitExceededError.RetryAfterDurationMetadataKey]);
        error.Metadata[RateLimitExceededError.RetryAfterDurationMetadataKey].ShouldBe("PT1M30S");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void Metadata_WithoutRetryAfter_HasTheDurationKeyWithNull()
    {
        // Act
        var error = new RateLimitExceededError("message", null);

        // Assert
        error.Metadata.Keys.ShouldBe([RateLimitExceededError.RetryAfterDurationMetadataKey]);
        error.Metadata.TryGetValue(RateLimitExceededError.RetryAfterDurationMetadataKey, out var retryAfterDuration).ShouldBeTrue();
        retryAfterDuration.ShouldBeNull();
    }

    [Fact]
    public void RetryAfterDurationMetadataKey_Always_HasTheDocumentedValue()
    {
        // Act & Assert
        RateLimitExceededError.RetryAfterDurationMetadataKey.ShouldBe("retryAfterDuration");
    }
}
