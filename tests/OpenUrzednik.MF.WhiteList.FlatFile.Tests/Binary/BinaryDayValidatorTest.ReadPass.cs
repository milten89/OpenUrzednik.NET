using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The validator's read loop on its own: the order and the content of the chunks the checks see, the block table, and what is left
// running when a read or a check fails (#485).
public sealed partial class BinaryDayValidatorTest
{
    private const int Chunk = BinaryDayFormat.IndexLength;

    // Bytes that differ from chunk to chunk and from byte to byte, so a chunk that another read overwrote is noticed.
    private static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
            bytes[i] = (byte)((i * 31) + (i / 251));
        return bytes;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadPass_ListOfSeveralChunks_ChecksEachChunkInOrderWithItsBytes(bool secondThread)
    {
        // Arrange: two whole chunks and a short one, which the checks copy as they see them.
        var bytes = Pattern((2 * Chunk) + 640);
        using var stream = new MemoryStream(bytes);
        var seen = new List<(BinaryDayValidator.Region Region, byte[] Bytes)>();
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (region, buffer, length) => seen.Add((region, buffer.AsSpan(0, length).ToArray())), secondThread);

        // Act
        await pass.ReadListAsync(BinaryDayValidator.Region.Exempt, bytes.Length, TestContext.Current.CancellationToken);
        await pass.FinishAsync();
        await pass.StopAsync();

        // Assert
        seen.Select(chunk => chunk.Region).ShouldBe([BinaryDayValidator.Region.Exempt, BinaryDayValidator.Region.Exempt, BinaryDayValidator.Region.Exempt]);
        seen.Select(chunk => chunk.Bytes.Length).ShouldBe([Chunk, Chunk, 640]);
        seen.SelectMany(chunk => chunk.Bytes).ToArray().ShouldBe(bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadPass_RegionsAfterEachOther_FeedTheBlockTableWithEveryByte(bool secondThread)
    {
        // Arrange: 3.5 chunks in a list and a whole chunk after it, as a block table built from the same bytes at once.
        var bytes = Pattern((3 * Chunk) + 2_048 + Chunk);
        using var stream = new MemoryStream(bytes);
        var blocks = new BlockTableBuilder(0);
        var pass = new BinaryDayValidator.ReadPass(stream, blocks, static (_, _, _) => { }, secondThread);
        var expected = new BlockTableBuilder(0);
        expected.Append(bytes);

        // Act
        await pass.ReadListAsync(BinaryDayValidator.Region.Active, (3 * Chunk) + 2_048, TestContext.Current.CancellationToken);
        await pass.ReadChunkAsync(BinaryDayValidator.Region.ActiveIndex, Chunk, TestContext.Current.CancellationToken);
        await pass.FinishAsync();

        // Assert
        blocks.ToTable().ShouldBe(expected.ToTable());
    }

    [Fact]
    public async Task ReadPass_EmptyList_ReadsAndChecksNothing()
    {
        // Arrange
        using var stream = new MemoryStream(Pattern(10));
        var checks = 0;
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) => checks++, secondThread: true);

        // Act
        await pass.ReadListAsync(BinaryDayValidator.Region.Active, 0, TestContext.Current.CancellationToken);
        await pass.FinishAsync();

        // Assert
        checks.ShouldBe(0);
        stream.Position.ShouldBe(0);
    }

    [Fact]
    public async Task ReadPass_EmptyChunk_ChecksIt()
    {
        // Arrange: no masks are still a region that is checked (an empty list of masks is valid).
        using var stream = new MemoryStream(Pattern(10));
        var lengths = new List<int>();
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, length) => lengths.Add(length), secondThread: true);

        // Act
        await pass.ReadChunkAsync(BinaryDayValidator.Region.Masks, 0, TestContext.Current.CancellationToken);
        await pass.FinishAsync();

        // Assert
        lengths.ShouldBe([0]);
    }

    [Fact]
    public async Task ReadPass_NoSecondThread_ChecksOnTheCallersThreadBeforeItReturns()
    {
        // Arrange
        using var stream = new MemoryStream(Pattern(100));
        var callers = new List<int>();
        var checkedOn = new List<int>();
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) => checkedOn.Add(Environment.CurrentManagedThreadId), secondThread: false);

        // Act: a memory stream completes its read at once, so the call returns on the thread it started on.
        callers.Add(Environment.CurrentManagedThreadId);
        await pass.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);

        // Assert
        checkedOn.ShouldBe(callers);
    }

    [Fact]
    public async Task ReadPass_SecondThread_ChecksOnAnotherThreadWhileTheCallerGoesOn()
    {
        // Arrange
        using var stream = new MemoryStream(Pattern(100));
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var checkedOn = 0;
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) =>
        {
            checkedOn = Environment.CurrentManagedThreadId;
            started.Set();
            release.Wait();
        }, secondThread: true);

        // Act: the call returns while the check is held.
        var caller = Environment.CurrentManagedThreadId;
        await pass.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);
        started.Wait(TestContext.Current.CancellationToken);
        var finish = pass.FinishAsync();

        // Assert
        finish.IsCompleted.ShouldBeFalse();
        checkedOn.ShouldNotBe(caller);
        release.Set();
        await finish;
    }

    [Fact]
    public async Task ReadPass_StopAsync_WaitsForTheRunningCheck()
    {
        // Arrange: a check is held, as when a later read fails.
        using var stream = new MemoryStream(Pattern(100));
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var finished = false;
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) =>
        {
            started.Set();
            release.Wait();
            finished = true;
        }, secondThread: true);
        await pass.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);
        started.Wait(TestContext.Current.CancellationToken);

        // Act
        var stop = pass.StopAsync();

        // Assert
        stop.IsCompleted.ShouldBeFalse();
        release.Set();
        await stop;
        finished.ShouldBeTrue();
    }

    [Fact]
    public async Task ReadPass_CheckThrows_FinishAsyncThrowsAndStopAsyncDoesNot()
    {
        // Arrange
        using var stream = new MemoryStream(Pattern(100));
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) => throw new InvalidOperationException("check"), secondThread: true);
        await pass.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);

        // Act
        await pass.StopAsync();

        // Assert
        (await Should.ThrowAsync<InvalidOperationException>(() => pass.FinishAsync())).Message.ShouldBe("check");
    }

    [Fact]
    public async Task ReadPass_CheckThrows_TheNextChunkThrowsIt()
    {
        // Arrange
        using var stream = new MemoryStream(Pattern(2 * 100));
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) => throw new InvalidOperationException("check"), secondThread: true);
        await pass.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);

        // Act & Assert
        (await Should.ThrowAsync<InvalidOperationException>(async () => await pass.ReadChunkAsync(BinaryDayValidator.Region.Padding, 100, TestContext.Current.CancellationToken)))
            .Message.ShouldBe("check");
    }

    [Fact]
    public async Task ReadPass_RunAsync_LastCheckThrows_Throws()
    {
        // Arrange: the only chunk is the last one, and nothing after it awaits its check but RunAsync.
        using var stream = new MemoryStream(Pattern(100));
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) => throw new InvalidOperationException("check"), secondThread: true);

        // Act & Assert
        (await Should.ThrowAsync<InvalidOperationException>(() => pass.RunAsync(async running =>
        {
            await running.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);
            return 0;
        }))).Message.ShouldBe("check");
    }

    [Fact]
    public async Task ReadPass_RunAsync_ReadFails_WaitsForTheRunningCheckThenThrowsTheReadsError()
    {
        // Arrange: a check is held when the next read fails.
        using var stream = new MemoryStream(Pattern(100));
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var finished = false;
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) =>
        {
            started.Set();
            release.Wait();
            finished = true;
        }, secondThread: true);

        // Act
        var run = pass.RunAsync<int>(async running =>
        {
            await running.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);
            started.Wait(TestContext.Current.CancellationToken);
            throw new IOException("read");
        });

        // Assert
        run.IsCompleted.ShouldBeFalse();
        release.Set();
        (await Should.ThrowAsync<IOException>(() => run)).Message.ShouldBe("read");
        finished.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadPass_RunAsync_WaitingForTheChecks_NeverResumesOnTheCallersSynchronizationContext(bool readFails)
    {
        // Arrange: a check is held while RunAsync awaits it (in FinishAsync, or after a failed read in StopAsync).
        using var stream = new MemoryStream(Pattern(100));
        using var release = new ManualResetEventSlim();
        var pass = new BinaryDayValidator.ReadPass(stream, new BlockTableBuilder(0), (_, _, _) => release.Wait(), secondThread: true);
        Task? run = null;

        // Act
        var posts = await CountingSynchronizationContext.CountPostsAsync(() =>
        {
            run = pass.RunAsync(async running =>
            {
                await running.ReadChunkAsync(BinaryDayValidator.Region.Masks, 100, TestContext.Current.CancellationToken);
                return readFails ? throw new IOException("read") : 0;
            });
            release.Set();
            return run.ContinueWith(static task => task.Exception, TaskScheduler.Default);
        });

        // Assert
        posts.ShouldBe(0);
        run!.IsFaulted.ShouldBe(readFails);
    }
}
