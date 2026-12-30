using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_DiskArchiveStore_RefresherKeepsTheMinistrysArchiveUnchanged()
    {
        // Arrange
        using var provider = BuildProvider(builder => builder
            .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
                options => options.Directory = _root.File("originals")));

        // Act
        await RefreshAsync(provider);

        // Assert: the ministry's .7z itself, next to the cold cache's binary archive.
        Directory.GetFiles(_root.File("originals")).Select(FileName).ShouldBe(["20191121.archive"]);
        (await File.ReadAllBytesAsync(Path.Join(_root.File("originals"), "20191121.archive"), Token)).ShouldBe(Archive);
        Directory.GetFiles(_root.File("cold")).Select(FileName).ShouldBe(["20191121.archive"]);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_NotCalled_RegistersNoMinistryArchiveStore()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddOpenUrzednikMFWhiteListFlatFile();

        // Assert: the refresher gets none, so it keeps no originals.
        services.ShouldNotContain(descriptor => descriptor.IsKeyedService);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_NoDirectory_IsOriginalsNextToTheDefaultColdCache()
    {
        // Arrange: resolving the refresher creates no directory and checks that the two disk archive stores don't share one.
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        Assert.SkipWhen(localAppData.Length == 0, "The machine has no local application data folder.");
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile()
            .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>();
        using var provider = services.BuildServiceProvider();

        // Act
        provider.GetRequiredService<IWhiteListFlatFileRefresher>();
        var options = provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDiskArchiveStoreOptions>>()
            .Get(WhiteListFlatFileServiceCollectionExtensions.HttpClientName + "/ministry-archive-store");

        // Assert
        options.Directory.ShouldBe(Path.Join(localAppData, "OpenUrzednik", "MF.WhiteList.FlatFile", "originals"));
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_DirectoryOfTheColdCache_ThrowsWhenTheRefresherIsResolved()
    {
        // Arrange
        using var provider = BuildProvider(builder => builder
            .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
                options => options.Directory = _root.File("cold")));

        // Act & Assert
        Should.Throw<ArgumentException>(() => provider.GetRequiredService<IWhiteListFlatFileRefresher>()).ParamName.ShouldBe("ministryArchiveStore");
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_InvalidOptions_FailsStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile()
            .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
                options => options.Directory = "relative");
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.OptionsName.ShouldBe(WhiteListFlatFileServiceCollectionExtensions.HttpClientName + "/ministry-archive-store");
    }

    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_OnTheKeysBuilder_OnlyTheKeysRefresherKeepsOriginals()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now));
        OnTestFolders(services.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = WorkDirectory), "hot", "cold");
        OnTestFolders(services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.WorkDirectory = WorkDirectory), "tenant-hot", "tenant-cold")
            .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
                options => options.Directory = _root.File("tenant-originals"));
        using var provider = services.BuildServiceProvider();

        // Act
        await RefreshAsync(provider);
        await RefreshAsync(provider, "tenant");

        // Assert
        Directory.GetFiles(_root.File("tenant-originals")).Select(FileName).ShouldBe(["20191121.archive"]);
        Directory.GetDirectories(_root.FullPath).Select(FileName).ShouldBe(["cold", "hot", "tenant-cold", "tenant-hot", "tenant-originals", "work"], ignoreOrder: true);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_ForeignBuilder_ThrowsInvalidOperationException()
    {
        // Arrange
        var builder = new ServiceCollection().AddHttpClient("other");

        // Act & Assert
        Should.Throw<InvalidOperationException>(
            () => builder.UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>());
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore_NullBuilder_ThrowsArgumentNullException()
    {
        // Arrange
        IHttpClientBuilder builder = null!;

        // Act & Assert
        Should.Throw<ArgumentNullException>(
            () => builder.UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>())
            .ParamName.ShouldBe("builder");
    }
}
