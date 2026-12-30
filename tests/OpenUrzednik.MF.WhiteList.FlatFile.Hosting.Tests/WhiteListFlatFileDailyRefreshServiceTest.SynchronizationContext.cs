using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// The service awaits with ConfigureAwait(false), so it never resumes on the context of the thread that started it: a host whose
// thread has one (a UI or classic ASP.NET one) would deadlock otherwise. Each test starts the service on a thread with a counting
// context (StartOnContextAsync) at the point where one await is still open on that thread, then lets the service run on and stops it; the
// count stays 0.
public sealed partial class WhiteListFlatFileDailyRefreshServiceTest
{
    [Fact]
    public async Task ExecuteAsync_CallerSynchronizationContextWhileRefreshing_NeverResumesOnIt()
    {
        // Arrange: the refresh time has passed, so the first attempt starts on the caller's thread and its refresher call stays open.
        var context = await StartOnContextAsync(Noon);

        // Act
        (await NextCallAsync()).Succeed();
        await NextTimerAsync();
        await StopOnContextAsync();

        // Assert
        context.Posts.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_CallerSynchronizationContextWhileWaiting_NeverResumesOnIt()
    {
        // Arrange: 00:00 in Warsaw, so the first wait starts on the caller's thread.
        var context = await StartOnContextAsync(new DateTimeOffset(2019, 11, 20, 23, 0, 0, TimeSpan.Zero));

        // Act
        await WaitOutAsync(TimeSpan.FromMinutes(5));
        await NextCallAsync();
        await StopOnContextAsync();

        // Assert
        context.Posts.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_CallerSynchronizationContextWhileDisposingTheScope_NeverResumesOnIt()
    {
        // Arrange: the refresher answers at once and its disposal stays open, so the attempt waits for it on the caller's thread.
        var disposal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = await StartOnContextAsync(Noon, services => services.AddScoped<IWhiteListFlatFileRefresher>(_ => new AsyncDisposedRefresher(disposal.Task)));

        // Act
        disposal.SetResult(true);
        await NextTimerAsync();
        await StopOnContextAsync();

        // Assert
        context.Posts.ShouldBe(0);
    }
}
