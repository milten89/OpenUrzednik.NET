using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileArchiveFormat_MinistryArchiveFormat_ColdCacheKeepsTheMinistrysArchive()
    {
        // Arrange
        using var provider = BuildProvider(builder => builder.UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<WhiteListFlatFileMinistryArchiveFormat>());

        // Act
        await RefreshAsync(provider);

        // Assert: the binary format (the default) keeps the day file instead, as the registration test shows.
        (await File.ReadAllBytesAsync(Path.Join(_root.File("cold"), "20191121.archive"), Token)).ShouldBe(Archive);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileArchiveFormat_ForeignBuilder_ThrowsInvalidOperationException()
    {
        // Arrange
        var builder = new ServiceCollection().AddHttpClient("other");

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => builder.UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<WhiteListFlatFileMinistryArchiveFormat>());
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileArchiveFormat_NullBuilder_ThrowsArgumentNullException()
    {
        // Arrange
        IHttpClientBuilder builder = null!;

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => builder.UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<WhiteListFlatFileMinistryArchiveFormat>())
            .ParamName.ShouldBe("builder");
    }
}
