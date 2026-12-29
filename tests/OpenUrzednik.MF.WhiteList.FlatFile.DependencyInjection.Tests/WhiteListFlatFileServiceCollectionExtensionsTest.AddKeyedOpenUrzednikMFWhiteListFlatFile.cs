using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_Key_ResolvesEveryServiceUnderTheKeyOnly()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant");
        using var provider = services.BuildServiceProvider();

        // Act
        var verifier = provider.GetRequiredKeyedService<IWhiteListFlatFileVerifier>("tenant");

        // Assert
        verifier.ShouldBeSameAs(provider.GetRequiredKeyedService<WhiteListFlatFileVerifier>("tenant"));
        provider.GetRequiredKeyedService<IWhiteListFlatFileStore>("tenant").ShouldBeOfType<WhiteListFlatFileDiskStore>();
        provider.GetRequiredKeyedService<IWhiteListFlatFileArchiveStore>("tenant").ShouldBeOfType<WhiteListFlatFileDiskArchiveStore>();
        provider.GetRequiredKeyedService<IWhiteListFlatFileRefresher>("tenant").ShouldBeOfType<WhiteListFlatFileRefresher>();
        provider.GetRequiredKeyedService<WhiteListFlatFileDownloadClient>("tenant").ShouldNotBeNull();
        provider.GetService<IWhiteListFlatFileVerifier>().ShouldBeNull();
        provider.GetService<IWhiteListFlatFileRefresher>().ShouldBeNull();
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_Key_ReturnsBuilderOfTheKeysHttpClient()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var builder = services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant");

        // Assert
        builder.Name.ShouldBe("OpenUrzednik.MF.WhiteList.FlatFile:tenant");
    }

    [Fact]
    public async Task AddKeyedOpenUrzednikMFWhiteListFlatFile_TwoKeysAndTheDefault_KeepTheirOwnStoresAndOptions()
    {
        // Arrange: three setups on folders of their own; only the first key refreshes.
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        OnTestFolders(services.AddKeyedOpenUrzednikMFWhiteListFlatFile("first", options =>
        {
            options.WorkDirectory = WorkDirectory;
            options.Timeout = TimeSpan.FromMinutes(1);
        }), "first-hot", "first-cold");
        OnTestFolders(services.AddKeyedOpenUrzednikMFWhiteListFlatFile("second", options => options.Timeout = TimeSpan.FromMinutes(2)), "second-hot", "second-cold");
        OnTestFolders(services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Timeout = TimeSpan.FromMinutes(3)), "hot", "cold");
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // Act
        await RefreshAsync(provider, "first");
        var first = await provider.GetRequiredKeyedService<IWhiteListFlatFileVerifier>("first").CheckNipBankAccountAsync(Nip, Account, Day, Token);
        var second = await provider.GetRequiredKeyedService<IWhiteListFlatFileVerifier>("second").CheckNipBankAccountAsync(Nip, Account, Day, Token);
        var unkeyed = await provider.GetRequiredService<IWhiteListFlatFileVerifier>().CheckNipBankAccountAsync(Nip, Account, Day, Token);

        // Assert
        first.Value.VatStatus.ShouldBe(VatStatus.Exempt);
        second.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
        unkeyed.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
        Directory.GetFiles(_root.File("first-hot")).Select(FileName).ShouldBe(["20191121.bin"]);
        provider.GetRequiredKeyedService<IWhiteListFlatFileStore>("second").ShouldNotBeSameAs(provider.GetRequiredKeyedService<IWhiteListFlatFileStore>("first"));
        provider.GetRequiredService<IWhiteListFlatFileStore>().ShouldNotBeSameAs(provider.GetRequiredKeyedService<IWhiteListFlatFileStore>("first"));
        using var firstClient = factory.CreateClient("OpenUrzednik.MF.WhiteList.FlatFile:first");
        using var secondClient = factory.CreateClient("OpenUrzednik.MF.WhiteList.FlatFile:second");
        using var defaultClient = factory.CreateClient(WhiteListFlatFileServiceCollectionExtensions.HttpClientName);
        firstClient.Timeout.ShouldBe(TimeSpan.FromMinutes(1));
        secondClient.Timeout.ShouldBe(TimeSpan.FromMinutes(2));
        defaultClient.Timeout.ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_CalledTwiceWithTheKey_RegistersOnceAndAppliesBothConfigurations()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.Timeout = TimeSpan.FromMinutes(5));
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.MaxStoreDays = 4);

        // Assert
        services.Count(descriptor => descriptor.ServiceType == typeof(WhiteListFlatFileVerifier)).ShouldBe(1);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileOptions>>().Get("tenant");
        options.Timeout.ShouldBe(TimeSpan.FromMinutes(5));
        options.MaxStoreDays.ShouldBe(4);
        provider.GetRequiredService<IOptions<WhiteListFlatFileOptions>>().Value.MaxStoreDays.ShouldBe(2);
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_InvalidOptions_FailsStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.MaxStoreDays = 0);
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.OptionsName.ShouldBe("tenant");
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_UseOnTheKeysBuilder_ReplacesOnlyTheKeysStore()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile();
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant").UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileMemoryStore>();
        using var provider = services.BuildServiceProvider();

        // Act
        var keyed = provider.GetRequiredKeyedService<IWhiteListFlatFileStore>("tenant");

        // Assert
        keyed.ShouldBeOfType<WhiteListFlatFileMemoryStore>();
        provider.GetRequiredService<IWhiteListFlatFileStore>().ShouldBeOfType<WhiteListFlatFileDiskStore>();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_BlankKey_ThrowsArgumentException(string serviceKey)
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var exception = Should.Throw<ArgumentException>(() => services.AddKeyedOpenUrzednikMFWhiteListFlatFile(serviceKey));

        // Assert
        exception.ParamName.ShouldBe("serviceKey");
        services.ShouldBeEmpty();
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_NullKey_ThrowsArgumentNullException()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => services.AddKeyedOpenUrzednikMFWhiteListFlatFile(null!));

        // Assert
        exception.ParamName.ShouldBe("serviceKey");
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_NullServices_ThrowsArgumentNullException()
    {
        // Arrange
        IServiceCollection services = null!;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant"));

        // Assert
        exception.ParamName.ShouldBe("services");
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFile_NullServicesAndNullKey_ThrowsForServicesFirst()
    {
        // Arrange
        IServiceCollection services = null!;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => services.AddKeyedOpenUrzednikMFWhiteListFlatFile(null!));

        // Assert
        exception.ParamName.ShouldBe("services");
    }
}
