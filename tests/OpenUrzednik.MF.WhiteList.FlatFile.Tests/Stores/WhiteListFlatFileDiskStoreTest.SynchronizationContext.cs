using NSubstitute;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Library code awaits with ConfigureAwait(false): a write started on a UI or ASP.NET (.NET Framework) context never resumes on it. Each
// test holds the lock of the writes, starts the write on a counting context, and releases the lock outside it, so the write's wait
// completes later and its continuation would be posted to the context.
public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task ImportAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        using var store = CreateDiskStore();
        using var day = await MinistryAsync();

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.ImportAsync(day, Token));

        // Assert
        posts.ShouldBe(0);
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ReplaceAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        using var day = await MinistryAsync();

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.ReplaceAsync(day, Token));

        // Assert
        posts.ShouldBe(0);
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ListDaysAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.ListDaysAsync(Token));

        // Assert
        posts.ShouldBe(0);
        result.Value.ShouldBe([MinistryDay]);
    }

    [Fact]
    public async Task DeleteDayAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.DeleteDayAsync(MinistryDay, Token));

        // Assert
        posts.ShouldBe(0);
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task FindAsync_FirstMappingInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());

        // Act
        var (posts, result) = await WhileTheCheckWaitsAsync(store, () => store.FindAsync(MinistryDay, [active[0]], Token));

        // Assert
        posts.ShouldBe(0);
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task GetDayAsync_FirstMappingInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());

        // Act
        var (posts, result) = await WhileTheCheckWaitsAsync(store, () => store.GetDayAsync(MinistryDay, Token));

        // Assert
        posts.ShouldBe(0);
        result.Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
    }

    [Fact]
    public async Task FindAsync_RenameOfADamagedFileRetriedInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the first lookup's removal of the damaged day was refused; the next lookup tries it again, in the caller's context.
        var (active, _) = await MinistryHashesAsync();
        var (store, _, _) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Remove);
        var failing = true;
        FailMoves(store, (_, _) => failing, () => new IOException("In use."));
        await Should.ThrowAsync<IOException>(() => store.FindAsync(MinistryDay, [active[0]], Token));
        failing = false;

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.FindAsync(MinistryDay, [active[0]], Token));

        // Assert
        posts.ShouldBe(0);
        ShouldBeDamaged(result);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task FindAsync_DamagedBlockRemovedOrQuarantinedInASynchronizationContext_NeverResumesOnIt(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: the day is mapped already; the lookup finds the damaged block, and its removal waits for the lock of the writes.
        var (store, _, active) = await DamagedBlockStoreAsync(damagedDay, Substitute.For<IOpenUrzednikLogger>());
        (await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.FindAsync(SyntheticDay, [StoreDays.Hash(active[10])], Token));

        // Assert
        posts.ShouldBe(0);
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
    }

    // Starts the call on a counting context while the day's first check waits, and lets the check end outside the context, so the
    // call's waits complete later and their continuations would be posted to the context.
    private static async Task<(int Posts, T Result)> WhileTheCheckWaitsAsync<T>(WhiteListFlatFileDiskStore store, Func<Task<T>> call)
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldOpenings(store, MinistryDay, gate.Task, started);
        var context = new CountingSynchronizationContext();
        var previous = SynchronizationContext.Current;
        Task<T> task;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            task = call();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await SignalledAsync(started.Task, task);
        task.IsCompleted.ShouldBeFalse();
        gate.SetResult(true);
        var result = await Within(task);
        return (context.Posts, result);
    }

    private static async Task<(int Posts, T Result)> WhileWritesWaitAsync<T>(WhiteListFlatFileDiskStore store, Func<Task<T>> call)
    {
        await store.Days.Writes.WaitAsync(Token);
        var context = new CountingSynchronizationContext();
        var previous = SynchronizationContext.Current;
        Task<T> task;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            task = call();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        task.IsCompleted.ShouldBeFalse();
        store.Days.Writes.Release();
        var result = await task;
        return (context.Posts, result);
    }
}
