using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileDateMismatchErrorTest
{
    [Fact]
    public void Ctor_DatesWithTime_KeepsTheDatesAtMidnightUnspecified()
    {
        // Act
        var error = new WhiteListFlatFileDateMismatchError("Other day.", new DateTime(2026, 12, 12, 23, 59, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 11, 7, 30, 0, DateTimeKind.Local));

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Other day.");
        error.ExpectedDate.ShouldBe(new DateTime(2026, 12, 12));
        error.ExpectedDate.Kind.ShouldBe(DateTimeKind.Unspecified);
        error.ActualDate.ShouldBe(new DateTime(2026, 12, 11));
        error.ActualDate.Kind.ShouldBe(DateTimeKind.Unspecified);
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }

    [Fact]
    public void Metadata_Always_HoldsBothDatesAsIsoStrings()
    {
        // Arrange
        var error = new WhiteListFlatFileDateMismatchError("Other day.", new DateTime(2026, 12, 12), new DateTime(2026, 1, 5));

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(2);
        metadata[WhiteListFlatFileDateMismatchError.ExpectedDateMetadataKey].ShouldBe("2026-12-12");
        metadata[WhiteListFlatFileDateMismatchError.ActualDateMetadataKey].ShouldBe("2026-01-05");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        WhiteListFlatFileDateMismatchError.ExpectedDateMetadataKey.ShouldBe("expectedDate");
        WhiteListFlatFileDateMismatchError.ActualDateMetadataKey.ShouldBe("actualDate");
    }
}
