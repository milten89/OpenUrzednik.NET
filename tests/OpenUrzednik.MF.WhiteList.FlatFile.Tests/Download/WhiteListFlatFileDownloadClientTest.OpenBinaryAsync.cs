using System.Diagnostics.CodeAnalysis;
using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public async Task OpenBinaryAsync_ValidFile_ReturnsTheDayAndLeavesTheStreamOpen()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream(await BinaryFileAsync());

        // Act
        var result = await sut.OpenBinaryAsync(Day.AddHours(7), file, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        file.CanRead.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, null, 2)]
    [InlineData(WhiteListFlatFileProfile.Balanced, null, 2)]
    [InlineData(WhiteListFlatFileProfile.Speed, null, 2)]
    [InlineData(WhiteListFlatFileProfile.Memory, null, 1)]
    [InlineData(WhiteListFlatFileProfile.Memory, true, 2)]
    [InlineData(WhiteListFlatFileProfile.Balanced, false, 1)]
    public async Task OpenBinaryAsync_ValidFile_ChecksItOnTheThreadsTheProfileSets(WhiteListFlatFileProfile? profile, bool? secondThread, int readBuffers)
    {
        // Arrange: a second thread checks one chunk while the next is read, so the validator reads into two buffers, else into one.
        var options = new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, ValidatorSecondThread = secondThread };
        if (profile is { } set)
            options.Profile = set;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        var buffers = new List<byte[]>();
        var sut = new WhiteListFlatFileDownloadClient(httpClient, options, new FakeTimeProvider(Now))
        {
            WrapWorkFile = file => new ReadBufferSpyStream(file, BinaryDayFormat.IndexLength, buffers),
        };
        using var binary = new MemoryStream(await BinaryFileAsync());

        // Act
        var result = await sut.OpenBinaryAsync(Day, binary, TestContext.Current.CancellationToken);

        // Assert: a profile's default is one thread on a machine with fewer than 3 logical processors.
        var onOneThread = secondThread is null && Environment.ProcessorCount < ProfileDefaults.MinProcessorsForValidatorSecondThread;
        ShouldBeTheTestDay(result);
        buffers.Count.ShouldBe(onOneThread ? 1 : readBuffers);
    }

    [Fact]
    public async Task OpenBinaryAsync_ValidFile_FlushesTheWholeCopyToTheDisk()
    {
        // Arrange
        var bytes = await BinaryFileAsync();
        var created = new List<FlushRecordingFileStream>();
        var sut = CreateSut((path, options) =>
        {
            var work = new FlushRecordingFileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileOptions.Asynchronous | options);
            created.Add(work);
            return work;
        });
        using var file = new MemoryStream(bytes);

        // Act
        using var day = (await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken)).Value;

        // Assert: the working file went to the disk once it held the whole copy.
        long length = bytes.Length;
        created.ShouldHaveSingleItem().Flushes.ShouldContain((true, length, length));
        day.CurrentPath.ShouldBe(created[0].Name);
    }

    [Fact]
    public async Task OpenBinaryAsync_FileOverTheLimit_ReturnsSerializationError()
    {
        // Arrange
        var bytes = await BinaryFileAsync();
        var sut = CreateSut(maxBinaryLength: bytes.Length - 1);
        using var file = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<SerializationError>(result).Message.ShouldBe("The flat file's binary day file is longer than the limit.");
    }

    [Fact]
    public async Task OpenBinaryAsync_FileAtTheLimit_ReturnsTheDay()
    {
        // Arrange
        var bytes = await BinaryFileAsync();
        var sut = CreateSut(maxBinaryLength: bytes.Length);
        using var file = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
    }

    [Fact]
    public async Task OpenBinaryAsync_EmptyFile_IsNotOverTheLimitAndFailsTheCheck()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream();

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileHeaderInvalidError>(result);
    }

    [Fact]
    public async Task OpenBinaryAsync_StreamNotAtItsStart_ReadsFromItsPosition()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream([9, 9, .. await BinaryFileAsync()]) { Position = 2 };

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
    }

    [Fact]
    public async Task OpenBinaryAsync_FileOfAnotherDay_ReturnsDateMismatchAndDeletesTheCopy()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream(await BinaryFileAsync());

        // Act
        var result = await sut.OpenBinaryAsync(Day.AddDays(-1), file, TestContext.Current.CancellationToken);

        // Assert
        var error = ShouldFailWith<WhiteListFlatFileDateMismatchError>(result);
        error.ExpectedDate.ShouldBe(Day.AddDays(-1));
        error.ActualDate.ShouldBe(Day);
    }

    [Fact]
    public async Task OpenBinaryAsync_DamagedListBlock_ReturnsBlockDamagedAndDeletesTheCopy()
    {
        // Arrange: OpenDamagedBinaryAsync takes the same file (#553); the public method never does.
        var sut = CreateSut();
        var bytes = await BinaryFileAsync();
        bytes[BinaryDayFormat.ActiveListOffset + 100] ^= 0x01;
        using var file = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileBlockDamagedError>(result).Offset.ShouldBe(BinaryDayFormat.ActiveListOffset);
    }

    [Fact]
    public async Task OpenBinaryAsync_TruncatedFile_ReturnsCountMismatchAndDeletesTheCopy()
    {
        // Arrange
        var sut = CreateSut();
        var bytes = await BinaryFileAsync();
        using var file = new MemoryStream(bytes, 0, bytes.Length - 1);

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileCountMismatchError>(result).ActualLength.ShouldBe(bytes.Length - 1);
    }

    [Fact]
    public async Task OpenBinaryAsync_NotABinaryDayFile_ReturnsHeaderInvalidAndDeletesTheCopy()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileHeaderInvalidError>(result);
    }

    [Fact]
    public async Task OpenBinaryAsync_Cancelled_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream(await BinaryFileAsync());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenBinaryAsync(Day, file, cts.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenBinaryAsync_CancelledWhileChecking_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        using var file = new CancellingStream(await BinaryFileAsync(), cts);

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenBinaryAsync(Day, file, cts.Token));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenBinaryAsync_StreamFails_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        using var file = new FailingStream();
        await Should.ThrowAsync<IOException>(() => sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken));

        // Assert
        _directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public void OpenBinaryAsync_NullFile_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = sut.OpenBinaryAsync(Day, null!, TestContext.Current.CancellationToken); }).ParamName.ShouldBe("file");
    }

    [SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The call throws on its argument check, before it starts a task.")]
    [Fact]
    public void OpenBinaryAsync_UnreadableFile_ThrowsArgumentException()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new WriteOnlyStream();

        // Act & Assert
        Should.Throw<ArgumentException>(() => { _ = sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken); }).ParamName.ShouldBe("file");
    }
}
