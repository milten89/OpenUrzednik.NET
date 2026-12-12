using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Errors;

public class IntegrityCheckFailedErrorTest
{
    [Fact]
    public void Ctor_WithAllValues_KeepsThemWithTheIntegrityCheckFailedCode()
    {
        // Act
        var error = new IntegrityCheckFailedError("Checksum mismatch.", "SHA-512", "ab12", "cd34");

        // Assert
        error.Code.ShouldBe("integrityCheckFailed");
        error.Message.ShouldBe("Checksum mismatch.");
        error.Algorithm.ShouldBe("SHA-512");
        error.Expected.ShouldBe("ab12");
        error.Actual.ShouldBe("cd34");
    }

    [Fact]
    public void Ctor_WithoutExpectedAndActual_LeavesThemNull()
    {
        // Act
        var error = new IntegrityCheckFailedError("Checksum missing.", "SHA-512");

        // Assert
        error.Algorithm.ShouldBe("SHA-512");
        error.Expected.ShouldBeNull();
        error.Actual.ShouldBeNull();
    }

    [Fact]
    public void Metadata_WithAllValues_HasTheAlgorithmAndBothValues()
    {
        // Act
        var error = new IntegrityCheckFailedError("Checksum mismatch.", "SHA-256", "ab12", "cd34");

        // Assert
        error.Metadata.Count.ShouldBe(3);
        error.Metadata[IntegrityCheckFailedError.AlgorithmMetadataKey].ShouldBe("SHA-256");
        error.Metadata[IntegrityCheckFailedError.ExpectedMetadataKey].ShouldBe("ab12");
        error.Metadata[IntegrityCheckFailedError.ActualMetadataKey].ShouldBe("cd34");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void Metadata_WithoutAlgorithmAndValues_HasOnlyTheAlgorithmKeyWithNull()
    {
        // Act
        var error = new IntegrityCheckFailedError("The list isn't sorted.", null);

        // Assert
        error.Metadata.Count.ShouldBe(1);
        error.Metadata.TryGetValue(IntegrityCheckFailedError.AlgorithmMetadataKey, out var algorithm).ShouldBeTrue();
        algorithm.ShouldBeNull();
        error.ShouldFollowTheMetadataRule();
    }

    [Theory]
    [InlineData("20261120", null, IntegrityCheckFailedError.ExpectedMetadataKey)]
    [InlineData(null, "20261119", IntegrityCheckFailedError.ActualMetadataKey)]
    public void Metadata_WithOneValue_HasOnlyThatValueBesidesTheAlgorithm(string? expected, string? actual, string presentKey)
    {
        // Act
        var error = new IntegrityCheckFailedError("Date mismatch.", null, expected, actual);

        // Assert
        error.Metadata.Keys.ShouldBe([IntegrityCheckFailedError.AlgorithmMetadataKey, presentKey], ignoreOrder: true);
        error.Metadata[presentKey].ShouldBe(expected ?? actual);
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        IntegrityCheckFailedError.AlgorithmMetadataKey.ShouldBe("algorithm");
        IntegrityCheckFailedError.ExpectedMetadataKey.ShouldBe("expected");
        IntegrityCheckFailedError.ActualMetadataKey.ShouldBe("actual");
    }

    [Fact]
    public void ToException_Always_ReturnsIntegrityCheckFailedExceptionWithTheError()
    {
        // Arrange
        var error = new IntegrityCheckFailedError("Checksum mismatch.", "SHA-512", "ab12", "cd34");

        // Act
        var exception = error.ToException();

        // Assert
        var integrityException = exception.ShouldBeOfType<IntegrityCheckFailedException>();
        integrityException.Message.ShouldBe("Checksum mismatch.");
        integrityException.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        integrityException.InnerException.ShouldBeNull();
        integrityException.Error.ShouldBeSameAs(error);
    }

    [Fact]
    public void ToException_OfASubclass_KeepsTheCodeAndTheSubclassAsError()
    {
        // Arrange
        var error = new ProviderIntegrityError("Checksum mismatch.");

        // Act
        var exception = error.ToException();

        // Assert
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        exception.ShouldBeOfType<IntegrityCheckFailedException>().Error.ShouldBeSameAs(error);
    }

    // A provider's subclass with its own details (ADR-0027: not sealed, so providers can add them).
    private sealed class ProviderIntegrityError(string message) : IntegrityCheckFailedError(message, "SHA-512", "ab12", "cd34");
}
