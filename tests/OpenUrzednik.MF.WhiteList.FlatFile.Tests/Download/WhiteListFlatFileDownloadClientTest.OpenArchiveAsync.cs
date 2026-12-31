using System.Diagnostics.CodeAnalysis;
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

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public async Task OpenArchiveAsync_ValidArchive_ReturnsTheDayAndLeavesTheStreamOpen()
    {
        // Arrange
        var sut = CreateSut();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day.AddHours(7), archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        archive.CanRead.ShouldBeTrue();
    }

    [Fact]
    public async Task OpenArchiveAsync_StreamNotAtItsStart_ReadsFromItsPosition()
    {
        // Arrange
        var sut = CreateSut();
        using var archive = new MemoryStream([1, 2, 3, .. ArchiveFixtures.Bytes("valid.7z")]) { Position = 3 };

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
    }

    [Fact]
    public async Task OpenArchiveAsync_DayLongAgo_ChecksTheArchiveWithoutADateCheck()
    {
        // Arrange: no date check, an archive store may keep a day for years
        var sut = CreateSut();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day.AddYears(-3), archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileDateMismatchError>(result).ExpectedDate.ShouldBe(Day.AddYears(-3));
    }

    [Fact]
    public async Task OpenArchiveAsync_DayAfterTomorrow_ChecksTheArchiveWithoutADateCheck()
    {
        // Arrange
        var sut = CreateSut();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day.AddDays(5), archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileDateMismatchError>(result).ActualDate.ShouldBe(Day);
    }

    [Theory]
    [InlineData("malformed-json.7z", typeof(SerializationError))]
    [InlineData("checksum-1025.7z", typeof(WhiteListFlatFileChecksumInvalidError))]
    [InlineData("duplicate.7z", typeof(WhiteListFlatFileNotSortedError))]
    public async Task OpenArchiveAsync_DamagedArchive_ReturnsItsErrorAndLeavesNoFile(string fixture, Type errorType)
    {
        // Arrange
        var sut = CreateSut();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes(fixture));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().GetType().ShouldBe(errorType);
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenArchiveAsync_WrittenFileDamaged_ReturnsBlockDamagedAndLeavesNoFile()
    {
        // Arrange: the archive is fine, but the day file decoded from it changes before the client checks it.
        var sut = CreateSut(new HttpResponseMessage(System.Net.HttpStatusCode.NotImplemented), Damage);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileBlockDamagedError>(result);
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenArchiveAsync_CancelledWhileTheWrittenFileIsChecked_ThrowsAndLeavesNoFile()
    {
        // Arrange: the caller cancels once the archive is decoded, so the check of the written file stops.
        using var cancellation = new CancellationTokenSource();
        var sut = CreateSut(new HttpResponseMessage(System.Net.HttpStatusCode.NotImplemented), _ => cancellation.Cancel());
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenArchiveAsync(Day, archive, cancellation.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenArchiveAsync_WrittenFileGone_ThrowsAndLeavesNoFile()
    {
        // Arrange: the work directory's own failure while the written file is checked propagates (ADR-0027).
        var sut = CreateSut(new HttpResponseMessage(System.Net.HttpStatusCode.NotImplemented), File.Delete);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        await Should.ThrowAsync<FileNotFoundException>(() => sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenArchiveAsync_EmptyArchive_ReturnsTheDecodersSerializationError()
    {
        // Arrange: an empty stream is within the limit, so the decoder rejects it
        var sut = CreateSut();
        using var archive = new MemoryStream();

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<SerializationError>(result).Message.ShouldBe("The flat file's archive is shorter than a 7z start header.");
    }

    [Fact]
    public async Task OpenArchiveAsync_ArchiveOverTheLimit_ReturnsSerializationError()
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes("valid.7z");
        var sut = CreateSut(maxArchiveLength: bytes.Length - 1);
        using var archive = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<SerializationError>(result).Message.ShouldBe("The flat file's archive is longer than the limit.");
    }

    [Fact]
    public async Task OpenArchiveAsync_ArchiveAtTheLimit_ReturnsTheDay()
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes("valid.7z");
        var sut = CreateSut(maxArchiveLength: bytes.Length);
        using var archive = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
    }

    [Fact]
    public async Task OpenArchiveAsync_Cancelled_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenArchiveAsync(Day, archive, cts.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenArchiveAsync_CancelledWhileDecoding_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        using var archive = new CancellingStream(ArchiveFixtures.Bytes("valid.7z"), cts);

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenArchiveAsync(Day, archive, cts.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenArchiveAsync_StreamFails_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        using var archive = new FailingStream();
        await Should.ThrowAsync<IOException>(() => sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public void OpenArchiveAsync_NullArchive_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = sut.OpenArchiveAsync(Day, null!, TestContext.Current.CancellationToken); }).ParamName.ShouldBe("archive");
    }

    [SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The call throws on its argument check, before it starts a task.")]
    [Fact]
    public void OpenArchiveAsync_UnreadableArchive_ThrowsArgumentException()
    {
        // Arrange
        var sut = CreateSut();
        using var archive = new WriteOnlyStream();

        // Act
        var exception = Should.Throw<ArgumentException>(() => { _ = sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken); });

        // Assert
        exception.ParamName.ShouldBe("archive");
        exception.Message.ShouldStartWith("The stream must be readable.");
    }

    [Fact]
    public async Task OpenArchiveAsync_PipelineSet_ReturnsTheSameDay()
    {
        // Arrange: the pipeline reports its producer, so the test sees that the client decoded through it.
        var producers = new List<Task>();
        using var httpClient = new HttpClient();
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now))
        {
            Pipeline = new ArchivePipelineSettings { BlockLength = 64, Depth = 2, Started = producers.Add },
        };
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        producers.ShouldHaveSingleItem().IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task OpenArchiveAsync_PipelineSetAndAWrongChecksum_ReturnsChecksumMismatchAndLeavesNoFile()
    {
        // Arrange: the pipeline reports its producer, so the test sees that the client decoded through it.
        var producers = new List<Task>();
        using var httpClient = new HttpClient();
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now))
        {
            Pipeline = new ArchivePipelineSettings { BlockLength = 64, Depth = 2, Started = producers.Add },
        };
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("checksum-wrong.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumMismatchError>(result);
        producers.ShouldHaveSingleItem().IsCompleted.ShouldBeTrue();
    }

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
}
