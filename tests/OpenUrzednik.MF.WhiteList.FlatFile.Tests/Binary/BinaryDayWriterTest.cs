using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public partial class BinaryDayWriterTest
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
    public void BlockLength_Always_IsAMebibyteOfWholeTableBlocks()
    {
        // Act & Assert: the first block is short by the header, so the rest start at multiples of it; the table's blocks don't straddle two.
        BinaryDayWriter.BlockLength.ShouldBe(1024 * 1024);
        (BinaryDayWriter.BlockLength % BinaryDayFormat.BlockSize).ShouldBe(0);
        BinaryDayWriter.BlockLength.ShouldBeGreaterThan(BinaryDayFormat.HeaderLength);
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
        (await BinaryDayValidator.ValidateAsync(stream, SampleDay, false, TestContext.Current.CancellationToken)).Value.ActiveCount.ShouldBe(2);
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
