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
        var store = CreateDiskStore(out _);
        var day = await MinistryAsync();

        // Act
        var (posts, result) = await WhileWritesWaitAsync(store, () => store.ImportAsync(day, Token));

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
