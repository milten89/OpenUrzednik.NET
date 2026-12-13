using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileHeaderInvalidErrorTest
{
    [Fact]
    public void Ctor_Field_KeepsItWithTheIntegrityCode()
    {
        // Act
        var error = new WhiteListFlatFileHeaderInvalidError("Bad header.", "magic");

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Bad header.");
        error.Field.ShouldBe("magic");
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }

    [Fact]
    public void Ctor_NullField_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileHeaderInvalidError("Bad header.", null!)).ParamName.ShouldBe("field");
    }

    [Fact]
    public void Metadata_Always_HoldsTheField()
    {
        // Arrange
        var error = new WhiteListFlatFileHeaderInvalidError("Bad header.", "activeIndex");

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(1);
        metadata[WhiteListFlatFileHeaderInvalidError.FieldMetadataKey].ShouldBe("activeIndex");
        WhiteListFlatFileHeaderInvalidError.FieldMetadataKey.ShouldBe("field");
        error.ShouldFollowTheMetadataRule();
    }
}
