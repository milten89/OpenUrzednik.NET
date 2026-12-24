using System.Diagnostics.CodeAnalysis;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public abstract partial class WhiteListFlatFileStoreContractTest
{
    [Fact]
    public async Task ImportAsync_MinistryDay_FindsEveryHashOfBothLists()
    {
        // Arrange
        var (active, exempt) = await MinistryHashesAsync();
        var store = CreateStore();

        // Act
        var result = await store.ImportAsync(await MinistryAsync(), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        foreach (var hash in active)
            (await store.FindAsync(MinistryDay, [hash], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        foreach (var hash in exempt)
            (await store.FindAsync(MinistryDay, [hash], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
    }

    [Fact]
    public async Task ImportAsync_SameDayAgain_KeepsTheStoredDay()
    {
        // Arrange
        var faker = NewFaker();
        var first = Hashes(faker, 2);
        var second = Hashes(faker, 3);
        var store = await StoreWithAsync(await SyntheticAsync([first[0]], [first[1]]));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var result = await store.ImportAsync(await SyntheticAsync([second[0], second[1]], [second[2]]), Token);

        // Assert: the ministry publishes one file per day, so the stored one stays.
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, first[1])).ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        (await FindAsync(store, SyntheticDay, second[1])).ShouldBe(WhiteListFlatFileMatch.None);
        (await FindAsync(store, SyntheticDay, second[2])).ShouldBe(WhiteListFlatFileMatch.None);
        (await store.GetDayAsync(SyntheticDay, Token)).Value.ActiveCount.ShouldBe(1);
        (await store.ListDaysAsync(Token)).Value.ShouldBe([SyntheticDay]);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task ImportAsync_DisposedDayAlreadyStored_ThrowsObjectDisposedException()
    {
        // Arrange: the store has the day, so it wouldn't read the new one; a disposed day still throws, as for a day it doesn't have.
        var faker = NewFaker();
        var store = await StoreWithAsync(await SyntheticAsync(Hashes(faker, 1), []));
        var day = await SyntheticAsync(Hashes(faker, 1), []);
        day.Dispose();

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ImportAsync(day, Token));
        (await store.ListDaysAsync(Token)).Value.ShouldBe([SyntheticDay]);
    }

    [Fact]
    public async Task ImportAsync_DeletedDayAgain_StoresTheNewDay()
    {
        // Arrange: to store a day anew, an app deletes it first.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 2);
        var store = await StoreWithAsync(await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.DeleteDayAsync(SyntheticDay, Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await store.ImportAsync(await SyntheticAsync(second, []), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
        (await FindAsync(store, SyntheticDay, second[1])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_DayImportedIntoAnotherStore_ImportsItToo()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        using var day = await MinistryAsync();
        var first = await StoreWithAsync(day);
        var second = CreateStore();

        // Act
        var result = await second.ImportAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await first.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await second.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_Cancelled_ThrowsAndKeepsTheStoredDays()
    {
        // Arrange
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var store = await StoreWithAsync(await SyntheticAsync(first, []));
        using var replacement = await SyntheticAsync(Hashes(faker, 2), []);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => store.ImportAsync(replacement, Cancelled()));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public void ImportAsync_NullDay_ThrowsSynchronously()
    {
        // Arrange
        var store = CreateStore();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = store.ImportAsync(null!, Token); }).ParamName.ShouldBe("day");
    }
}
