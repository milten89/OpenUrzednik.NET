using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Errors;

public class ChecksumMismatchErrorTest
{
    [Fact]
    public void Ctor_WithAllValues_KeepsThemWithTheIntegrityCheckFailedCode()
    {
        // Act
        var error = new ChecksumMismatchError("Checksum mismatch.", "SHA-512", "ab12", "cd34");

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Checksum mismatch.");
        error.Algorithm.ShouldBe("SHA-512");
        error.Expected.ShouldBe("ab12");
        error.Actual.ShouldBe("cd34");
    }

    [Theory]
    [InlineData(null, "ab12", "cd34", "algorithm")]
    [InlineData("SHA-512", null, "cd34", "expected")]
    [InlineData("SHA-512", "ab12", null, "actual")]
    public void Ctor_NullValue_ThrowsArgumentNullException(string? algorithm, string? expected, string? actual, string paramName)
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new ChecksumMismatchError("Checksum mismatch.", algorithm!, expected!, actual!))
            .ParamName.ShouldBe(paramName);
    }

    [Fact]
    public void Metadata_Always_HasTheAlgorithmAndBothChecksums()
    {
        // Act
        var error = new ChecksumMismatchError("Checksum mismatch.", "SHA-256", "ab12", "cd34");

        // Assert
        error.Metadata.Count.ShouldBe(3);
        error.Metadata[ChecksumMismatchError.AlgorithmMetadataKey].ShouldBe("SHA-256");
        error.Metadata[ChecksumMismatchError.ExpectedMetadataKey].ShouldBe("ab12");
        error.Metadata[ChecksumMismatchError.ActualMetadataKey].ShouldBe("cd34");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        ChecksumMismatchError.AlgorithmMetadataKey.ShouldBe("algorithm");
        ChecksumMismatchError.ExpectedMetadataKey.ShouldBe("expected");
        ChecksumMismatchError.ActualMetadataKey.ShouldBe("actual");
    }

    [Fact]
    public void ToException_Always_ReturnsIntegrityCheckFailedExceptionWithTheError()
    {
        // Arrange
        var error = new ChecksumMismatchError("Checksum mismatch.", "SHA-512", "ab12", "cd34");

        // Act
        var exception = error.ToException();

        // Assert
        var integrityException = exception.ShouldBeOfType<IntegrityCheckFailedException>();
        integrityException.Message.ShouldBe("Checksum mismatch.");
        integrityException.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        integrityException.Error.ShouldBeSameAs(error);
    }
}
