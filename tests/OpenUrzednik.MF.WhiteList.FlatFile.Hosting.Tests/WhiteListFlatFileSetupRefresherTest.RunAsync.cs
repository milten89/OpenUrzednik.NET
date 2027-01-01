using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.Core;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileSetupRefresherTest
{
    private static readonly DateOnly Day = new(2019, 11, 21);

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
        var first = setup.RunAsync(Repair, Day, Token);
        var firstCall = await ServiceSteps.TakeAsync(refresher.Repairs, first);

        // Act: a second call waits for the gate on a thread with a counting context, and resumes when the first one ends.
        var posts = CountingSynchronizationContext.CountPostsAsync(() => setup.RunAsync(Repair, Day, Token));
        firstCall.Succeed();
        await first;
        var secondCall = await ServiceSteps.TakeAsync(refresher.Repairs, posts);
        secondCall.Succeed();

        // Assert
        (await posts).ShouldBe(0);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> Repair(IWhiteListFlatFileRefresher refresher,
        DateTime date, CancellationToken cancellationToken)
        => refresher.RepairAsync(date, cancellationToken);
}
