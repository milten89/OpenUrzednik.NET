using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Errors;

public class WhiteListFlatFileNotSortedErrorTest
{
    [Theory]
    [InlineData(WhiteListFlatFileList.Active)]
    [InlineData(WhiteListFlatFileList.Exempt)]
    public void Ctor_ListAndIndex_KeepsThemWithTheIntegrityCode(WhiteListFlatFileList list)
    {
        // Act
        var error = new WhiteListFlatFileNotSortedError("Unsorted.", list, 42);

        // Assert
        error.ShouldBeAssignableTo<IntegrityCheckFailedError>();
        error.GetType().IsSealed.ShouldBeTrue();
        error.Code.ShouldBe(IntegrityCheckFailedError.ErrorCode);
        error.Message.ShouldBe("Unsorted.");
        error.List.ShouldBe(list);
        error.Index.ShouldBe(42);
        error.ToException().ShouldBeOfType<IntegrityCheckFailedException>();
    }

    [Theory]
    [InlineData(WhiteListFlatFileList.None)]
    [InlineData((WhiteListFlatFileList)3)]
    [InlineData((WhiteListFlatFileList)(-1))]
    public void Ctor_NotAList_ThrowsArgumentOutOfRangeException(WhiteListFlatFileList list)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => new WhiteListFlatFileNotSortedError("Unsorted.", list, 1)).ParamName.ShouldBe("list");
    }

    [Theory]
    [InlineData(WhiteListFlatFileList.Active, "Active")]
    [InlineData(WhiteListFlatFileList.Exempt, "Exempt")]
    public void Metadata_Always_HoldsTheListByNameAndTheIndex(WhiteListFlatFileList list, string name)
    {
        // Arrange
        var error = new WhiteListFlatFileNotSortedError("Unsorted.", list, 7);

        // Act
        var metadata = error.Metadata;

        // Assert
        metadata.Count.ShouldBe(2);
        metadata[WhiteListFlatFileNotSortedError.ListMetadataKey].ShouldBe(name);
        metadata[WhiteListFlatFileNotSortedError.IndexMetadataKey].ShouldBe(7L);
        WhiteListFlatFileNotSortedError.ListMetadataKey.ShouldBe("list");
        WhiteListFlatFileNotSortedError.IndexMetadataKey.ShouldBe("index");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void List_Values_AreTheDocumentedOnes()
    {
        // Act & Assert
        ((int)WhiteListFlatFileList.None).ShouldBe(0);
        ((int)WhiteListFlatFileList.Active).ShouldBe(1);
        ((int)WhiteListFlatFileList.Exempt).ShouldBe(2);
    }
}
