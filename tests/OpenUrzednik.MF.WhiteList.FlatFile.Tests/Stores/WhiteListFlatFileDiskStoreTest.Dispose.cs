using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task Dispose_DayMapped_UnmapsItAndKeepsTheFile()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();

        // Act
        store.Dispose();
        store.Dispose();

        // Assert
        Names(directory).ShouldBe(["20191121.bin"]);
        MappedFiles.ShouldBeReleased(directory.File("20191121.bin"));
    }

    [Fact]
    public async Task Dispose_WhileALookupMapsTheDay_UnmapsItAndTheLookupThrows()
    {
        // Arrange: the store is disposed after a lookup mapped the day and before it stores the lease.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        Task? dispose = null;
        store.Days.AfterMapping = () =>
        {
            dispose = Task.Run(store.Dispose, Token);
            SpinWait.SpinUntil(() => store.Days.IsDisposed || dispose.IsCompleted, TimeSpan.FromSeconds(30));
        };

        // Act
        var find = Should.Throw<ObjectDisposedException>(() => { _ = store.FindAsync(MinistryDay, [active[0]], Token); });
        await dispose!;

        // Assert
        find.ObjectName.ShouldBe(nameof(WhiteListFlatFileDiskStore));
        MappedFiles.ShouldBeReleased(directory.File("20191121.bin"));
    }

    [Fact]
    public async Task Dispose_AfterGetDay_UnmapsTheDay()
    {
        // Arrange: reading the day's info maps it and gives the lookup's reference back.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
        MappedFiles.ShouldBeHeld(directory.File("20191121.bin"));

        // Act
        store.Dispose();

        // Assert
        MappedFiles.ShouldBeReleased(directory.File("20191121.bin"));
    }
}
