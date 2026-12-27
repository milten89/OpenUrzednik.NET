using OpenUrzednik.MF.WhiteList.FlatFile.Formats;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

public sealed class StoredArchiveTest
{
    [Theory]
    [InlineData(new byte[] { 0x89, 0x4F, 0x55, 0x57, 0x4C, 0x46, 0x0D, 0x0A }, WhiteListFlatFileArchiveKind.Binary)]
    [InlineData(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0x00, 0x04 }, WhiteListFlatFileArchiveKind.MinistryArchive)]
    [InlineData(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C }, WhiteListFlatFileArchiveKind.MinistryArchive)]
    [InlineData(new byte[] { 0x89, 0x4F, 0x55, 0x57, 0x4C, 0x46, 0x0D, 0x0B }, default(WhiteListFlatFileArchiveKind))]
    [InlineData(new byte[] { 0x88, 0x4F, 0x55, 0x57, 0x4C, 0x46, 0x0D, 0x0A }, default(WhiteListFlatFileArchiveKind))]
    [InlineData(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1D, 0x00, 0x04 }, default(WhiteListFlatFileArchiveKind))]
    [InlineData(new byte[0], default(WhiteListFlatFileArchiveKind))]
    public void Recognize_Prefix_NamesTheKindOfItsSignature(byte[] prefix, WhiteListFlatFileArchiveKind expected)
    {
        // Act & Assert
        StoredArchive.Recognize(prefix).ShouldBe(expected);
    }
}
