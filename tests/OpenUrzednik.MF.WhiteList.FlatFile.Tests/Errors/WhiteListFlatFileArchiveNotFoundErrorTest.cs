using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileArchiveNotFoundErrorTest
{
    [Fact]
    public void Ctor_Date_KeepsItAsANotFoundError()
    {
        // Act
        var error = new WhiteListFlatFileArchiveNotFoundError("Not in the archive store.", new DateTime(2026, 12, 12, 13, 45, 0, DateTimeKind.Utc));

        // Assert
        error.ShouldBeAssignableTo<NotFoundError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(NotFoundError.ErrorCode);
        error.Message.ShouldBe("Not in the archive store.");
        error.Date.ShouldBe(new DateTime(2026, 12, 12));
        error.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        error.ToException().ShouldBeOfType<NotFoundException>();
    }

    [Fact]
    public void Metadata_Always_HoldsTheDateAsAnIsoString()
    {
        // Arrange
        var error = new WhiteListFlatFileArchiveNotFoundError("Not in the archive store.", new DateTime(2026, 1, 5));

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(1);
        metadata[WhiteListFlatFileArchiveNotFoundError.DateMetadataKey].ShouldBe("2026-01-05");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        WhiteListFlatFileArchiveNotFoundError.DateMetadataKey.ShouldBe("date");
    }
}
