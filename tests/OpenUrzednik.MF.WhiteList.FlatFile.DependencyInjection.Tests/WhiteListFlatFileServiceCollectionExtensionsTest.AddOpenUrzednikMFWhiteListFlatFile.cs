using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

using OpenUrzednik.Core.Errors;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_NoConfiguration_ResolvesEveryService()
    {
        // Arrange: resolving creates no directory, so the default ones are safe here.
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile();
        using var provider = services.BuildServiceProvider();

        // Act
        var verifier = provider.GetRequiredService<IWhiteListFlatFileVerifier>();
        var refresher = provider.GetRequiredService<IWhiteListFlatFileRefresher>();

        // Assert
        verifier.ShouldBeSameAs(provider.GetRequiredService<WhiteListFlatFileVerifier>());
        provider.GetRequiredService<IWhiteListFlatFileStore>().ShouldBeOfType<WhiteListFlatFileDiskStore>()
            .ShouldBeSameAs(provider.GetRequiredService<IWhiteListFlatFileStore>());
        provider.GetRequiredService<IWhiteListFlatFileArchiveStore>().ShouldBeOfType<WhiteListFlatFileDiskArchiveStore>()
            .ShouldBeSameAs(provider.GetRequiredService<IWhiteListFlatFileArchiveStore>());
        refresher.ShouldBeOfType<WhiteListFlatFileRefresher>().ShouldNotBeSameAs(provider.GetRequiredService<IWhiteListFlatFileRefresher>());
        provider.GetRequiredService<WhiteListFlatFileDownloadClient>().ShouldNotBeSameAs(provider.GetRequiredService<WhiteListFlatFileDownloadClient>());
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_Services_ReturnsBuilderOfTheSharedHttpClient()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var builder = services.AddOpenUrzednikMFWhiteListFlatFile();

        // Assert
        builder.Name.ShouldBe(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);
        builder.Name.ShouldBe("OpenUrzednik.MF.WhiteList.FlatFile");
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_Refresh_VerifierChecksTheImportedDay()
    {
        // Arrange
        using var provider = BuildProvider();

        // Act
        await RefreshAsync(provider);
        var result = await provider.GetRequiredService<IWhiteListFlatFileVerifier>().CheckNipBankAccountAsync(Nip, Account, Day, Token);

        // Assert: the refresher imported into the store the verifier checks, kept the binary archive in the cold cache and cleaned up.
        result.Value.VatStatus.ShouldBe(VatStatus.Exempt);
        Directory.GetFiles(_root.File("hot")).Select(FileName).ShouldBe(["20191121.bin"]);
        Directory.GetFiles(_root.File("cold")).Select(FileName).ShouldBe(["20191121.archive"]);
        (await File.ReadAllBytesAsync(Path.Join(_root.File("cold"), "20191121.archive"), Token)).Take(6).ShouldNotBe(Archive.Take(6));
        Directory.GetFiles(WorkDirectory).ShouldBeEmpty();
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_ManyComponents_ReadTheOptionsOnce()
    {
        // Arrange: each run of the delegate makes another options instance.
        var runs = 0;
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(_ => Interlocked.Increment(ref runs));
        using var provider = services.BuildServiceProvider();

        // Act: every component that takes the options, and the HttpClient whose timeout comes from them.
        provider.GetRequiredService<IWhiteListFlatFileVerifier>();
        provider.GetRequiredService<IWhiteListFlatFileRefresher>();
        provider.GetRequiredService<IWhiteListFlatFileRefresher>();
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);

        // Assert
        runs.ShouldBe(1);
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_NoTimeout_HttpClientWaitsThirtyMinutes()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile();
        using var provider = services.BuildServiceProvider();

        // Act
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);

        // Assert
        httpClient.Timeout.ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-1)]
    public void AddOpenUrzednikMFWhiteListFlatFile_Timeout_IsTheHttpClientsTimeout(int minutes)
    {
        // Arrange: -1 is Timeout.InfiniteTimeSpan.
        var timeout = minutes < 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromMinutes(minutes);
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Timeout = timeout);
        using var provider = services.BuildServiceProvider();

        // Act
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);

        // Assert
        httpClient.Timeout.ShouldBe(timeout);
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_InvalidOptions_FailsStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.MaxStoreDays = 0);
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.Message.ShouldContain("hot store size: 0");
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_InvalidOptionsWithoutHost_ThrowsWhenAComponentIsCreated()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Timeout = TimeSpan.Zero);
        using var provider = services.BuildServiceProvider();

        // Act & Assert
        Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IWhiteListFlatFileVerifier>());
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_CalledTwice_RegistersOnceAndAppliesBothConfigurations()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Timeout = TimeSpan.FromMinutes(5));
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.MaxStoreDays = 4);

        // Assert
        services.Count(descriptor => descriptor.ServiceType == typeof(WhiteListFlatFileVerifier)).ShouldBe(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IWhiteListFlatFileStore)).ShouldBe(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(WhiteListFlatFileSetup)).ShouldBe(1);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<WhiteListFlatFileOptions>>().Value;
        options.Timeout.ShouldBe(TimeSpan.FromMinutes(5));
        options.MaxStoreDays.ShouldBe(4);
        var factoryOptions = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);
        factoryOptions.HttpMessageHandlerBuilderActions.Count.ShouldBe(1);
        factoryOptions.HttpClientActions.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileProfile.Memory, WhiteListFlatFileReadMethod.RandomAccess)]
    [InlineData(WhiteListFlatFileProfile.Speed, WhiteListFlatFileReadMethod.MemoryMapped)]
    public void AddOpenUrzednikMFWhiteListFlatFile_Profile_SetsTheHotStoresReadMethod(WhiteListFlatFileProfile profile, WhiteListFlatFileReadMethod expected)
    {
        // Arrange: a store of the app's own on the disk store's options shows what the package passes the built-in one.
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Profile = profile)
            .UseOpenUrzednikMFWhiteListFlatFileStore<DiskOptionsStore, WhiteListFlatFileDiskStoreOptions>();
        using var provider = services.BuildServiceProvider();

        // Act
        var store = provider.GetRequiredService<IWhiteListFlatFileStore>();

        // Assert
        store.ShouldBeOfType<DiskOptionsStore>().Options.ReadMethod.ShouldBe(expected);
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_ReadMethodSet_WinsOverTheProfile()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Profile = WhiteListFlatFileProfile.Memory)
            .UseOpenUrzednikMFWhiteListFlatFileStore<DiskOptionsStore, WhiteListFlatFileDiskStoreOptions>(
                options => options.ReadMethod = WhiteListFlatFileReadMethod.MemoryMapped);
        using var provider = services.BuildServiceProvider();

        // Act
        var store = provider.GetRequiredService<IWhiteListFlatFileStore>();

        // Assert
        store.ShouldBeOfType<DiskOptionsStore>().Options.ReadMethod.ShouldBe(WhiteListFlatFileReadMethod.MemoryMapped);
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_InvalidStoreOptions_FailsStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile()
            .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(options => options.Directory = "relative");
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.Message.ShouldContain("disk store directory");
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFile_NullServices_ThrowsArgumentNullException()
    {
        // Arrange
        IServiceCollection services = null!;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => services.AddOpenUrzednikMFWhiteListFlatFile());

        // Assert
        exception.ParamName.ShouldBe("services");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_AcceptOtherArchiveLayouts_ReachesTheDownloadClient(bool accept)
    {
        // Arrange: plain-header.7z's file list isn't packed, unlike the ministry's (#576).
        using var provider = BuildProvider(configureOptions: options => options.AcceptOtherArchiveLayouts = accept);
        var client = provider.GetRequiredService<WhiteListFlatFileDownloadClient>();
        using var archive = new MemoryStream(ReadFixture("plain-header.7z"));

        // Act
        var result = await client.OpenArchiveAsync(Day, archive, Token);

        // Assert: refused by default with the rule it breaks (SevenZipPackedHeader.PlainMessage, internal to the package).
        result.IsSuccess.ShouldBe(accept);
        if (result.IsSuccess)
            result.Value.Dispose();
        else
            result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>().Message.ShouldBe("The flat file's archive has a file list that isn't packed, unlike the ministry's.");
    }
}
