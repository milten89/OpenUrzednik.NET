using OpenUrzednik.Core.Errors;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Errors;

// The codes and metadata keys are part of the error contract (ADR-0031): changing one is a breaking change.
public class ErrorContractTest
{
    [Theory]
    [InlineData(BadRequestError.ErrorCode, "badRequest")]
    [InlineData(ConnectionFailedError.ErrorCode, "connectionFailed")]
    [InlineData(IntegrityCheckFailedError.ErrorCode, "integrityCheckFailed")]
    [InlineData(NotFoundError.ErrorCode, "notFound")]
    [InlineData(RateLimitExceededError.ErrorCode, "rateLimitExceeded")]
    [InlineData(RequestTimeoutError.ErrorCode, "requestTimeout")]
    [InlineData(SerializationError.ErrorCode, "serialization")]
    [InlineData(ServiceUnavailableError.ErrorCode, "serviceUnavailable")]
    [InlineData(UnauthorizedError.ErrorCode, "unauthorized")]
    [InlineData(UnknownError.ErrorCode, "unknown")]
    [InlineData(ValidationError.ErrorCode, "validation")]
    public void ErrorCode_Always_IsTheDocumentedValue(string actual, string expected)
    {
        // Act & Assert
        actual.ShouldBe(expected);
    }

    [Fact]
    public void RateLimitExceededError_WithRetryAfter_StoresOnlyTheIsoDurationUnderRetryAfterDurationMetadataKey()
    {
        // Act
        var error = new RateLimitExceededError("message", TimeSpan.FromSeconds(30));

        // Assert: 2.0 removed the 1.0 retryAfter key and its TimeSpan (ADR-0031)
        RateLimitExceededError.RetryAfterDurationMetadataKey.ShouldBe("retryAfterDuration");
        error.Metadata.Keys.ShouldBe([RateLimitExceededError.RetryAfterDurationMetadataKey]);
        error.Metadata[RateLimitExceededError.RetryAfterDurationMetadataKey].ShouldBe("PT30S");
    }

    [Fact]
    public void ChecksumMismatchError_Always_KeepsTheIntegrityCodeAndStoresTheChecksumsUnderTheirMetadataKeys()
    {
        // Act
        var error = new ChecksumMismatchError("message", "SHA-512", "ab12", "cd34");

        // Assert
        error.Code.ShouldBe("integrityCheckFailed");
        ChecksumMismatchError.AlgorithmMetadataKey.ShouldBe("algorithm");
        ChecksumMismatchError.ExpectedMetadataKey.ShouldBe("expected");
        ChecksumMismatchError.ActualMetadataKey.ShouldBe("actual");
        error.Metadata[ChecksumMismatchError.AlgorithmMetadataKey].ShouldBe("SHA-512");
        error.Metadata[ChecksumMismatchError.ExpectedMetadataKey].ShouldBe("ab12");
        error.Metadata[ChecksumMismatchError.ActualMetadataKey].ShouldBe("cd34");
    }

    [Fact]
    public void ValidationError_WithNameAndValue_StoresThemUnderTheirMetadataKeys()
    {
        // Act
        var error = new ValidationError("message", "range", "topCount", 300);

        // Assert
        ValidationError.RuleNameMetadataKey.ShouldBe("ruleName");
        ValidationError.NameMetadataKey.ShouldBe("name");
        ValidationError.ValueMetadataKey.ShouldBe("value");
        error.Metadata[ValidationError.RuleNameMetadataKey].ShouldBe("range");
        error.Metadata[ValidationError.NameMetadataKey].ShouldBe("topCount");
        error.Metadata[ValidationError.ValueMetadataKey].ShouldBe(300);
    }
}
