using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Fact]
    public async Task ReplaceAsync_DayNotStored_DoesntReadIt()
    {
        // Arrange
        var reads = 0;
        var store = new WhiteListFlatFileMemoryStore();
        store.Read = (_, _) =>
        {
            reads++;
            throw new InvalidOperationException("The store read a day it doesn't replace.");
        };

        // Act
        var result = await store.ReplaceAsync(await MinistryAsync(), Token);

        // Assert
        ShouldBeDayNotFound(new Core.OpenUrzednikResult<int>(result.Errors[0]), MinistryDay);
        reads.ShouldBe(0);
    }

    [Fact]
    public async Task ReplaceAsync_Cancelled_ThrowsBeforeReadingTheDay()
    {
        // Arrange
        var reads = 0;
        var store = (WhiteListFlatFileMemoryStore)await StoreWithAsync(await MinistryAsync());
        var read = store.Read;
        store.Read = (day, cancellationToken) =>
        {
            reads++;
            return read(day, cancellationToken);
        };

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await store.ReplaceAsync(await MinistryAsync(), Cancelled()));
        reads.ShouldBe(0);
    }

    [Fact]
    public async Task ReplaceAsync_DayDeletedDuringTheRead_ReturnsNotFoundAndStoresNothing()
    {
        // Arrange
        var store = (WhiteListFlatFileMemoryStore)await StoreWithAsync(await MinistryAsync());
        var read = store.Read;
        store.Read = async (day, cancellationToken) =>
        {
            (await store.DeleteDayAsync(MinistryDay, cancellationToken)).IsSuccess.ShouldBeTrue();
            return await read(day, cancellationToken);
        };

        // Act
        var result = await store.ReplaceAsync(await MinistryAsync(), Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(MinistryDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReplaceAsync_DayReplacedDuringTheRead_TheLaterSwapWins()
    {
        // Arrange: a second replace of the day runs to its end while the first one reads.
        var faker = NewFaker();
        var store = (WhiteListFlatFileMemoryStore)await StoreWithAsync(await SyntheticAsync(Hashes(faker, 1), []));
        var slow = Hashes(faker, 1);
        var fast = Hashes(faker, 1);
        using var fastDay = await SyntheticAsync(fast, []);
        var read = store.Read;
        store.Read = async (day, cancellationToken) =>
        {
            store.Read = read;
            (await store.ReplaceAsync(fastDay, cancellationToken)).IsSuccess.ShouldBeTrue();
            return await read(day, cancellationToken);
        };

        // Act
        var result = await store.ReplaceAsync(await SyntheticAsync(slow, []), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, slow[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, fast[0])).ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task ReplaceAsync_ReadFails_KeepsTheStoredDay()
    {
        // Arrange
        var first = Hashes(NewFaker(), 1);
        var store = (WhiteListFlatFileMemoryStore)await StoreWithAsync(await SyntheticAsync(first, []));
        store.Read = (_, _) => throw new IOException("The working file is gone.");

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await store.ReplaceAsync(await SyntheticAsync(Hashes(NewFaker(), 2), []), Token));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }
}
