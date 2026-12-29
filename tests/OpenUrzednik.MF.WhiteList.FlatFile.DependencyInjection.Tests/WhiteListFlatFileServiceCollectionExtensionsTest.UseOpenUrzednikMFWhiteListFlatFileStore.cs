using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_WithOptions_OwnStore_GetsItsOptionsAndTheContainersServices()
    {
        // Arrange
        using var provider = BuildProvider(
            builder => builder.UseOpenUrzednikMFWhiteListFlatFileStore<CountingStore, CountingStoreOptions>(options => options.Name = "own"),
            services => services.AddSingleton<ActivationCounter>());

        // Act
        var store = provider.GetRequiredService<IWhiteListFlatFileStore>();

        // Assert
        var own = store.ShouldBeOfType<CountingStore>();
        own.Options.Name.ShouldBe("own");
        own.TimeProvider.ShouldBeSameAs(provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileStore_WithOptions_ManyResolves_ActivatesEachComponentOnce()
    {
        // Arrange: every role an app can fill with its own type.
        using var provider = BuildProvider(
            builder => builder.UseOpenUrzednikMFWhiteListFlatFileStore<CountingStore, CountingStoreOptions>()
                .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<CountingArchiveStore, CountingArchiveStoreOptions>(options => options.Directory = _root.File("cold"))
                .UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<CountingArchiveStore, CountingArchiveStoreOptions>(
                    options => options.Directory = _root.File("originals"))
                .UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<CountingArchiveFormat>()
                .UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<CountingRetentionPolicy>(),
            services => services.AddSingleton<ActivationCounter>());
        var counter = provider.GetRequiredService<ActivationCounter>();

        // Act
        for (var i = 0; i < 20; i++)
        {
            provider.GetRequiredService<IWhiteListFlatFileVerifier>();
            provider.GetRequiredService<IWhiteListFlatFileRefresher>();
        }

        await RefreshAsync(provider);

        // Assert
        counter[nameof(CountingStore)].ShouldBe(1);
        counter[nameof(CountingArchiveStore) + ":" + _root.File("cold")].ShouldBe(1);
        counter[nameof(CountingArchiveStore) + ":" + _root.File("originals")].ShouldBe(1);
        counter[nameof(CountingArchiveFormat)].ShouldBe(1);
        counter[nameof(CountingRetentionPolicy)].ShouldBe(1);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_WithOptions_OwnStore_IsDisposedOnceWithTheContainer()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<ActivationCounter>();
        services.AddSingleton(TimeProvider.System);
        services.AddOpenUrzednikMFWhiteListFlatFile().UseOpenUrzednikMFWhiteListFlatFileStore<CountingStore, CountingStoreOptions>();
        ActivationCounter counter;

        // Act
        using (var provider = services.BuildServiceProvider())
        {
            counter = provider.GetRequiredService<ActivationCounter>();
            provider.GetRequiredService<IWhiteListFlatFileVerifier>();
        }

        // Assert
        counter[nameof(CountingStore) + ".Dispose"].ShouldBe(1);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_WithOptions_OwnStoreOfTheDiskStoreOptions_IsActivated()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile()
            .UseOpenUrzednikMFWhiteListFlatFileStore<DiskOptionsStore, WhiteListFlatFileDiskStoreOptions>(options => options.Directory = _root.File("own"));

        using var provider = services.BuildServiceProvider();

        // Act
        var store = provider.GetRequiredService<IWhiteListFlatFileStore>();

        // Assert
        store.ShouldBeOfType<DiskOptionsStore>().Options.Directory.ShouldBe(_root.File("own"));
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_WithOptions_StoreWithoutAnOptionsParameter_ThrowsWhenResolved()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile().UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore, CountingStoreOptions>();
        using var provider = services.BuildServiceProvider();

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => provider.GetRequiredService<IWhiteListFlatFileStore>());
    }

    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileStore_MemoryStore_VerifierChecksTheRefreshedDayInIt()
    {
        // Arrange
        using var provider = BuildProvider(builder => builder.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>());

        // Act
        await RefreshAsync(provider);
        var result = await provider.GetRequiredService<IWhiteListFlatFileVerifier>().CheckNipBankAccountAsync(Nip, Account, Day, Token);

        // Assert
        result.Value.VatStatus.ShouldBe(VatStatus.Exempt);
        provider.GetRequiredService<IWhiteListFlatFileStore>().ShouldBeOfType<WhiteListFlatFileMemoryStore>();
        Directory.Exists(_root.File("hot")).ShouldBeFalse();
    }

    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileStore_DiskStoreAfterAnother_BuildsTheDiskStoreWithItsOptions()
    {
        // Arrange: BuildProvider set the disk store's directory; the memory store replaced it, and the disk store comes back.
        using var provider = BuildProvider(builder => builder.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>()
            .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore>());

        // Act
        await RefreshAsync(provider);

        // Assert
        provider.GetRequiredService<IWhiteListFlatFileStore>().ShouldBeOfType<WhiteListFlatFileDiskStore>();
        Directory.GetFiles(_root.File("hot")).Select(FileName).ShouldBe(["20191121.bin"]);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_WithOptions_ForeignBuilder_ThrowsInvalidOperationException()
    {
        // Arrange
        var builder = new ServiceCollection().AddHttpClient("other");

        // Act
        var exception = Should.Throw<InvalidOperationException>(
            () => builder.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>());

        // Assert
        exception.Message.ShouldContain("'other'");
        exception.Message.ShouldContain(nameof(WhiteListFlatFileServiceCollectionExtensions.AddOpenUrzednikMFWhiteListFlatFile));
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_ForeignBuilder_ThrowsInvalidOperationException()
    {
        // Arrange: a builder of the flat file's client name in a collection without the flat file.
        var builder = new ServiceCollection().AddHttpClient(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => builder.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>());
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileStore_NullBuilder_ThrowsArgumentNullException()
    {
        // Arrange
        IHttpClientBuilder builder = null!;

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => builder.UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>())
            .ParamName.ShouldBe("builder");
    }
}
