using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;

using SharpCompress.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// The pipelined pass (#487) beside the single stream: the helpers of ArchiveDecoderTest run every DecodeAsync test on both paths;
// these tests cover what only the pipeline has (its thread, blocks and depth) and the calls that don't go through those helpers.
public sealed partial class ArchiveDecoderTest
{
    private const int MiB = 1024 * 1024;

    private static ArchivePipelineSettings Pipeline(int blockLength = 64, int depth = 2, Action<Task>? started = null)
        => new() { BlockLength = blockLength, Depth = depth, Started = started };

    // The task of one decode's producer thread.
    private sealed class StartedProducer
    {
        internal Task? Started { get; private set; }

        internal void Capture(Task producer) => Started = producer;

        // The decode started its producer thread, and the thread has ended.
        internal void ShouldHaveEnded() => Started.ShouldNotBeNull().IsCompleted.ShouldBeTrue();
    }

    // The archive's bytes; its reads record the thread they ran on, and the read that starts at `failAt` runs `beforeFailing`, then fails
    // with `exception` (none: the read goes on). The
    // packed data of valid.7z and large-unsorted.7z is read from position 32 on (SharpCompress reads the whole entry in one call
    // from valid.7z and in 128 KiB steps from large-unsorted.7z), after the start header and the file list.
    private sealed class ProbeStream(byte[] bytes, long failAt = -1, Exception? exception = null, Action? beforeFailing = null) : MemoryStream(bytes)
    {
        private readonly List<(int Id, bool InThePool)> _threads = [];

        public IReadOnlyList<(int Id, bool InThePool)> Threads
        {
            get
            {
                lock (_threads)
                    return [.. _threads];
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Record();
            return base.Read(buffer, offset, count);
        }

#if NET
        public override int Read(Span<byte> buffer)
        {
            Record();
            return base.Read(buffer);
        }
#endif

        private void Record()
        {
            lock (_threads)
                _threads.Add((Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread));

            if (Position != failAt)
                return;

            beforeFailing?.Invoke();
            if (exception is not null)
                throw exception;
        }
    }

    [Theory]
    [InlineData("valid.7z")]
    [InlineData("checksum-first.7z")]
    public async Task DecodeAsync_Pipelined_DefaultBlocks_DecodesTheTestDay(string fixture)
    {
        // Arrange
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes(fixture));

        // Act
        var result = await DecodeOneAsync(archive, directory, DefaultPipeline);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Theory]
    [InlineData("valid.7z", 7, 1)]
    [InlineData("valid.7z", 7, 2)]
    [InlineData("valid.7z", 7, 8)]
    [InlineData("valid.7z", 4096, 1)]
    [InlineData("valid.7z", 4096, 2)]
    [InlineData("valid.7z", 4096, 8)]
    [InlineData("valid.7z", MiB, 1)]
    [InlineData("valid.7z", MiB, 8)]
    [InlineData("checksum-first.7z", 7, 1)]
    [InlineData("checksum-first.7z", 7, 8)]
    [InlineData("checksum-first.7z", 4096, 2)]
    [InlineData("checksum-first.7z", MiB, 8)]
    [InlineData("valid.7z", 1, 3)]
    public async Task DecodeAsync_Pipelined_BlockLengthAndDepth_WritesAByteIdenticalDayFile(string fixture, int blockLength, int depth)
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes(fixture);
        using var singleDirectory = new TempDirectory();
        using var singleArchive = new MemoryStream(bytes);
        var single = await DecodeOneAsync(singleArchive, singleDirectory, pipeline: null);
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(bytes);

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(blockLength, depth));

        // Assert
        await ShouldMatchAsync(single, singleDirectory, result, directory, fixture);
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_Archive_IsReadOnAThreadOfItsOwn()
    {
        // Arrange: the listing is read on the caller's flow, the packed data (the last reads) on the producer thread: not the caller's,
        // not a pool thread.
        var caller = Environment.CurrentManagedThreadId;
        var started = new StartedProducer();
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(started: started.Capture));

        // Assert: and the producer's task runs no continuation on its thread, so an await on it doesn't go on there.
        result.IsSuccess.ShouldBeTrue();
        var producer = archive.Threads[archive.Threads.Count - 1];
        producer.InThePool.ShouldBeFalse();
        producer.Id.ShouldNotBe(caller);
        started.Started.ShouldNotBeNull().CreationOptions.ShouldBe(TaskCreationOptions.LongRunning | TaskCreationOptions.RunContinuationsAsynchronously);
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_NoPipeline_ReadsOnTheCallersFlow()
    {
        // Arrange: the pipelined test above tells a pipelined decode from this by the thread of the reads.
        var caller = Environment.CurrentManagedThreadId;
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await DecodeOneAsync(archive, directory, pipeline: null);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        archive.Threads.ShouldNotBeEmpty();
        archive.Threads.ShouldAllBe(thread => thread.InThePool || thread.Id == caller);
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_Success_LeavesNoRunningThread()
    {
        // Arrange
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(started: producer.Capture));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        producer.ShouldHaveEnded();
    }

    [Theory]
    [InlineData("checksum-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError))]
    [InlineData("checksum-first-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError))]
    [InlineData("unsorted.7z", typeof(WhiteListFlatFileNotSortedError))]
    [InlineData("checksum-first-malformed.7z", typeof(WhiteListFlatFileChecksumInvalidError))]
    [InlineData("checksum-malformed.7z", typeof(WhiteListFlatFileChecksumInvalidError))]
    [InlineData("malformed-json.7z", typeof(SerializationError))]
    public async Task DecodeAsync_Pipelined_Failure_LeavesNoRunningThreadAndNoFile(string fixture, Type errorType)
    {
        // Arrange
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes(fixture));

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(started: producer.Capture));

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType(errorType);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_ErrorEarlyInALargeJson_ReturnsWithoutReadingTheRest()
    {
        // Arrange: the first two of 8,000 hashes are out of order; the producer stops depth × block bytes ahead of the decoder.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var archive = new CountingStream(ArchiveFixtures.Bytes("large-unsorted.7z"));
        var length = archive.Length;

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(started: producer.Capture));

        // Assert: the rest of the entry isn't decompressed when it is disposed.
        ShouldFailWith<WhiteListFlatFileNotSortedError>(result, directory).Index.ShouldBe(1);
        archive.BytesRead.ShouldBeLessThan(length / 2);
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_CancelledWhileDecompressing_ThrowsWithoutReadingTheRest()
    {
        // Arrange: as the single stream's test: the token is cancelled when SharpCompress starts on the packed data.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var archive = new CountingStream(ArchiveFixtures.Bytes("large-unsorted.7z"), source, cancelAt: 1_000);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(started: producer.Capture), source.Token));

        // Assert: the caller's cancellation, with the caller's token, as the single stream throws it.
        exception.ShouldBeAssignableTo<OperationCanceledException>().CancellationToken.ShouldBe(source.Token);
        directory.Files().ShouldBeEmpty();
        archive.BytesRead.ShouldBeLessThan(archive.Length / 2);
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_CancelledBeforeTheStart_ThrowsWithoutAFile()
    {
        // Arrange
        var producer = new StartedProducer();
        var cancelled = new CancellationToken(canceled: true);
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(started: producer.Capture), cancelled));

        // Assert: the caller's cancellation, and no producer thread started.
        exception.ShouldBeAssignableTo<OperationCanceledException>().CancellationToken.ShouldBe(cancelled);
        directory.Files().ShouldBeEmpty();
        producer.Started.ShouldBeNull();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_CancelledAfterTheHeaderWasRead_ThrowsWithoutStartingAThread()
    {
        // Arrange: the token is cancelled while the packed file list is read, the last read that watches the token (the start header,
        // the next header and the packed file list are read before); what follows (SharpCompress opening the archive and listing it)
        // doesn't, so only the pass itself can see the cancellation, before its thread starts.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var bytes = ArchiveFixtures.Bytes("valid.7z");
        var start = bytes.AsSpan(0, SevenZipStartHeader.Length);
        var nextHeaderSize = SevenZipStartHeader.NextHeaderSize(start);
        var packSize = SevenZipPackedHeader.Check(ArchiveFixtures.NextHeader(bytes), nextHeaderSize, SevenZipStartHeader.NextHeaderOffset(start)).PackSize;
        using var archive = new CountingStream(bytes, source, cancelAt: SevenZipStartHeader.Length + nextHeaderSize + packSize);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(started: producer.Capture), source.Token));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>().CancellationToken.ShouldBe(source.Token);
        directory.Files().ShouldBeEmpty();
        producer.Started.ShouldBeNull();
    }

    [Fact]
    [SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The test reads the status of the task DecodeAsync returns before awaiting it, and awaits it before the stream and the directory are disposed.")]
    public async Task DecodeAsync_Pipelined_CancelledWhileTheProducerIsInARead_WaitsForItWithoutResumingOnTheCallersContext()
    {
        // Arrange: the producer thread cancels the token inside its first read of the packed data and stays in that read until the
        // test lets it go. The consumer throws the cancellation at once and must then wait for the producer, so the call is still open
        // when it returns; the test lets the producer go after that, so the wait is on a producer that hasn't ended, with the caller's
        // context current when the call starts.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var held = new ManualResetEventSlim();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"), failAt: 32, beforeFailing: () =>
        {
            source.Cancel();
            held.Wait();
        });
        var context = new CountingSynchronizationContext();
        var previous = SynchronizationContext.Current;
        Task<OpenUrzednikResult<BinaryDayInfo>>? decode = null;

        // Act
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            decode = ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day, new DecoderSettings(),
                Pipeline(started: producer.Capture), source.Token);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var open = !decode.IsCompleted;
        held.Set();
        var exception = await Should.ThrowAsync<Exception>(decode);

        // Assert
        open.ShouldBeTrue();
        exception.ShouldBeAssignableTo<OperationCanceledException>().CancellationToken.ShouldBe(source.Token);
        context.Posts.ShouldBe(0);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_ProducerFailsAfterTheJsonFailed_ThrowsTheProducersException()
    {
        // Arrange: large-unsorted.7z fails on its second hash, in the first block. The day file's wrapper holds the consumer until the
        // producer is in its second read of the packed data (it needs it for the fourth 64 KiB block, and the pool of 8 blocks never
        // stops it before), which throws a type no catch names: the producer's task faults after the consumer had the JSON's error, and
        // the call throws the fault, not the error.
        var producer = new StartedProducer();
        var failure = new InvalidOperationException("a bug");
        using var directory = new TempDirectory();
        using var reached = new ManualResetEventSlim();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("large-unsorted.7z"), failAt: 32 + 131_072, exception: failure, beforeFailing: reached.Set);
        var settings = new DecoderSettings
        {
            WrapFile = file =>
            {
                reached.Wait();
                return file;
            },
        };

        // Act
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"),
            ArchiveFixtures.Day, settings, Pipeline(blockLength: 64 * 1024, depth: ArchivePipelineSettings.DefaultDepth, started: producer.Capture),
            TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(failure);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_CancelledAfterTheJson_ThrowsAndDeletesTheDay()
    {
        // Arrange: valid.7z has the JSON first; the token is cancelled when the decoded day file is closed, before the .sha512sum.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var settings = new DecoderSettings { WrapFile = file => new CancelOnDisposeStream(file, source) };

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            settings, Pipeline(started: producer.Capture), source.Token));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>().CancellationToken.ShouldBe(source.Token);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Theory]
    [InlineData(typeof(NullReferenceException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(IndexOutOfRangeException))]
    [InlineData(typeof(IOException))]
    public async Task DecodeAsync_Pipelined_OwnCodeThrows_PropagatesTheSameExceptionAfterTheThreadEnded(Type type)
    {
        // Arrange: the package's own code (here the day file) throwing a type SharpCompress throws on damage is a bug, not damage.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var thrown = (Exception)Activator.CreateInstance(type)!;
        var settings = new DecoderSettings { WrapFile = _ => throw thrown };

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            settings, Pipeline(started: producer.Capture), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(thrown);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_OutputFileExists_ThrowsAndKeepsIt()
    {
        // Arrange: a file the decoder didn't write.
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        await File.WriteAllTextAsync(directory.File("day.bin"), "someone else's", TestContext.Current.CancellationToken);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        await Should.ThrowAsync<IOException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(started: producer.Capture), TestContext.Current.CancellationToken));

        // Assert
        (await File.ReadAllTextAsync(directory.File("day.bin"), TestContext.Current.CancellationToken)).ShouldBe("someone else's");
        producer.ShouldHaveEnded();
    }

    [Theory]
    [InlineData("valid.7z", 32)]
    [InlineData("large-unsorted.7z", 32 + 131_072)]
    public async Task DecodeAsync_Pipelined_ArchiveStreamThrowsIOException_PropagatesTheSameException(string fixture, long failAt)
    {
        // Arrange: a read of the packed data fails, as a failing disk would: the first, or (large-unsorted.7z) the second.
        var producer = new StartedProducer();
        var failure = new IOException("the disk failed");
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes(fixture), failAt, failure);

        // Act
        var exception = await Should.ThrowAsync<IOException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(blockLength: MiB, started: producer.Capture), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(failure);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_ArchiveStreamThrowsAnotherException_PropagatesIt()
    {
        // Arrange: a type no catch clause names, as a bug of the package's own would be: the producer's task faults, and the call throws
        // it, not the JSON error that the cut-off data would be.
        var producer = new StartedProducer();
        var failure = new InvalidOperationException("a bug");
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"), failAt: 32, exception: failure);

        // Act
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"),
            ArchiveFixtures.Day, new DecoderSettings(), Pipeline(started: producer.Capture), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(failure);
        directory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Theory]
    [InlineData("valid.7z", 32)]
    [InlineData("large-unsorted.7z", 32 + 131_072)]
    public async Task DecodeAsync_Pipelined_ArchiveStreamThrowsOperationCanceledException_ThrowsAsTheSingleStreamDoes(string fixture, long failAt)
    {
        // Arrange: a read of the packed data throws a cancellation of the stream's own (the first, or the second of large-unsorted.7z,
        // inside the JSON); the caller didn't cancel. The single stream lets it through, and so must the pipeline, never as the cut
        // JSON's error.
        var bytes = ArchiveFixtures.Bytes(fixture);
        using var singleDirectory = new TempDirectory();
        using var singleArchive = new ProbeStream(bytes, failAt, new OperationCanceledException("the stream's own"));
        var single = await Should.ThrowAsync<OperationCanceledException>(() => DecodeOneAsync(singleArchive, singleDirectory, pipeline: null));
        var producer = new StartedProducer();
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(bytes, failAt, new OperationCanceledException("the stream's own"));

        // Act
        var exception = await Should.ThrowAsync<OperationCanceledException>(() => DecodeOneAsync(archive, directory,
            Pipeline(blockLength: MiB, started: producer.Capture)));

        // Assert: the exception the single stream throws (its type and token), and no file on either.
        exception.GetType().ShouldBe(single.GetType());
        exception.CancellationToken.ShouldBe(single.CancellationToken);
        directory.Files().ShouldBeEmpty();
        singleDirectory.Files().ShouldBeEmpty();
        producer.ShouldHaveEnded();
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_NoPipelineAndAnotherException_PropagatesIt()
    {
        // Arrange: the same, on the single stream, which the pipelined decode matches.
        var failure = new InvalidOperationException("a bug");
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"), failAt: 32, exception: failure);

        // Act
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"),
            ArchiveFixtures.Day, new DecoderSettings(), pipeline: null, TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(failure);
        directory.Files().ShouldBeEmpty();
    }

    // The day file of a decode, counting the bytes written to it.
    private sealed class WriteCountingStream(Stream inner) : Stream
    {
        public long Written { get; private set; }

        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count)
        {
            Written += count;
            inner.Write(buffer, offset, count);
        }

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The wrapper owns the stream passed to its constructor.")]
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();

            base.Dispose(disposing);
        }
    }

    [Fact]
    public async Task DecodeAsync_Pipelined_DamagedChecksumEntry_ReturnsTheArchiveErrorAfterTheJsonWasDecoded()
    {
        // Arrange: a bit of valid.7z's packed .sha512sum entry (after the JSON) flipped: LZMA decodes the whole JSON, whose CRC matches,
        // and LZMA's own data check fails when the producer reads the .sha512sum, after the consumer has the JSON's end. The failure is
        // the call's result, and the day file the decoder wrote isn't kept. A clean run shows how many bytes the decoder writes for the
        // whole JSON. (Byte 1595, which 0.50.12 took, reaches the JSON's last bytes: SharpCompress 0.51.0's CRC check fails the JSON.)
        var cleanWrites = 0L;
        using (var cleanDirectory = new TempDirectory())
        using (var clean = new MemoryStream(ArchiveFixtures.Bytes("valid.7z")))
        {
            var cleanResult = await ArchiveDecoder.DecodeAsync(clean, cleanDirectory.File("day.bin"), ArchiveFixtures.Day,
                new DecoderSettings { WrapFile = file => new ClosedFileStream(file, written => cleanWrites = written) }, Pipeline(),
                TestContext.Current.CancellationToken);
            cleanResult.IsSuccess.ShouldBeTrue();
        }

        var bytes = ArchiveFixtures.Bytes("valid.7z");
        bytes[1596] ^= 0x01;
        var producer = new StartedProducer();
        var writes = 0L;
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(bytes);

        // Act
        var result = await ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings { WrapFile = file => new ClosedFileStream(file, written => writes = written) }, Pipeline(started: producer.Capture),
            TestContext.Current.CancellationToken);

        // Assert
        ShouldFailToRead(result, directory, UnreadableMessage).Exception.ShouldBeAssignableTo<SharpCompressException>();
        writes.ShouldBe(cleanWrites);
        cleanWrites.ShouldBeGreaterThan(0);
        producer.ShouldHaveEnded();
    }

    // A day file wrapper that reports its bytes written when it is closed.
    private sealed class ClosedFileStream(Stream file, Action<long> closed) : Stream
    {
        private readonly WriteCountingStream _counting = new(file);

        public override bool CanRead => _counting.CanRead;

        public override bool CanSeek => _counting.CanSeek;

        public override bool CanWrite => _counting.CanWrite;

        public override long Length => _counting.Length;

        public override long Position
        {
            get => _counting.Position;
            set => _counting.Position = value;
        }

        public override void Flush() => _counting.Flush();

        public override int Read(byte[] buffer, int offset, int count) => _counting.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => _counting.Seek(offset, origin);

        public override void SetLength(long value) => _counting.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => _counting.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _counting.Dispose();
                closed(_counting.Written);
            }

            base.Dispose(disposing);
        }
    }
}
