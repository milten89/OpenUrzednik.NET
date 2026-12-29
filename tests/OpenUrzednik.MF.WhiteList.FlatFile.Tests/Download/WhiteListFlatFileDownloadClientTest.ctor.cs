using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public void Ctor_NullHttpClient_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileDownloadClient(null!)).ParamName.ShouldBe("httpClient");
    }

    [Fact]
    public void Ctor_NullHttpClientWithOptions_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileDownloadClient(null!, new WhiteListFlatFileOptions())).ParamName.ShouldBe("httpClient");
    }

    [Theory]
    [InlineData(0, 30, "MaxStoreDays")]
    [InlineData(2, -1, "MaxArchiveDays")]
    public void Ctor_InvalidOptions_ThrowsArgumentException(int maxStoreDays, int maxArchiveDays, string paramName)
    {
        // Arrange
        using var httpClient = new HttpClient();
        var options = new WhiteListFlatFileOptions { MaxStoreDays = maxStoreDays, MaxArchiveDays = maxArchiveDays };

        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileDownloadClient(httpClient, options)).ParamName.ShouldBe(paramName);
    }

    [Fact]
    public void Ctor_RelativeWorkDirectory_ThrowsArgumentException()
    {
        // Arrange
        using var httpClient = new HttpClient();
        var options = new WhiteListFlatFileOptions { WorkDirectory = "work" };

        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileDownloadClient(httpClient, options)).ParamName.ShouldBe("WorkDirectory");
    }

    [Fact]
    public void Ctor_HttpBaseAddress_ThrowsArgumentException()
    {
        // Arrange
        using var httpClient = new HttpClient { BaseAddress = new Uri("http://mirror.example.com/plikplaski/") };

        // Act
        var exception = Should.Throw<ArgumentException>(() => new WhiteListFlatFileDownloadClient(httpClient));

        // Assert
        exception.ParamName.ShouldBe("httpClient");
        exception.Message.ShouldStartWith("Invalid MF White List flat file url scheme");
    }

    [Fact]
    public void Ctor_NoWorkDirectory_UsesTheDefaultUnderLocalApplicationData()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient);

        // Assert
        sut.WorkDirectory.ShouldBe(WhiteListFlatFileDownloadClient.DefaultWorkDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify)));
    }

    // No download: with no options its work file would go to the machine's real local application data.
    [Fact]
    public void Ctor_NoOptions_AllowsThreeDownloadResumes()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient);

        // Assert
        sut.MaxDownloadResumes.ShouldBe(3);
    }

    [Fact]
    public void Ctor_MaxDownloadResumes_UsesIt()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, MaxDownloadResumes = 7 });

        // Assert
        sut.MaxDownloadResumes.ShouldBe(7);
    }

    [Fact]
    public void Ctor_WorkDirectory_UsesIt()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath });

        // Assert
        sut.WorkDirectory.ShouldBe(_directory.FullPath);
        sut.MaxArchiveLength.ShouldBe(1L << 30);
        // 4096 bytes of header, two lists of 2^26 hashes of 64 bytes, two indexes of 262,144 bytes and 10,000 masks of 26 bytes end at
        // 8,590,722,976; the block table starts at the next multiple of 4096 (8,590,725,120) with 8 bytes for each of its 2,097,344 blocks
        sut.MaxBinaryLength.ShouldBe(8_607_503_872L);
    }

    [Fact]
    public async Task Ctor_DownloadUrl_DownloadsFromIt()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://ignored.example.com/") };
        _httpClients.Add(httpClient);
        var sut = new WhiteListFlatFileDownloadClient(httpClient,
            new WhiteListFlatFileOptions { DownloadUrl = "https://mirror.example.com/flat", WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now));

        // Act
        await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        handler.Request!.RequestUri.ShouldBe(new Uri("https://mirror.example.com/flat/20191121.7z"));
    }

    [Fact]
    public async Task Ctor_HttpClientOnly_UsesTheSystemClock()
    {
        // Arrange: a day far after tomorrow by any clock is rejected before a request or a file
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        var sut = new WhiteListFlatFileDownloadClient(httpClient);

        // Act
        var result = await sut.DownloadAsync(TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(3), TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ValidationError<DateTime>>();
        handler.Request.ShouldBeNull();
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Speed)]
    [InlineData(WhiteListFlatFileProfile.Balanced)]
    [InlineData(WhiteListFlatFileProfile.Memory)]
    public void Ctor_Profile_SetsThePipelineByTheProfileAndTheCores(WhiteListFlatFileProfile profile)
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, Profile = profile });

        // Assert: Speed pipelines on a machine with at least three logical processors, the others never.
        (sut.Pipeline is not null).ShouldBe(profile == WhiteListFlatFileProfile.Speed && Environment.ProcessorCount >= 3);
    }

    [Fact]
    public void Ctor_DecodeMethodPipelined_SetsThePipelineOnAnyProfile()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient,
            new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, DecodeMethod = WhiteListFlatFileDecodeMethod.Pipelined });

        // Assert
        sut.Pipeline.ShouldNotBeNull();
    }

    [Fact]
    public void Ctor_NoOptions_DecodesOnASingleStream()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act
        var sut = new WhiteListFlatFileDownloadClient(httpClient);

        // Assert
        sut.Pipeline.ShouldBeNull();
    }
}
