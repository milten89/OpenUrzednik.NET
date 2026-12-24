using System.Diagnostics.CodeAnalysis;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task ImportAsync_DisposedDay_ThrowsObjectDisposedException()
    {
        // Arrange
        var day = await MinistryAsync();
        day.Dispose();
        var store = CreateStore();

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ImportAsync(day, Token));
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task ImportAsync_WorkingFile_StaysWithTheDay()
    {
        // Arrange
        var day = await MinistryAsync();
        var store = CreateStore();

        // Act
        await store.ImportAsync(day, Token);

        // Assert: the memory store copies the hashes; the day keeps and later deletes its file.
        File.Exists(day.CurrentPath).ShouldBeTrue();
        day.Dispose();
        File.Exists(day.CurrentPath).ShouldBeFalse();
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ImportAsync_SameDayImportedDuringTheRead_KeepsTheDayStoredFirst()
    {
        // Arrange: the first import's read waits until a second import of the same day has stored it.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 1);
        var store = new WhiteListFlatFileMemoryStore();
        var read = store.Read;
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Read = async (day, cancellationToken) =>
        {
            var lookup = await read(day, cancellationToken);
            if (waiting.TrySetResult(true))
                await release.Task;
            return lookup;
        };
        var slow = store.ImportAsync(await SyntheticAsync(first, []), Token);
        await Task.WhenAny(waiting.Task, slow);
        waiting.Task.IsCompleted.ShouldBeTrue();
        (await store.ImportAsync(await SyntheticAsync(second, []), Token)).IsSuccess.ShouldBeTrue();

        // Act
        release.SetResult(true);
        var result = await slow;

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task ImportAsync_DayStored_DoesntReadIt()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());
        var reads = 0;
        var read = ((WhiteListFlatFileMemoryStore)store).Read;
        ((WhiteListFlatFileMemoryStore)store).Read = (day, cancellationToken) =>
        {
            reads++;
            return read(day, cancellationToken);
        };

        // Act
        var result = await store.ImportAsync(await MinistryAsync(), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        reads.ShouldBe(0);
    }
}
