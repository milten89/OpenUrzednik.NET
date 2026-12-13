using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileChecksumMissingErrorTest
{
    [Fact]
    public void Ctor_Message_IsASealedIntegrityCheckFailedErrorWithoutDetails()
    {
        // Act
        var error = new WhiteListFlatFileChecksumMissingError("No checksum.");

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.ShouldNotBeAssignableTo<ChecksumMismatchError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("No checksum.");
        error.Metadata.ShouldBeEmpty();
        error.ShouldFollowTheMetadataRule();
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }
}
