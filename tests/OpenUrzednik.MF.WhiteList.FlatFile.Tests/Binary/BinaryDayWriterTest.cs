using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public class BinaryDayWriterTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The explicit Dispose is the step the test checks.")]
    public async Task Dispose_NotCompleted_DeletesTheFileAndTheSideFile()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 2).SelectMany(h => h).ToArray();
        using var directory = new TempDirectory();
        using var writer = new BinaryDayWriter(directory.File("day.bin"), static stream => stream);
        writer.BeginExempt();
        await writer.WriteAsync(hashes, 0, hashes.Length, TestContext.Current.CancellationToken);
        directory.Files().Length.ShouldBe(2);

        // Act
        writer.Dispose();

        // Assert
        directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task CompleteAsync_ExemptWrittenFirst_CopiesItAfterTheActiveListAndDeletesTheSideFile()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 3);
        var exempt = SortedHashes(faker, 2);
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");

        // Act
        using (var writer = new BinaryDayWriter(path, static stream => stream))
        {
            writer.BeginExempt();
            await writer.WriteAsync(exempt.SelectMany(h => h).ToArray(), 0, 128, TestContext.Current.CancellationToken);
            writer.BeginActive();
            await writer.WriteAsync(active.SelectMany(h => h).ToArray(), 0, 192, TestContext.Current.CancellationToken);
            await writer.CompleteAsync(SampleDay, 7, [Mask], TestContext.Current.CancellationToken);
        }

        // Assert
        directory.Files().ShouldBe([path]);
        var file = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        file.AsSpan(4096, 192).ToArray().ShouldBe(active.SelectMany(h => h).ToArray());
        file.AsSpan(4096 + 192, 128).ToArray().ShouldBe(exempt.SelectMany(h => h).ToArray());
        using var stream = new MemoryStream(file);
        var validated = await BinaryDayValidator.ValidateAsync(stream, SampleDay, TestContext.Current.CancellationToken);
        validated.IsSuccess.ShouldBeTrue();
        validated.Value.TransformationCount.ShouldBe(7);
    }

    [Fact]
    public async Task CompleteAsync_Completed_FlushesTheWholeFileToTheDiskAfterTheHeader()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 2).SelectMany(h => h).ToArray();
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        var created = new List<FlushRecordingFileStream>();
        using var writer = new BinaryDayWriter(path, static stream => stream, newPath =>
        {
            var file = new FlushRecordingFileStream(newPath, FileMode.CreateNew, options: FileOptions.Asynchronous);
            created.Add(file);
            return file;
        });
        writer.BeginActive();
        await writer.WriteAsync(hashes, 0, hashes.Length, TestContext.Current.CancellationToken);
        writer.BeginExempt();

        // Act
        await writer.CompleteAsync(SampleDay, 1, [Mask], TestContext.Current.CancellationToken);

        // Assert: one flush to the disk, after the header (written last, at the start) and with the whole file written.
        var length = new BinaryDayLayout(2, 0, 1).FileLength;
        created.ShouldHaveSingleItem().Flushes.ShouldBe([(true, BinaryDayFormat.HeaderLength, length)]);
    }

    [Fact]
    public async Task WriteAsync_UnsortedHashes_MarksTheListUnsorted()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var writer = new BinaryDayWriter(directory.File("day.bin"), static stream => stream);
        writer.BeginActive();
        byte[] hashes = [.. HashOf((0, 2)), .. HashOf((0, 1))];

        // Act
        await writer.WriteAsync(hashes, 0, hashes.Length, TestContext.Current.CancellationToken);

        // Assert
        writer.Active.IsSorted.ShouldBeFalse();
        writer.Active.FirstUnsortedIndex.ShouldBe(1);
        writer.Exempt.Count.ShouldBe(0);
    }

    [Fact]
    public async Task BeginExempt_AfterActive_WritesInPlaceWithoutASideFile()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2).SelectMany(h => h).ToArray();
        var exempt = SortedHashes(faker, 2).SelectMany(h => h).ToArray();
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        using var writer = new BinaryDayWriter(path, static stream => stream);
        writer.BeginActive();
        await writer.WriteAsync(active, 0, active.Length, TestContext.Current.CancellationToken);

        // Act
        writer.BeginExempt();
        await writer.WriteAsync(exempt, 0, exempt.Length, TestContext.Current.CancellationToken);

        // Assert
        directory.Files().ShouldBe([path]);
        writer.Active.Count.ShouldBe(2);
        writer.Exempt.Count.ShouldBe(2);
    }

    [Fact]
    public async Task WriteAsync_Offset_WritesOnlyTheHashesFromThere()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 3);
        var stage = hashes.SelectMany(h => h).ToArray();
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");

        // Act
        using (var writer = new BinaryDayWriter(path, static stream => stream))
        {
            writer.BeginActive();
            await writer.WriteAsync(stage, 64, 128, TestContext.Current.CancellationToken);
            writer.BeginExempt();
            await writer.CompleteAsync(SampleDay, 1, [], TestContext.Current.CancellationToken);
        }

        // Assert
        var file = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        file.AsSpan(4096, 128).ToArray().ShouldBe(hashes.Skip(1).SelectMany(h => h).ToArray());
        using var stream = new MemoryStream(file);
        (await BinaryDayValidator.ValidateAsync(stream, SampleDay, TestContext.Current.CancellationToken)).Value.ActiveCount.ShouldBe(2);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "KeptOpenStream leaves the writer's file open on purpose; the test closes it.")]
    public void Dispose_FileStillOpenElsewhere_DoesNotThrow()
    {
        // Arrange: the wrapper keeps the file's handle open after the writer closes it, so on Windows the delete fails (sharing
        // violation); elsewhere it succeeds.
        using var directory = new TempDirectory();
        Stream? held = null;
        using var writer = new BinaryDayWriter(directory.File("day.bin"), stream => new KeptOpenStream(held = stream));

        try
        {
            // Act & Assert
            Should.NotThrow(writer.Dispose);
        }
        finally
        {
            held!.Dispose();
        }
    }

    [Fact]
    public void Ctor_WrapThrows_ClosesAndDeletesTheFile()
    {
        // Arrange
        using var directory = new TempDirectory();
        var failure = new InvalidOperationException("wrap failed");
        Stream? opened = null;

        // Act
        var thrown = Should.Throw<InvalidOperationException>(() => new BinaryDayWriter(directory.File("day.bin"), file =>
        {
            opened = file;
            throw failure;
        }));

        // Assert: closed on every system (Linux deletes an open file too), and deleted.
        thrown.ShouldBeSameAs(failure);
        opened.ShouldNotBeNull().CanWrite.ShouldBeFalse();
        directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task Ctor_Started_DoesNotDeleteTheFile()
    {
        // Arrange: the new file shares deletes, so a delete the constructor attempted after it opened the file succeeds on Windows too
        // (#502); with the writer's own FileShare.None, Windows refuses it and only other systems would show it.
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");

        // Act
        using (var writer = new BinaryDayWriter(path, static stream => stream, static newPath =>
            new FileStream(newPath, FileMode.CreateNew, FileAccess.Write, FileShare.Delete, 1, FileOptions.Asynchronous)))
        {
            writer.BeginActive();
            writer.BeginExempt();
            await writer.CompleteAsync(SampleDay, 1, [], TestContext.Current.CancellationToken);
        }

        // Assert: completed and closed, so a file deleted while it was open is gone on every system by now.
        directory.Files().ShouldBe([path]);
    }

    [Fact]
    public void Ctor_PositionThrows_DeletesTheFile()
    {
        // Arrange: a wrapper whose Position setter throws (the file it wraps is already closed).
        using var directory = new TempDirectory();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => new BinaryDayWriter(directory.File("day.bin"), file =>
        {
            file.Dispose();
            return file;
        }));
        directory.Files().ShouldBeEmpty();
    }

    // Disposing it leaves the inner stream open.
    private sealed class KeptOpenStream(Stream inner) : Stream
    {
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

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    }
}
