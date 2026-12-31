using System.Net;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

// WhiteListFlatFileOptions.AcceptOtherArchiveLayouts (#576): an archive of another layout than the ministry's is refused, or decoded
// with event 2012 and the span tag.
public sealed partial class WhiteListFlatFileDownloadClientTest
{
    private const string LayoutAcceptedTemplate = "MF White List flat file of {date} accepted by {operation} in another archive layout: {refusal}";

    [Fact]
    public async Task OpenArchiveAsync_OtherLayoutNotAccepted_LogsFileRejectedAndLeavesNoFile()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateLayoutSut(acceptOtherArchiveLayouts: false, logger, tracer);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("plain-header.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<SerializationError>(result).Message.ShouldBe(SevenZipPackedHeader.PlainMessage);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.FileRejected, null, "MF White List flat file of {date} rejected by {operation}: {code}",
            "date", "2019-11-21", "operation", "OpenArchiveAsync", "code", SerializationError.ErrorCode);
        logger.DidNotReceive().Log(Arg.Any<OpenUrzednikLogLevel>(), WhiteListFlatFileEvents.ArchiveLayoutAccepted, Arg.Any<Exception?>(), Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
        span.DidNotReceive().SetTag("mf_white_list_flat_file.layout_accepted", Arg.Any<bool>());
    }

    [Theory]
    [InlineData("plain-header.7z", SevenZipPackedHeader.PlainMessage)]
    [InlineData("ppmd.7z", SevenZipFileList.MethodMessage)]
    public async Task OpenArchiveAsync_OtherLayoutAccepted_LogsLayoutAcceptedTagsTheSpanAndDecodes(string fixture, string refusal)
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateLayoutSut(acceptOtherArchiveLayouts: true, logger, tracer);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes(fixture));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveLayoutAccepted, null, LayoutAcceptedTemplate,
            "date", "2019-11-21", "operation", "OpenArchiveAsync", "refusal", refusal);
        span.Received(1).SetTag("mf_white_list_flat_file.layout_accepted", true);
        span.DidNotReceive().SetTag("error.type", Arg.Any<string>());
    }

    [Fact]
    public async Task DownloadAsync_OtherLayoutAccepted_LogsLayoutAcceptedForTheDownload()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateLayoutSut(acceptOtherArchiveLayouts: true, logger, tracer, Archive("plain-header.7z"));

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveLayoutAccepted, null, LayoutAcceptedTemplate,
            "date", "2019-11-21", "operation", "DownloadAsync", "refusal", SevenZipPackedHeader.PlainMessage);
        span.Received(1).SetTag("mf_white_list_flat_file.layout_accepted", true);
    }

    [Fact]
    public async Task OpenArchiveAsync_MinistryLayoutAccepted_LogsNothingAndDoesNotTag()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateLayoutSut(acceptOtherArchiveLayouts: true, logger, tracer);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        logger.DidNotReceive().Log(Arg.Any<OpenUrzednikLogLevel>(), WhiteListFlatFileEvents.ArchiveLayoutAccepted, Arg.Any<Exception?>(), Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
        span.DidNotReceive().SetTag("mf_white_list_flat_file.layout_accepted", Arg.Any<bool>());
    }

    [Fact]
    public async Task OpenArchiveAsync_OtherLayoutAcceptedButDamaged_ReturnsTheDamage()
    {
        // Arrange: checksum-missing.7z's file list isn't packed (7-Zip doesn't pack the list of one entry).
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateLayoutSut(acceptOtherArchiveLayouts: true, logger, tracer);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("checksum-missing.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumMissingError>(result);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveLayoutAccepted, null, LayoutAcceptedTemplate,
            "date", "2019-11-21", "operation", "OpenArchiveAsync", "refusal", SevenZipPackedHeader.PlainMessage);
        span.Received(1).SetTag("mf_white_list_flat_file.layout_accepted", true);
    }

    [Fact]
    public async Task OpenArchiveAsync_OptionChangedAfterTheConstructor_KeepsTheValueItRead()
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath };
        var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        _httpClients.Add(httpClient);
        var sut = new WhiteListFlatFileDownloadClient(httpClient, options, new FakeTimeProvider(Now));
        options.AcceptOtherArchiveLayouts = true;
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("plain-header.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<SerializationError>(result).Message.ShouldBe(SevenZipPackedHeader.PlainMessage);
    }

    [Fact]
    public async Task OpenArchiveAsync_NoOptions_RefusesOtherLayouts()
    {
        // Arrange
        var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        _httpClients.Add(httpClient);
        var sut = new WhiteListFlatFileDownloadClient(httpClient, options: null, new FakeTimeProvider(Now));
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("plain-header.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().Message.ShouldBe(SevenZipPackedHeader.PlainMessage);
    }

    // A client of the given option that serves the response, if given.
    private WhiteListFlatFileDownloadClient CreateLayoutSut(bool acceptOtherArchiveLayouts, IOpenUrzednikLogger logger, IOpenUrzednikTraceSource traceSource,
        HttpResponseMessage? response = null)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(response ?? new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        _httpClients.Add(httpClient);
        var options = new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, AcceptOtherArchiveLayouts = acceptOtherArchiveLayouts };
        return new WhiteListFlatFileDownloadClient(httpClient, options, new FakeTimeProvider(Now),
            new OpenUrzednikTelemetry { Logger = logger, TraceSource = traceSource });
    }
}
