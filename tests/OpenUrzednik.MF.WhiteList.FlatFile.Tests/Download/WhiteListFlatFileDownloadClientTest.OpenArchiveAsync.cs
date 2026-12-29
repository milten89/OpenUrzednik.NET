using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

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
    [InlineData("checksum-missing.7z", typeof(WhiteListFlatFileChecksumMissingError))]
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
}
