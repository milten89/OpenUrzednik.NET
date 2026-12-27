using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileBlockDamagedErrorTest
{
    [Fact]
    public void Ctor_Offset_KeepsItWithTheIntegrityCode()
    {
        // Act
        var error = new WhiteListFlatFileBlockDamagedError("Damaged block.", 8_192);

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Damaged block.");
        error.Offset.ShouldBe(8_192);
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }

    [Fact]
    public void Metadata_Always_HoldsTheOffset()
    {
        // Arrange
        var error = new WhiteListFlatFileBlockDamagedError("Damaged block.", 8_590_721_024);

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(1);
        metadata[WhiteListFlatFileBlockDamagedError.OffsetMetadataKey].ShouldBe(8_590_721_024L);
        WhiteListFlatFileBlockDamagedError.OffsetMetadataKey.ShouldBe("offset");
        error.ShouldFollowTheMetadataRule();
    }
}
