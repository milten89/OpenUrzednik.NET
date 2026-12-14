using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileNotPublishedErrorTest
{
    [Fact]
    public void Ctor_DateWithTime_KeepsTheDateAtMidnightUnspecified()
    {
        // Act
        var error = new WhiteListFlatFileNotPublishedError("No file.", HttpStatusCode.NotFound, new DateTime(2026, 12, 13, 23, 59, 0, DateTimeKind.Utc));

        // Assert
        error.ShouldBeAssignableTo<HttpNotFoundError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(NotFoundError.ErrorCode);
        error.Message.ShouldBe("No file.");
        error.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        error.Date.ShouldBe(new DateTime(2026, 12, 13));
        error.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        error.ToException().ShouldBeOfType<NotFoundException>();
    }

    [Fact]
    public void Metadata_Always_HoldsTheDateAsAnIsoStringAndTheStatus()
    {
        // Arrange
        var error = new WhiteListFlatFileNotPublishedError("No file.", HttpStatusCode.NotFound, new DateTime(2026, 1, 5));

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(2);
        metadata[WhiteListFlatFileNotPublishedError.DateMetadataKey].ShouldBe("2026-01-05");
        metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(404);
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void MetadataKeys_Always_HaveTheDocumentedValues()
    {
        // Act & Assert
        WhiteListFlatFileNotPublishedError.DateMetadataKey.ShouldBe("date");
    }
}
