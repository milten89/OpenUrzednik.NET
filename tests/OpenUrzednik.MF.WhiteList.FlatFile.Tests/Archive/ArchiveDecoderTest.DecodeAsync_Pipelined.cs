using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using SharpCompress.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// The pipelined pass (#487) beside the single stream: the helpers of ArchiveDecoderTest run every DecodeAsync test on all three paths;
// these tests cover what only the pipeline has (its threads, blocks and depth) and the calls that don't go through those helpers.
public sealed partial class ArchiveDecoderTest
{
    private const int MiB = 1024 * 1024;

    private static ArchivePipelineSettings Pipeline(bool hashOnThread, int blockLength = 64, int depth = 2, Action<Task, Task?>? started = null)
        => new()
        {
            BlockLength = blockLength,
            Depth = depth,
            Sha512 = hashOnThread ? Sha512Placement.Thread : Sha512Placement.Inline,
            Started = started,
        };

    // The tasks of one decode's threads.
    private sealed class Threads
    {
        internal Task? Producer { get; private set; }

        internal Task? Hasher { get; private set; }

        internal void Capture(Task producer, Task? hasher)
        {
            Producer = producer;
            Hasher = hasher;
        }

        // Every thread the decode started has ended; the second exists only when the SHA-512 runs on a thread.
        internal void ShouldHaveEnded(bool hashOnThread)
        {
            Producer.ShouldNotBeNull().IsCompleted.ShouldBeTrue();
            if (hashOnThread)
                Hasher.ShouldNotBeNull().IsCompleted.ShouldBeTrue();
            else
                Hasher.ShouldBeNull();
        }
    }

    // The archive's bytes; its reads record the thread they ran on, and the read that starts at `failAt` fails with `exception`. The
    // packed data of valid.7z and large-unsorted.7z is read from position 32 on (SharpCompress reads the whole entry in one call
    // from valid.7z and in 128 KiB steps from large-unsorted.7z), after the start header and the file list.
    private sealed class ProbeStream(byte[] bytes, long failAt = -1, Exception? exception = null) : MemoryStream(bytes)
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

            if (Position == failAt)
                throw exception!;
        }
    }

    [Theory]
    [InlineData("valid.7z", false)]
    [InlineData("valid.7z", true)]
    [InlineData("checksum-first.7z", false)]
    [InlineData("checksum-first.7z", true)]
    public async Task DecodeAsync_Pipelined_DefaultBlocks_DecodesTheTestDay(string fixture, bool hashOnThread)
    {
        // Arrange
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes(fixture));

        // Act
        var result = await DecodeOneAsync(archive, directory, new ArchivePipelineSettings
        {
            Sha512 = hashOnThread ? Sha512Placement.Thread : Sha512Placement.Inline,
        });

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Theory]
    [InlineData("valid.7z", 7, 1, false)]
    [InlineData("valid.7z", 7, 2, true)]
    [InlineData("valid.7z", 7, 8, false)]
    [InlineData("valid.7z", 4096, 1, true)]
    [InlineData("valid.7z", 4096, 2, false)]
    [InlineData("valid.7z", 4096, 8, true)]
    [InlineData("valid.7z", MiB, 1, false)]
    [InlineData("valid.7z", MiB, 8, true)]
    [InlineData("checksum-first.7z", 7, 1, true)]
    [InlineData("checksum-first.7z", 7, 8, false)]
    [InlineData("checksum-first.7z", 4096, 2, true)]
    [InlineData("checksum-first.7z", MiB, 8, false)]
    [InlineData("valid.7z", 1, 3, false)]
    [InlineData("valid.7z", 1, 3, true)]
    public async Task DecodeAsync_Pipelined_BlockLengthAndDepth_WritesAByteIdenticalDayFile(string fixture, int blockLength, int depth, bool hashOnThread)
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes(fixture);
        using var singleDirectory = new TempDirectory();
        using var singleArchive = new MemoryStream(bytes);
        var single = await DecodeOneAsync(singleArchive, singleDirectory, pipeline: null);
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(bytes);

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(hashOnThread, blockLength, depth));

        // Assert
        await ShouldMatchAsync(single, singleDirectory, result, directory, fixture);
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_Archive_IsReadOnAThreadOfItsOwn(bool hashOnThread)
    {
        // Arrange: the listing is read on the caller's flow, the packed data (the last reads) on the producer thread: not the caller's,
        // not a pool thread.
        var caller = Environment.CurrentManagedThreadId;
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(hashOnThread));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var producer = archive.Threads[archive.Threads.Count - 1];
        producer.InThePool.ShouldBeFalse();
        producer.Id.ShouldNotBe(caller);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_Sha512Placement_StartsAHashThreadOnlyForTheThread(bool hashOnThread)
    {
        // Arrange
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(hashOnThread, started: threads.Capture));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData("checksum-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError), false)]
    [InlineData("checksum-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError), true)]
    [InlineData("checksum-first-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError), true)]
    [InlineData("unsorted.7z", typeof(WhiteListFlatFileNotSortedError), false)]
    [InlineData("unsorted.7z", typeof(WhiteListFlatFileNotSortedError), true)]
    [InlineData("checksum-first-malformed.7z", typeof(WhiteListFlatFileChecksumInvalidError), false)]
    [InlineData("checksum-first-malformed.7z", typeof(WhiteListFlatFileChecksumInvalidError), true)]
    [InlineData("checksum-malformed.7z", typeof(WhiteListFlatFileChecksumInvalidError), true)]
    [InlineData("malformed-json.7z", typeof(SerializationError), false)]
    [InlineData("malformed-json.7z", typeof(SerializationError), true)]
    public async Task DecodeAsync_Pipelined_Failure_LeavesNoRunningThreadAndNoFile(string fixture, Type errorType, bool hashOnThread)
    {
        // Arrange
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes(fixture));

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(hashOnThread, started: threads.Capture));

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType(errorType);
        directory.Files().ShouldBeEmpty();
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_ErrorEarlyInALargeJson_ReturnsWithoutReadingTheRest(bool hashOnThread)
    {
        // Arrange: the first two of 8,000 hashes are out of order; the producer stops depth × block bytes ahead of the decoder.
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var archive = new CountingStream(ArchiveFixtures.Bytes("large-unsorted.7z"));
        var length = archive.Length;

        // Act
        var result = await DecodeOneAsync(archive, directory, Pipeline(hashOnThread, started: threads.Capture));

        // Assert: the rest of the entry isn't decompressed when it is disposed.
        ShouldFailWith<WhiteListFlatFileNotSortedError>(result, directory).Index.ShouldBe(1);
        archive.BytesRead.ShouldBeLessThan(length / 2);
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_CancelledWhileDecompressing_ThrowsWithoutReadingTheRest(bool hashOnThread)
    {
        // Arrange: as the single stream's test: the token is cancelled when SharpCompress starts on the packed data.
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var archive = new CountingStream(ArchiveFixtures.Bytes("large-unsorted.7z"), source, cancelAt: 1_000);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(hashOnThread, started: threads.Capture), source.Token));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        directory.Files().ShouldBeEmpty();
        archive.BytesRead.ShouldBeLessThan(archive.Length / 2);
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_CancelledBeforeTheStart_ThrowsWithoutAFile(bool hashOnThread)
    {
        // Arrange
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(hashOnThread, started: threads.Capture), new CancellationToken(canceled: true)));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        directory.Files().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_CancelledAfterTheJson_ThrowsAndDeletesTheDay(bool hashOnThread)
    {
        // Arrange: valid.7z has the JSON first; the token is cancelled when the decoded day file is closed, before the .sha512sum.
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var settings = new DecoderSettings { WrapFile = file => new CancelOnDisposeStream(file, source) };

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            settings, Pipeline(hashOnThread, started: threads.Capture), source.Token));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        directory.Files().ShouldBeEmpty();
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData(typeof(NullReferenceException), false)]
    [InlineData(typeof(NotSupportedException), true)]
    [InlineData(typeof(IndexOutOfRangeException), false)]
    [InlineData(typeof(IOException), true)]
    public async Task DecodeAsync_Pipelined_OwnCodeThrows_PropagatesTheSameExceptionAfterTheThreadsEnded(Type type, bool hashOnThread)
    {
        // Arrange: the package's own code (here the day file) throwing a type SharpCompress throws on damage is a bug, not damage.
        var threads = new Threads();
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var thrown = (Exception)Activator.CreateInstance(type)!;
        var settings = new DecoderSettings { WrapFile = _ => throw thrown };

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            settings, Pipeline(hashOnThread, started: threads.Capture), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(thrown);
        directory.Files().ShouldBeEmpty();
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_OutputFileExists_ThrowsAndKeepsIt(bool hashOnThread)
    {
        // Arrange: a file the decoder didn't write.
        var threads = new Threads();
        using var directory = new TempDirectory();
        await File.WriteAllTextAsync(directory.File("day.bin"), "someone else's", TestContext.Current.CancellationToken);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        await Should.ThrowAsync<IOException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(hashOnThread, started: threads.Capture), TestContext.Current.CancellationToken));

        // Assert
        (await File.ReadAllTextAsync(directory.File("day.bin"), TestContext.Current.CancellationToken)).ShouldBe("someone else's");
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData("valid.7z", 32, false)]
    [InlineData("valid.7z", 32, true)]
    [InlineData("large-unsorted.7z", 32 + 131_072, false)]
    [InlineData("large-unsorted.7z", 32 + 131_072, true)]
    public async Task DecodeAsync_Pipelined_ArchiveStreamThrowsIOException_PropagatesTheSameException(string fixture, long failAt, bool hashOnThread)
    {
        // Arrange: a read of the packed data fails, as a failing disk would: the first, or (large-unsorted.7z) the second.
        var threads = new Threads();
        var failure = new IOException("the disk failed");
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes(fixture), failAt, failure);

        // Act
        var exception = await Should.ThrowAsync<IOException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings(), Pipeline(hashOnThread, blockLength: MiB, started: threads.Capture), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(failure);
        directory.Files().ShouldBeEmpty();
        threads.ShouldHaveEnded(hashOnThread);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_ArchiveStreamThrowsAnotherException_PropagatesIt(bool hashOnThread)
    {
        // Arrange: a type no catch clause names, as a bug of the package's own would be: the producer's task faults, and the call throws
        // it, not the JSON error that the cut-off data would be.
        var threads = new Threads();
        var failure = new InvalidOperationException("a bug");
        using var directory = new TempDirectory();
        using var archive = new ProbeStream(ArchiveFixtures.Bytes("valid.7z"), failAt: 32, exception: failure);

        // Act
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"),
            ArchiveFixtures.Day, new DecoderSettings(), Pipeline(hashOnThread, started: threads.Capture), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(failure);
        directory.Files().ShouldBeEmpty();
        threads.ShouldHaveEnded(hashOnThread);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Pipelined_DamagedChecksumEntry_ReturnsTheArchiveErrorAfterTheJsonWasDecoded(bool hashOnThread)
    {
        // Arrange: a bit of valid.7z's packed .sha512sum entry (after the JSON) flipped: LZMA decodes the whole JSON, and the entry's own
        // CRC fails when the producer reads it, after the consumers have the JSON's end. The failure is the call's result, and the day
        // file the decoder wrote isn't kept. A clean run shows how many bytes the decoder writes for the whole JSON.
        var cleanWrites = 0L;
        using (var cleanDirectory = new TempDirectory())
        using (var clean = new MemoryStream(ArchiveFixtures.Bytes("valid.7z")))
        {
            var cleanResult = await ArchiveDecoder.DecodeAsync(clean, cleanDirectory.File("day.bin"), ArchiveFixtures.Day,
                new DecoderSettings { WrapFile = file => new ClosedFileStream(file, written => cleanWrites = written) }, Pipeline(hashOnThread),
                TestContext.Current.CancellationToken);
            cleanResult.IsSuccess.ShouldBeTrue();
        }

        var bytes = ArchiveFixtures.Bytes("valid.7z");
        bytes[1595] ^= 0x01;
        var threads = new Threads();
        var writes = 0L;
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(bytes);

        // Act
        var result = await ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            new DecoderSettings { WrapFile = file => new ClosedFileStream(file, written => writes = written) }, Pipeline(hashOnThread, started: threads.Capture),
            TestContext.Current.CancellationToken);

        // Assert
        ShouldFailToRead(result, directory, UnreadableMessage).Exception.ShouldBeAssignableTo<SharpCompressException>();
        writes.ShouldBe(cleanWrites);
        cleanWrites.ShouldBeGreaterThan(0);
        threads.ShouldHaveEnded(hashOnThread);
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
