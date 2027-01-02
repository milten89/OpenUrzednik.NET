using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// As in WhiteListFlatFileDailyRefreshServiceTest: each test starts the service on a thread with a counting context while one await is still
// open on that thread, then lets the service run on and stops it; the count stays 0.
public sealed partial class WhiteListFlatFileRepairServiceTest
{
    [Fact]
    public async Task ExecuteAsync_CallerSynchronizationContextWhileIdle_NeverResumesOnIt()
    {
        // Arrange: no day is reported yet, so the service waits for a report on the caller's thread.
        var context = await StartOnContextAsync(reportFirst: false);

        // Act
        _store.Report(Day);
        (await NextRepairAsync()).Succeed();
        await NextEntryAsync();
        await _harness.StopOnContextAsync();

        // Assert
        context.Posts.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_CallerSynchronizationContextWhileRepairing_NeverResumesOnIt()
    {
        // Arrange: the day is reported before the start, so its repair stays open on the caller's thread.
        var context = await StartOnContextAsync(reportFirst: true);

        // Act
        (await NextRepairAsync()).Succeed();
        await NextEntryAsync();
        await _harness.StopOnContextAsync();

        // Assert
        context.Posts.ShouldBe(0);
    }

    // The service subscribes in its StartAsync, whose own execution ends at once on a cancelled token; the one of the test runs on the
    // context.
    private async Task<CountingSynchronizationContext> StartOnContextAsync(bool reportFirst)
    {
        await StartAsync(startExecute: false);
        await Service.StartAsync(new CancellationToken(canceled: true));
        if (reportFirst)
            _store.Report(Day);

        return _harness.ExecuteOnContext();
    }
}
