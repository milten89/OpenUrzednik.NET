using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileRepairServiceTest
{
    [Fact]
    public async Task StopAsync_DamageSource_UnsubscribesAndEndsQuietly()
    {
        // Arrange: a first repair, so the service runs when it is stopped.
        await StartAsync();
        _store.Report(OtherDay);
        (await NextRepairAsync()).Succeed();
        await NextEntryAsync();

        // Act
        await Service.StopAsync(Token);
        _store.Report(Day);

        // Assert
        _store.Subscriptions.ShouldBe(0);
        Service.ExecuteTask!.Status.ShouldBe(TaskStatus.RanToCompletion);
        Refresher.Repairs.Count.ShouldBe(0);
        Logger.Entries.ShouldHaveSingleItem();
    }
}
