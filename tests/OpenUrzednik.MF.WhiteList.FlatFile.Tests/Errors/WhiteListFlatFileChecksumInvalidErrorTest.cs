using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileChecksumInvalidErrorTest
{
    [Fact]
    public void Ctor_Message_IsASealedIntegrityCheckFailedErrorWithoutDetails()
    {
        // Act
        var error = new WhiteListFlatFileChecksumInvalidError("No valid checksum.");

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.ShouldNotBeAssignableTo<ChecksumMismatchError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("No valid checksum.");
        error.Metadata.ShouldBeEmpty();
        error.ShouldFollowTheMetadataRule();
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }
}
