using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class WhiteListFlatFileConnectionTest
{
    [Fact]
    public void Create_NoOptions_UsesTheMinistryDirectoryAndThirtyMinutes()
    {
        // Arrange
        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };

        // Act
        var connection = Create(httpClient, null);

        // Assert
        connection.BaseAddress.ShouldBe(new Uri(WhiteListFlatFileOptions.DefaultDownloadUrl));
        connection.Timeout.ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void Create_OptionsWithoutValues_UsesTheDefaults()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var connection = Create(httpClient, new WhiteListFlatFileOptions());

        // Assert
        connection.BaseAddress.ShouldBe(new Uri(WhiteListFlatFileOptions.DefaultDownloadUrl));
        connection.Timeout.ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void Create_OptionsTimeout_UsesIt()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var connection = Create(httpClient, new WhiteListFlatFileOptions { Timeout = TimeSpan.FromMinutes(5) });

        // Assert
        connection.Timeout.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void Create_DownloadUrl_UsesItWithATrailingSlash()
    {
        // Arrange
        using var httpClient = new HttpClient { BaseAddress = new Uri("https://ignored.example.com/") };

        // Act
        var connection = Create(httpClient, new WhiteListFlatFileOptions { DownloadUrl = "https://mirror.example.com/flat" });

        // Assert
        connection.BaseAddress.ShouldBe(new Uri("https://mirror.example.com/flat/"));
    }

    [Fact]
    public void Create_HttpClientBaseAddress_UsesIt()
    {
        // Arrange
        using var httpClient = new HttpClient { BaseAddress = new Uri("https://proxy.example.com/plikplaski/") };

        // Act
        var connection = Create(httpClient, null);

        // Assert
        connection.BaseAddress.ShouldBe(new Uri("https://proxy.example.com/plikplaski/"));
    }

    [Fact]
    public void Create_HttpDownloadUrl_ThrowsWithTheDisplayNameAndTheOptions()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var exception = Should.Throw<ArgumentException>(() => Create(httpClient, new WhiteListFlatFileOptions { DownloadUrl = "http://mirror.example.com/" }));

        // Assert
        exception.ParamName.ShouldBe("options");
        exception.Message.ShouldStartWith("Invalid MF White List flat file url scheme: http://mirror.example.com/. MF White List flat file supports only HTTPS.");
    }

    private static RestRequestExecutor Create(HttpClient httpClient, WhiteListFlatFileOptions? options)
        => WhiteListFlatFileConnection.Create(httpClient, options, new ClientTelemetry(), new FakeTimeProvider());
}
