#if NET
using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

// The extensions forward the day as midnight and the caller's token to the DateTime methods of a real client.
public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest : IDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixtures' day.
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _directory = new();
    private readonly List<HttpClient> _httpClients = [];

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        _directory.Dispose();
    }

    private WhiteListFlatFileDownloadClient CreateSut(out SentRequest handler)
    {
        var stub = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        handler = stub.Sent;
        var httpClient = new HttpClient(stub);
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now));
    }

    // The binary day file of the fixtures' day.
    private static async Task<byte[]> BinaryFileAsync()
    {
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        using (var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z")))
            (await ArchiveDecoder.DecodeAsync(archive, path, ArchiveFixtures.Day, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        return await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
    }
}
#endif
