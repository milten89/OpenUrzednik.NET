using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Errors;

public class IntegrityCheckFailedErrorTest
{
    [Fact]
    public void Ctor_WithMessage_HasTheIntegrityCheckFailedCodeAndNoMetadata()
    {
        // Act
        var error = new IntegrityCheckFailedError("The list isn't sorted.");

        // Assert
        error.Code.ShouldBe("integrityCheckFailed");
        error.Message.ShouldBe("The list isn't sorted.");
        error.Metadata.ShouldBeEmpty();
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void ToException_Always_ReturnsIntegrityCheckFailedExceptionWithTheError()
    {
        // Arrange
        var error = new IntegrityCheckFailedError("The list isn't sorted.");

        // Act
        var exception = error.ToException();

        // Assert
        var integrityException = exception.ShouldBeOfType<IntegrityCheckFailedException>();
        integrityException.Message.ShouldBe("The list isn't sorted.");
        integrityException.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        integrityException.InnerException.ShouldBeNull();
        integrityException.Error.ShouldBeSameAs(error);
    }

    [Fact]
    public void ToException_OfAProviderSubclass_KeepsTheCodeAndTheSubclassAsError()
    {
        // Arrange
        var error = new ProviderIntegrityError("Count mismatch.");

        // Act
        var exception = error.ToException();

        // Assert
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        exception.ShouldBeOfType<IntegrityCheckFailedException>().Error.ShouldBeSameAs(error);
    }

    // A provider's subclass with its own details (ADR-0027: not sealed, so providers can add them).
    private sealed class ProviderIntegrityError(string message) : IntegrityCheckFailedError(message);
}
