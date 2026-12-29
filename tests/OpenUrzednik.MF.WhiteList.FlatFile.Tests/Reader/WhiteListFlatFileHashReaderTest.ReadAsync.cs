using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Reader;

public sealed partial class WhiteListFlatFileHashReaderTest
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 7)]
    [InlineData(10, 1000)]
    [InlineData(64, 13)]
    public async Task ReadAsync_AnyBatchAndChunk_ReturnsTheListInOrderAndNotPastIt(int batch, int chunk)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 10);
        using var stream = new TrickleStream(file, chunk);
        using var reader = Reader(stream, 10);

        // Act
        var read = await ReadAllAsync(reader, batch);

        // Assert
        read.ShouldBe(hashes);
        reader.Position.ShouldBe(10);
        stream.Position.ShouldBe(Offset + (10 * 64));
    }

    [Fact]
    public async Task ReadAsync_BatchLargerThanTheRest_ReturnsOnlyTheRest()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 5);
        using var stream = new TrickleStream(file, 1000);
        using var reader = Reader(stream, 5, startIndex: 2);
        var buffer = new WhiteListFlatFileHash[8];

        // Act
        var first = await reader.ReadAsync(buffer, TestContext.Current.CancellationToken);
        var second = await reader.ReadAsync(buffer, TestContext.Current.CancellationToken);

        // Assert
        first.ShouldBe(3);
        buffer[0].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[2]));
        buffer[2].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[4]));
        buffer[3].ShouldBe(default);
        second.ShouldBe(0);
        reader.Position.ShouldBe(5);
        stream.Position.ShouldBe(Offset + (5 * 64));
    }

    [Fact]
    public async Task ReadAsync_Batches_MovesThePositionByWhatItReturns()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 7);
        using var stream = new TrickleStream(file, 5);
        using var reader = Reader(stream, 7, startIndex: 1, bufferLength: 192);
        var buffer = new WhiteListFlatFileHash[2];

        // Act
        var read = await reader.ReadAsync(buffer, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(2);
        reader.Position.ShouldBe(3);
        buffer[1].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[2]));
    }

    [Fact]
    public async Task ReadAsync_AtTheEnd_ReturnsZeroWithoutOpeningTheFile()
    {
        // Arrange
        var opened = false;
        using var reader = new WhiteListFlatFileHashReader(() =>
        {
            opened = true;
            return new MemoryStream();
        }, Offset, 4, 4, 128);

        // Act
        var read = await reader.ReadAsync(new WhiteListFlatFileHash[3], TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(0);
        opened.ShouldBeFalse();
        reader.Position.ShouldBe(4);
    }

    [Fact]
    public async Task ReadAsync_EmptyBuffer_ReturnsZeroWithoutOpeningTheFile()
    {
        // Arrange
        var opened = false;
        using var reader = new WhiteListFlatFileHashReader(() =>
        {
            opened = true;
            return new MemoryStream();
        }, Offset, 4, 0, 128);

        // Act
        var read = await reader.ReadAsync(Memory<WhiteListFlatFileHash>.Empty, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(0);
        opened.ShouldBeFalse();
    }

    [Fact]
    public async Task ReadAsync_FileEndsInsideTheList_ThrowsAndKeepsThePosition()
    {
        // Arrange: the list declares 6 hashes, the stream ends after 4.5 of them.
        var faker = new Faker().WithConstantSeed();
        var (_, file) = List(faker, 6);
        using var stream = new TrickleStream(file, 1000, endAt: Offset + (4 * 64) + 32);
        using var reader = Reader(stream, 6);
        var buffer = new WhiteListFlatFileHash[3];
        await reader.ReadAsync(buffer, TestContext.Current.CancellationToken);

        // Act & Assert
        await Should.ThrowAsync<EndOfStreamException>(async () => await reader.ReadAsync(buffer, TestContext.Current.CancellationToken));
        reader.Position.ShouldBe(3);
    }

    [Fact]
    public async Task ReadAsync_IOExceptionMidBatch_LeavesThePositionForANewReader()
    {
        // Arrange: the second read takes hashes 2 and 3 into its buffer, then the disk fails before hash 4.
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 6);
        var failure = new IOException("Disk failed.");
        using var stream = new TrickleStream(file, 1000, failure: failure, failAt: Offset + (4 * 64));
        using var reader = Reader(stream, 6);
        await reader.ReadAsync(new WhiteListFlatFileHash[2], TestContext.Current.CancellationToken);

        // Act
        await Should.ThrowAsync<IOException>(async () => await reader.ReadAsync(new WhiteListFlatFileHash[3], TestContext.Current.CancellationToken));
        using var resumedStream = new TrickleStream(file, 1000);
        using var resumed = Reader(resumedStream, 6, startIndex: reader.Position);

        // Assert
        reader.Position.ShouldBe(2);
        (await ReadAllAsync(resumed, 10)).ShouldBe(hashes.Skip(2).ToList());
    }

    [Fact]
    public async Task ReadAsync_AfterAFailure_OpensTheFileAgainAtThePosition()
    {
        // Arrange: the first stream fails before hash 4, after the reader buffered hashes 2 and 3; the second one works.
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 6);
        var streams = new List<TrickleStream>
        {
            new(file, 1000, failure: new IOException("Disk failed."), failAt: Offset + (4 * 64)),
            new(file, 1000),
        };
        var opened = 0;
        using var reader = new WhiteListFlatFileHashReader(() => streams[opened++], Offset, 6, 0, 128);
        await reader.ReadAsync(new WhiteListFlatFileHash[2], TestContext.Current.CancellationToken);
        await Should.ThrowAsync<IOException>(async () => await reader.ReadAsync(new WhiteListFlatFileHash[3], TestContext.Current.CancellationToken));

        // Act
        var rest = await ReadAllAsync(reader, 10);

        // Assert
        rest.ShouldBe(hashes.Skip(2).ToList());
        opened.ShouldBe(2);
        streams[0].Disposed.ShouldBeTrue();
        reader.Position.ShouldBe(6);
    }

    [Fact]
    public async Task ReadAsync_SuccessiveReads_OpenTheFileOnce()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 6);
        var opened = 0;
        using var reader = new WhiteListFlatFileHashReader(() =>
        {
            opened++;
            return new TrickleStream(file, 1000);
        }, Offset, 6, 0, 128);

        // Act
        var read = await ReadAllAsync(reader, 1);

        // Assert
        read.ShouldBe(hashes);
        opened.ShouldBe(1);
    }

    [Fact]
    public async Task ReadAsync_ReadFails_PropagatesTheIOException()
    {
        // Arrange
        var failure = new IOException("Disk failed.");
        using var stream = new TrickleStream(new byte[1000], 1000, failure: failure);
        using var reader = Reader(stream, 3);

        // Act & Assert
        (await Should.ThrowAsync<IOException>(async () => await reader.ReadAsync(new WhiteListFlatFileHash[1], TestContext.Current.CancellationToken)))
            .ShouldBeSameAs(failure);
        reader.Position.ShouldBe(0);
    }

    [Fact]
    public async Task ReadAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (_, file) = List(faker, 2);
        using var stream = new TrickleStream(file, 1000);
        using var reader = Reader(stream, 2);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await reader.ReadAsync(new WhiteListFlatFileHash[1], cancellation.Token));
        reader.Position.ShouldBe(0);
    }

    [SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "The call throws before it returns a ValueTask: there is nothing to await.")]
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public async Task ReadAsync_Disposed_ThrowsObjectDisposedException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var (_, file) = List(faker, 2);
        using var stream = new TrickleStream(file, 1000);
        using var reader = Reader(stream, 2);
        await reader.ReadAsync(new WhiteListFlatFileHash[1], TestContext.Current.CancellationToken);

        // Act
        reader.Dispose();

        // Assert
        stream.Disposed.ShouldBeTrue();
        Should.Throw<ObjectDisposedException>(() => reader.ReadAsync(new WhiteListFlatFileHash[1], TestContext.Current.CancellationToken));
    }

    [SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "The call throws before it returns a ValueTask: there is nothing to await.")]
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public void ReadAsync_DisposedBeforeAnyRead_ThrowsObjectDisposedException()
    {
        // Arrange
        using var stream = new TrickleStream([], 1);
        using var reader = Reader(stream, 2);
        reader.Dispose();
        reader.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => reader.ReadAsync(Memory<WhiteListFlatFileHash>.Empty, TestContext.Current.CancellationToken))
            .ObjectName.ShouldBe(typeof(WhiteListFlatFileHashReader).FullName);
    }

    [Fact]
    public async Task ReadAsync_FileOfAPath_IsSharedWithOtherReadersAndDeletes()
    {
        // Arrange: the day's file stays open while the store's other readers read it and its retiring day deletes it
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 4);
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        await File.WriteAllBytesAsync(path, file, TestContext.Current.CancellationToken);
        using var reader = new WhiteListFlatFileHashReader(path, Offset, 4, 0);
        var first = new WhiteListFlatFileHash[1];
        await reader.ReadAsync(first, TestContext.Current.CancellationToken);

        // Act
        using var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        File.Delete(path);
        var rest = new WhiteListFlatFileHash[3];
        var read = await reader.ReadAsync(rest, TestContext.Current.CancellationToken);

        // Assert
        first[0].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[0]));
        read.ShouldBe(3);
        rest[2].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[3]));
    }
}
