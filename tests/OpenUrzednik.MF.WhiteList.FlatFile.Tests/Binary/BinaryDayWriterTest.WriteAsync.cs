using System.Diagnostics.CodeAnalysis;

using Bogus;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The writer copies the bytes into blocks and writes a block at a time, at aligned offsets (#484). The file is the bytes it was before:
// the reference is the writer of #506 as it was, which wrote each chunk as it came (SequentialDayWriter).
public partial class BinaryDayWriterTest
{
    private const int BlockCases = 40;
    private const ulong BlockSeed = 484;

    [Fact]
    public async Task WriteAsync_ManySmallChunks_WritesTheFirstBlockShortThenWholeBlocksAtAlignedOffsets()
    {
        // Arrange
        const int blockLength = 4 * BinaryDayFormat.HeaderLength;
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 600).SelectMany(h => h).ToArray();
        using var directory = new TempDirectory();
        var writes = new List<(long Position, int Length)>();
        using var writer = new BinaryDayWriter(directory.File("day.bin"), stream => new RecordingStream(stream, writes), blockLength);
        writer.BeginActive();

        // Act: 600 hashes in chunks of 7 (448 bytes), 38,400 bytes in all, so two whole blocks and a rest.
        for (var offset = 0; offset < active.Length; offset += 7 * WhiteListFlatFileHash.Size)
            await writer.WriteAsync(active, offset, Math.Min(7 * WhiteListFlatFileHash.Size, active.Length - offset), TestContext.Current.CancellationToken);

        // Assert: nothing but whole blocks reached the file, the first one stopping at the first multiple of the block's length.
        writes.ShouldBe([
            (BinaryDayFormat.HeaderLength, blockLength - BinaryDayFormat.HeaderLength),
            (blockLength, blockLength),
        ]);
    }

    [Fact]
    public async Task WriteAsync_BytesEndOnABlockBoundary_WritesNoEmptyBlock()
    {
        // Arrange: 64 hashes and no mask make the bytes before the table 4,096 + 4,096 + 2 * 262,144 = 65 blocks of 8,192 exactly.
        const int blockLength = 2 * BinaryDayFormat.HeaderLength;
        var faker = new Faker().WithConstantSeed();
        var set = new DaySet(SortedHashes(faker, 64), [], [], ExemptFirst: false);
        using var directory = new TempDirectory();
        var writes = new List<(long Position, int Length)>();
        using (var writer = new BinaryDayWriter(directory.File("day.bin"), stream => new RecordingStream(stream, writes), blockLength))
        {
            await WriteChunkedAsync(set, [64], (bytes, offset, length) => writer.WriteAsync(bytes, offset, length, TestContext.Current.CancellationToken),
                writer.BeginActive, writer.BeginExempt);

            // Act
            await writer.CompleteAsync(SampleDay, Rounds, set.Masks, TestContext.Current.CancellationToken);
        }

        // Assert: no write of no bytes, and the file is the sequential writer's.
        writes.ShouldNotContain(write => write.Length == 0);
        await WriteSequentialAsync(directory.File("sequential.bin"), set, [64]);
        var actual = await File.ReadAllBytesAsync(directory.File("day.bin"), TestContext.Current.CancellationToken);
        var expected = await File.ReadAllBytesAsync(directory.File("sequential.bin"), TestContext.Current.CancellationToken);
        actual.AsSpan().SequenceEqual(expected).ShouldBeTrue("the file differs from the sequential writer's");
    }

    [Fact]
    public async Task WriteAsync_Cancelled_ThrowsEvenWhenTheHashesOnlyFillTheBlock()
    {
        // Arrange: 2 hashes stay in the block, so no write to the file would notice the token.
        using var directory = new TempDirectory();
        using var writer = new BinaryDayWriter(directory.File("day.bin"), static stream => stream);
        writer.BeginActive();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var hashes = new byte[2 * WhiteListFlatFileHash.Size];

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await writer.WriteAsync(hashes, 0, hashes.Length, source.Token));
    }

    [Fact]
    public async Task WriteAsync_ListsLargerThanABlockOfTheProductionLength_WriteTheBytesOfTheSequentialWriter()
    {
        // Arrange: 1.5 MiB of active and 0.6 MiB of exempt hashes, over the 1 MiB block and across the 256 KiB indexes.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 24_000);
        var exempt = SortedHashes(faker, 10_000);
        using var directory = new TempDirectory();

        foreach (var exemptFirst in new[] { false, true })
        {
            var set = new DaySet(active, exempt, [Mask], exemptFirst);

            // Act
            await WriteDayAsync(directory.File(Invariant($"block-{exemptFirst}.bin")), set, BatchOf1024, BinaryDayWriter.BlockLength, TestContext.Current.CancellationToken);
            await WriteSequentialAsync(directory.File(Invariant($"sequential-{exemptFirst}.bin")), set, BatchOf1024);

            // Assert
            var expected = await File.ReadAllBytesAsync(directory.File(Invariant($"sequential-{exemptFirst}.bin")), TestContext.Current.CancellationToken);
            var actual = await File.ReadAllBytesAsync(directory.File(Invariant($"block-{exemptFirst}.bin")), TestContext.Current.CancellationToken);
            actual.AsSpan().SequenceEqual(expected).ShouldBeTrue(Invariant($"the files differ (exempt list first: {exemptFirst})"));
        }
    }

    [Fact]
    public async Task WriteAsync_RandomListsChunksAndBlockLengths_WriteTheBytesOfTheSequentialWriter()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(BlockCases, BlockSeed);
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = new TempDirectory();
        var file = 0;
        var days = ArbMap.Default.ArbFor<(DoNotSize<ulong>[] Active, DoNotSize<ulong>[] Exempt, byte[] Masks, bool ExemptFirst, DoNotSize<ushort>[] Chunks, byte Blocks)>();
        var property = Prop.ForAll(days, async day =>
        {
            var set = new DaySet(Hashes(day.Active), Hashes(day.Exempt), day.Masks.Select(value => MaskOf(value)).ToArray(), day.ExemptFirst);
            var chunks = day.Chunks.Select(chunk => chunk.Item % 40).ToArray();
            var blockLength = BinaryDayFormat.HeaderLength * (2 + (day.Blocks % 6));
            var name = Invariant($"{++file}");
            await WriteDayAsync(directory.File("block-" + name + ".bin"), set, chunks, blockLength, cancellationToken);
            await WriteSequentialAsync(directory.File("sequential-" + name + ".bin"), set, chunks);
            var expected = await File.ReadAllBytesAsync(directory.File("sequential-" + name + ".bin"), cancellationToken);
            var actual = await File.ReadAllBytesAsync(directory.File("block-" + name + ".bin"), cancellationToken);
            File.Delete(directory.File("block-" + name + ".bin"));
            File.Delete(directory.File("sequential-" + name + ".bin"));
            actual.AsSpan().SequenceEqual(expected).ShouldBeTrue("the file differs from the sequential writer's");
        });

        // Act & Assert: FsCheck blocks on each case's task, so it runs off the test's synchronization context.
        await Task.Run(() => property.Check(config), cancellationToken);
    }

    private static readonly int[] BatchOf1024 = [1024];

    // Each list in chunks of the given numbers of hashes, repeated until the list is written; the order of the lists as the set says.
    private static async Task WriteChunkedAsync(DaySet set, int[] chunks, Func<byte[], int, int, ValueTask> write, Action beginActive, Action beginExempt)
    {
        async Task ListAsync(byte[][] hashes)
        {
            var bytes = hashes.SelectMany(hash => hash).ToArray();
            var offset = 0;
            for (var i = 0; offset < bytes.Length; i++)
            {
                var length = Math.Min(Math.Max(chunks.Length == 0 ? 1 : chunks[i % chunks.Length], 1) * WhiteListFlatFileHash.Size, bytes.Length - offset);
                await write(bytes, offset, length);
                offset += length;
            }
        }

        if (set.ExemptFirst)
        {
            beginExempt();
            await ListAsync(set.Exempt);
            beginActive();
            await ListAsync(set.Active);
        }
        else
        {
            beginActive();
            await ListAsync(set.Active);
            beginExempt();
            await ListAsync(set.Exempt);
        }
    }

    private static async Task WriteDayAsync(string path, DaySet set, int[] chunks, int blockLength, CancellationToken cancellationToken)
    {
        using var writer = new BinaryDayWriter(path, static stream => stream, blockLength);
        await WriteChunkedAsync(set, chunks, (bytes, offset, length) => writer.WriteAsync(bytes, offset, length, cancellationToken), writer.BeginActive, writer.BeginExempt);
        await writer.CompleteAsync(SampleDay, Rounds, set.Masks, cancellationToken);
    }

    private static async Task WriteSequentialAsync(string path, DaySet set, int[] chunks)
    {
        using var writer = new SequentialDayWriter(path);
        await WriteChunkedAsync(set, chunks, writer.WriteAsync, writer.BeginActive, writer.BeginExempt);
        await writer.CompleteAsync(SampleDay, Rounds, set.Masks);
    }

    private sealed class RecordingStream(Stream inner, List<(long Position, int Length)> writes) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => true;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            writes.Add((inner.Position, count));
            return inner.WriteAsync(buffer, offset, count, cancellationToken);
        }

#if NET
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            writes.Add((inner.Position, buffer.Length));
            return inner.WriteAsync(buffer, cancellationToken);
        }
#endif

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The decorator owns the stream the writer wraps: the writer disposes only the wrapper.")]
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
