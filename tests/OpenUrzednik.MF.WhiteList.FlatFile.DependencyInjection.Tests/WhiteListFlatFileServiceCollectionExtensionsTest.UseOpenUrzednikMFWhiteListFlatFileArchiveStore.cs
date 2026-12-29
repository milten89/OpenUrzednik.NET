using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileArchiveStore_OwnStore_RefresherKeepsTheArchiveInIt()
    {
        // Arrange
        using var provider = BuildProvider(
            builder => builder.UseOpenUrzednikMFWhiteListFlatFileArchiveStore<CountingArchiveStore, CountingArchiveStoreOptions>(
                options => options.Directory = _root.File("own-cold")),
            services => services.AddSingleton<ActivationCounter>());

        // Act
        await RefreshAsync(provider);

        // Assert
        provider.GetRequiredService<IWhiteListFlatFileArchiveStore>().ShouldBeOfType<CountingArchiveStore>().Options.Directory.ShouldBe(_root.File("own-cold"));
        Directory.GetFiles(_root.File("own-cold")).Select(FileName).ShouldBe(["20191121.archive"]);
        Directory.Exists(_root.File("cold")).ShouldBeFalse();
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileArchiveStore_InvalidDiskArchiveStoreOptions_FailsStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile()
            .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(options => options.MaxTotalBytes = 1);
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.Message.ShouldContain("size limit: 1 bytes");
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileArchiveStore_ForeignBuilder_ThrowsInvalidOperationException()
    {
        // Arrange
        var builder = new ServiceCollection().AddHttpClient("other");

        // Act & Assert
        Should.Throw<InvalidOperationException>(
            () => builder.UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>());
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileArchiveStore_NullBuilder_ThrowsArgumentNullException()
    {
        // Arrange
        IHttpClientBuilder builder = null!;

        // Act & Assert
        Should.Throw<ArgumentNullException>(
            () => builder.UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>())
            .ParamName.ShouldBe("builder");
    }
}
