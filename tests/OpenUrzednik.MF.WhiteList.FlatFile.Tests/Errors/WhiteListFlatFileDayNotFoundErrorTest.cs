using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileDayNotFoundErrorTest
{
    [Fact]
    public void Ctor_Date_KeepsItAsANotFoundError()
    {
        // Act
        var error = new WhiteListFlatFileDayNotFoundError("Not in the store.", new DateTime(2026, 12, 12));

        // Assert
        error.ShouldBeAssignableTo<NotFoundError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(NotFoundError.ErrorCode);
        error.Message.ShouldBe("Not in the store.");
        error.Date.ShouldBe(new DateTime(2026, 12, 12));
        error.ToException().ShouldBeOfType<NotFoundException>();
    }

    [Fact]
    public void Metadata_Always_HoldsTheDateAsAnIsoString()
    {
        // Arrange
        var error = new WhiteListFlatFileDayNotFoundError("Not in the store.", new DateTime(2026, 1, 5));

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(1);
        metadata[WhiteListFlatFileDayNotFoundError.DateMetadataKey].ShouldBe("2026-01-05");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        WhiteListFlatFileDayNotFoundError.DateMetadataKey.ShouldBe("date");
    }
}
