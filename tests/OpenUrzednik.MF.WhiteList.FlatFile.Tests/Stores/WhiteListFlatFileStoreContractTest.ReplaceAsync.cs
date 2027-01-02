using System.Diagnostics.CodeAnalysis;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The contract of IWhiteListFlatFileReplaceableStore (#554), which both built-in stores implement.
public abstract partial class WhiteListFlatFileStoreContractTest
{
    [Fact]
    public async Task ReplaceAsync_StoredDay_AnswersFromTheNewDay()
    {
        // Arrange: the old day was looked up before, so the store has it open.
        var faker = NewFaker();
        var first = Hashes(faker, 2);
        var second = Hashes(faker, 3);
        var store = await StoreWithAsync(await SyntheticAsync([first[0]], [first[1]]), await MinistryAsync());
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var result = await Replaceable(store).ReplaceAsync(await SyntheticAsync([second[0], second[1]], [second[2]]), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
        (await FindAsync(store, SyntheticDay, second[1])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, second[2])).ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        (await store.GetDayAsync(SyntheticDay, Token)).Value.ActiveCount.ShouldBe(2);
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay, SyntheticDay]);
    }

    [Fact]
    public async Task ReplaceAsync_DayNotStored_ReturnsNotFoundAndStoresNothing()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var result = await Replaceable(store).ReplaceAsync(await SyntheticAsync(Hashes(NewFaker(), 1), []), Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(SyntheticDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
    }

    [Fact]
    public async Task ReplaceAsync_Cancelled_ThrowsAndKeepsTheStoredDay()
    {
        // Arrange
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var store = await StoreWithAsync(await SyntheticAsync(first, []));
        using var replacement = await SyntheticAsync(Hashes(faker, 2), []);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => Replaceable(store).ReplaceAsync(replacement, Cancelled()));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task ReplaceAsync_DisposedDay_ThrowsAndKeepsTheStoredDay()
    {
        // Arrange: one day the store has and one it doesn't; a disposed day throws for both.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var store = await StoreWithAsync(await SyntheticAsync(first, []));
        var stored = await SyntheticAsync(Hashes(faker, 2), []);
        stored.Dispose();
        var missing = await MinistryAsync();
        missing.Dispose();

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(() => Replaceable(store).ReplaceAsync(stored, Token));
        await Should.ThrowAsync<ObjectDisposedException>(() => Replaceable(store).ReplaceAsync(missing, Token));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public void ReplaceAsync_NullDay_ThrowsSynchronously()
    {
        // Arrange
        var store = Replaceable(CreateStore());

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = store.ReplaceAsync(null!, Token); }).ParamName.ShouldBe("day");
    }

    private static IWhiteListFlatFileReplaceableStore Replaceable(IWhiteListFlatFileStore store)
        => store.ShouldBeAssignableTo<IWhiteListFlatFileReplaceableStore>().ShouldNotBeNull();
}
