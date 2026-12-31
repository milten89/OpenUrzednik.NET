using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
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

        // Assert
        result.IsSuccess.ShouldBe(accept);
        if (result.IsSuccess)
            result.Value.Dispose();
    }
}
