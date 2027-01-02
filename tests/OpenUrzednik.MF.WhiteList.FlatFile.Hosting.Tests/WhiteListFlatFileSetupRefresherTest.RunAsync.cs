using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileSetupRefresherTest
{
    private static readonly DateOnly Day = new(2019, 11, 21);

    [Fact]
    public async Task RunAsync_AnotherCallInProgress_StartsAfterIt()
    {
        // Arrange: a refresh holds the gate until the test answers it.
        var refresher = new ScriptedRefresher();
        var services = new ServiceCollection();
        services.AddSingleton<IWhiteListFlatFileRefresher>(refresher);
        await using var provider = services.BuildServiceProvider();
        using var setup = new WhiteListFlatFileSetupRefresher(provider.GetRequiredService<IServiceScopeFactory>(), serviceKey: null);
        var refresh = setup.RunAsync(SetupCalls.Refresh, Day, Token);
        var refreshCall = await ServiceSteps.TakeAsync(refresher.Calls, refresh);

        // Act: without the gate, the repair would reach the refresher before RunAsync returns its task.
        var repair = setup.RunAsync(SetupCalls.Repair, Day, Token);
        var repairsDuringTheRefresh = refresher.Repairs.Count;
        refreshCall.Succeed();
        await refresh;
        var repairCall = await ServiceSteps.TakeAsync(refresher.Repairs, repair);
        repairCall.Succeed();
        var repaired = await repair;

        // Assert
        repairsDuringTheRefresh.ShouldBe(0);
        repaired.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The lambda's task completes before the using ends: the test awaits it.")]
    public async Task RunAsync_CallerSynchronizationContextWhileAnotherCallHoldsTheGate_NeverResumesOnIt()
    {
        // Arrange: a first call holds the gate until the test answers it.
        var refresher = new ScriptedRefresher();
        var services = new ServiceCollection();
        services.AddSingleton<IWhiteListFlatFileRefresher>(refresher);
        await using var provider = services.BuildServiceProvider();
        using var setup = new WhiteListFlatFileSetupRefresher(provider.GetRequiredService<IServiceScopeFactory>(), serviceKey: null);
        var first = setup.RunAsync(SetupCalls.Repair, Day, Token);
        var firstCall = await ServiceSteps.TakeAsync(refresher.Repairs, first);

        // Act: a second call waits for the gate on a thread with a counting context, and resumes when the first one ends.
        var posts = CountingSynchronizationContext.CountPostsAsync(() => setup.RunAsync(SetupCalls.Repair, Day, Token));
        firstCall.Succeed();
        await first;
        var secondCall = await ServiceSteps.TakeAsync(refresher.Repairs, posts);
        secondCall.Succeed();

        // Assert
        (await posts).ShouldBe(0);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;
}
