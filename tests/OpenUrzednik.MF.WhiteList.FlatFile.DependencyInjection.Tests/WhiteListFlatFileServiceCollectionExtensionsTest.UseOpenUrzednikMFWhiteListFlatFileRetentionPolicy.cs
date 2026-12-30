using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy_OwnPolicy_RefresherAsksIt()
    {
        // Arrange
        using var provider = BuildProvider(builder => builder.UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<CountingRetentionPolicy>(),
            services => services.AddSingleton<ActivationCounter>());

        // Act
        await RefreshAsync(provider);

        // Assert
        provider.GetRequiredService<ActivationCounter>()[nameof(CountingRetentionPolicy.SelectDaysToDelete)].ShouldBe(1);
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy_ForeignBuilder_ThrowsInvalidOperationException()
    {
        // Arrange
        var builder = new ServiceCollection().AddHttpClient("other");

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => builder.UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<CountingRetentionPolicy>());
    }

    [Fact]
    public void UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy_NullBuilder_ThrowsArgumentNullException()
    {
        // Arrange
        IHttpClientBuilder builder = null!;

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => builder.UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<CountingRetentionPolicy>())
            .ParamName.ShouldBe("builder");
    }
}
