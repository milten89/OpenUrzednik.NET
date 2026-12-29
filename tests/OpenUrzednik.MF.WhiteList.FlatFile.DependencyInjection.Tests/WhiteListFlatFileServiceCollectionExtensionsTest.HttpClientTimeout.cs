using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public void HttpClientTimeout_NotSet_IsThirtyMinutes()
    {
        // Act
        var timeout = WhiteListFlatFileServiceCollectionExtensions.HttpClientTimeout(new WhiteListFlatFileOptions());

        // Assert
        timeout.ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void HttpClientTimeout_Set_IsTheOptionsTimeout()
    {
        // Act
        var timeout = WhiteListFlatFileServiceCollectionExtensions.HttpClientTimeout(new WhiteListFlatFileOptions { Timeout = TimeSpan.FromSeconds(7) });

        // Assert
        timeout.ShouldBe(TimeSpan.FromSeconds(7));
    }
}
