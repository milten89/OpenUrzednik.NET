using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileChecksumMismatchErrorTest
{
    [Fact]
    public void Ctor_WithAllValues_IsASealedChecksumMismatchWithTheIntegrityCode()
    {
        // Act
        var error = new WhiteListFlatFileChecksumMismatchError("Checksum mismatch.", "SHA-256", "ab12", "cd34");

        // Assert
        error.ShouldBeAssignableTo<ChecksumMismatchError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Checksum mismatch.");
        error.Algorithm.ShouldBe("SHA-256");
        error.Expected.ShouldBe("ab12");
        error.Actual.ShouldBe("cd34");
    }

    [Fact]
    public void Metadata_Always_HasTheChecksumsAndFollowsTheMetadataRule()
    {
        // Act
        var error = new WhiteListFlatFileChecksumMismatchError("Checksum mismatch.", "SHA-512", "ab12", "cd34");

        // Assert
        error.Metadata.Count.ShouldBe(3);
        error.Metadata[ChecksumMismatchError.AlgorithmMetadataKey].ShouldBe("SHA-512");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void ToException_Always_ReturnsIntegrityCheckFailedException()
    {
        // Act
        var exception = new WhiteListFlatFileChecksumMismatchError("Checksum mismatch.", "SHA-512", "ab12", "cd34").ToException();

        // Assert
        exception.ShouldBeOfType<IntegrityCheckFailedException>().Message.ShouldBe("Checksum mismatch.");
    }
}
