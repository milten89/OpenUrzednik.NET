using System.Diagnostics.CodeAnalysis;

using NSubstitute;

using OpenUrzednik.Core.Telemetry;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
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
        var find = await Should.ThrowAsync<ObjectDisposedException>(() => store.FindAsync(MinistryDay, [active[0]], Token));
        await dispose!;

        // Assert
        find.ObjectName.ShouldBe(typeof(WhiteListFlatFileDiskStore).FullName);
        MappedFiles.ShouldBeReleased(directory.File("20191121.bin"));
    }

    [Fact]
    public async Task Dispose_WhileADayIsChecked_ReturnsAtOnceAndTheLookupsThrowWhenTheCheckEnds()
    {
        // Arrange: two lookups wait for the day's first check.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldChecks(store, MinistryDay, gate.Task, started);
        var find = store.FindAsync(MinistryDay, [active[0]], Token);
        var getDay = store.GetDayAsync(MinistryDay, Token);
        await SignalledAsync(started.Task, find, getDay);

        // Act
        store.Dispose();
        var waited = find.IsCompleted || getDay.IsCompleted;
        gate.SetResult(true);

        // Assert
        waited.ShouldBeFalse();
        (await Should.ThrowAsync<ObjectDisposedException>(() => Within(find))).ObjectName.ShouldBe(typeof(WhiteListFlatFileDiskStore).FullName);
        await Should.ThrowAsync<ObjectDisposedException>(() => Within(getDay));
        SpinWait.SpinUntil(() => IsReleased(directory.File("20191121.bin")), Patience).ShouldBeTrue();
    }

    [Fact]
    public async Task Dispose_WhileADamagedDayIsChecked_TheLookupThrowsAndTheFileStays()
    {
        // Arrange: the store would remove the damaged day, but it is disposed while the day's first check runs.
        var (active, _) = await MinistryHashesAsync();
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Remove, logger);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldChecks(store, MinistryDay, gate.Task, started);
        var find = store.FindAsync(MinistryDay, [active[0]], Token);
        await SignalledAsync(started.Task, find);

        // Act
        store.Dispose();
        gate.SetResult(true);

        // Assert: the lookup throws as for a good day, and the damaged file is neither removed nor logged.
        (await Should.ThrowAsync<ObjectDisposedException>(() => Within(find))).ObjectName.ShouldBe(typeof(WhiteListFlatFileDiskStore).FullName);
        Names(directory).ShouldBe(["20191121.bin"]);
        logger.ReceivedCalls().ShouldBeEmpty();
        SpinWait.SpinUntil(() => IsReleased(path), Patience).ShouldBeTrue();
    }

    [Fact]
    public async Task Dispose_AfterLookupsOfAMappedDay_UnmapsTheDay()
    {
        // Arrange: lookups of a mapped day each take a reference of its mapping and give it back.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        (await store.FindAsync(MinistryDay, [active[1]], Token)).IsSuccess.ShouldBeTrue();
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();

        // Act
        store.Dispose();

        // Assert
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
