using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Exceptions;

public partial class IntegrityCheckFailedExceptionTest
{
    [Fact]
    public void Ctor_WithMessage_HasTheIntegrityCheckFailedCodeAndNoError()
    {
        // Act
        var exception = new IntegrityCheckFailedException("Checksum mismatch.");

        // Assert
        exception.Message.ShouldBe("Checksum mismatch.");
        exception.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        exception.InnerException.ShouldBeNull();
        exception.Error.ShouldBeNull();
    }

    [Fact]
    public void Ctor_WithInnerException_KeepsIt()
    {
        // Arrange
        var inner = new IOException("Read failed.");

        // Act
        var exception = new IntegrityCheckFailedException("Checksum mismatch.", inner);

        // Assert
        exception.Message.ShouldBe("Checksum mismatch.");
        exception.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        exception.InnerException.ShouldBeSameAs(inner);
    }
}
