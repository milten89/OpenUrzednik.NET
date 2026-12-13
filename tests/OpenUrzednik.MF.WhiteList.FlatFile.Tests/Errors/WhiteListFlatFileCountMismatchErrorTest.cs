using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileCountMismatchErrorTest
{
    [Fact]
    public void Ctor_Counts_KeepsThemWithTheIntegrityCode()
    {
        // Act
        var error = new WhiteListFlatFileCountMismatchError("Bad length.", 3_341_992, 348_169, 1_508, 236_000_000, 235_999_936);

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Bad length.");
        error.ActiveCount.ShouldBe(3_341_992);
        error.ExemptCount.ShouldBe(348_169);
        error.MaskCount.ShouldBe(1_508);
        error.ExpectedLength.ShouldBe(236_000_000);
        error.ActualLength.ShouldBe(235_999_936);
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }

    [Fact]
    public void Metadata_Always_HoldsTheCountsAsNumbers()
    {
        // Arrange
        var error = new WhiteListFlatFileCountMismatchError("Bad length.", 1, 2, 3, 4, 5);

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(5);
        metadata[WhiteListFlatFileCountMismatchError.ActiveCountMetadataKey].ShouldBe(1L);
        metadata[WhiteListFlatFileCountMismatchError.ExemptCountMetadataKey].ShouldBe(2L);
        metadata[WhiteListFlatFileCountMismatchError.MaskCountMetadataKey].ShouldBe(3);
        metadata[WhiteListFlatFileCountMismatchError.ExpectedLengthMetadataKey].ShouldBe(4L);
        metadata[WhiteListFlatFileCountMismatchError.ActualLengthMetadataKey].ShouldBe(5L);
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        WhiteListFlatFileCountMismatchError.ActiveCountMetadataKey.ShouldBe("activeCount");
        WhiteListFlatFileCountMismatchError.ExemptCountMetadataKey.ShouldBe("exemptCount");
        WhiteListFlatFileCountMismatchError.MaskCountMetadataKey.ShouldBe("maskCount");
        WhiteListFlatFileCountMismatchError.ExpectedLengthMetadataKey.ShouldBe("expectedLength");
        WhiteListFlatFileCountMismatchError.ActualLengthMetadataKey.ShouldBe("actualLength");
    }
}
