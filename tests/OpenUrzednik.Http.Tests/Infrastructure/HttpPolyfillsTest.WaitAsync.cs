// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Threading.Tasks.Tests/System.Runtime.CompilerServices/TaskAwaiterTests.cs
// Task<T>.WaitAsync(CancellationToken): the Task<int> token-only rows of .NET's ConfigureAwait_CanceledAndTimedOut_AlreadyCompleted_UsesTaskResult,
// ConfigureAwait_TimeoutOrCanceled_Throws and ConfigureAwait_NoCancellationOrTimeoutOccurs_Success (there with a timeout of a day as
// well), ported from dotnet/runtime (TaskAwaiterTests.cs). ConfigureAwait_InvalidTimeout_Throws has no token-only row. The tests after
// them are the project's own: the source task's fault or cancellation reaching the caller while the wait is pending (the polyfill's
// continuation, .NET's completion action), and, without NET only, the release of the token registration when the task completes first (as
// .NET's Cleanup does) and the observation of a later fault of the abandoned task (HttpPolyfills.cs, http.md), which .NET's WaitAsync
// doesn't do.
using Shouldly;

#if !NET
using System.Runtime.CompilerServices;
#endif

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpPolyfillsTest
{
    [Fact]
    public async Task WaitAsync_AlreadyCompleted_UsesTaskResult()
    {
        // Act
        var result = await WaitAsync(Task.FromResult(42), new CancellationToken(true));

        // Assert
        result.ShouldBe(42);
        await Should.ThrowAsync<FormatException>(() => WaitAsync(Task.FromException<int>(new FormatException()), new CancellationToken(true)));
        await Should.ThrowAsync<TaskCanceledException>(() => WaitAsync(Task.FromCanceled<int>(new CancellationToken(true)), new CancellationToken(true)));
    }

    [Fact]
    public async Task WaitAsync_TokenCancelled_ThrowsTaskCanceledWhileTheTaskRuns()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<int>();
        var task = WaitAsync(tcs.Task, cts.Token);
        var completedEarly = task.IsCompleted;

        // Act
        await cts.CancelAsync();

        // Assert
        completedEarly.ShouldBeFalse();
        var exception = await Should.ThrowAsync<TaskCanceledException>(() => task);
        exception.CancellationToken.ShouldBe(cts.Token);
        tcs.Task.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task WaitAsync_TokenCancelledBefore_ThrowsTaskCanceled()
    {
        // Arrange
        var tcs = new TaskCompletionSource<int>();

        // Act & Assert
        await Should.ThrowAsync<TaskCanceledException>(() => WaitAsync(tcs.Task, new CancellationToken(true)));
    }

    [Fact]
    public async Task WaitAsync_TaskCompletesLater_ReturnsItsResult()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<int>();

        // Act
        var task = WaitAsync(tcs.Task, cts.Token);
        var completedEarly = task.IsCompleted;
        tcs.SetResult(42);

        // Assert
        completedEarly.ShouldBeFalse();
        (await task).ShouldBe(42);
    }

    [Fact]
    public async Task WaitAsync_NoCancellableToken_ReturnsTheTaskItself()
    {
        // Arrange
        var tcs = new TaskCompletionSource<int>();

        // Act
        var task = WaitAsync(tcs.Task, CancellationToken.None);
        tcs.SetResult(42);

        // Assert
        task.ShouldBeSameAs(tcs.Task);
        (await task).ShouldBe(42);
    }

    [Fact]
    public async Task WaitAsync_TaskFaultsLater_ThrowsItsException()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<int>();
        var exception = new FormatException();
        var task = WaitAsync(tcs.Task, cts.Token);

        // Act
        tcs.SetException(exception);

        // Assert
        (await Should.ThrowAsync<FormatException>(() => task)).ShouldBeSameAs(exception);
    }

    [Fact]
    public async Task WaitAsync_TaskCancelledLater_ThrowsWithTheTasksToken()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        using var taskCts = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<int>();
        var task = WaitAsync(tcs.Task, cts.Token);
        await taskCts.CancelAsync();

        // Act
        var set = tcs.TrySetCanceled(taskCts.Token);

        // Assert
        set.ShouldBeTrue();
        var thrown = await Should.ThrowAsync<TaskCanceledException>(() => task);
        thrown.CancellationToken.ShouldBe(taskCts.Token);
        cts.IsCancellationRequested.ShouldBeFalse();
    }

#if !NET
    // The project's addition (HttpPolyfills.cs, http.md): .NET's own WaitAsync leaves the abandoned task's later fault unobserved, so
    // this test runs only against the polyfill. A control task faults unobserved in the same way, so the test can tell that the
    // finalizers ran: it fails, rather than passes vacuously, if they never report the control.
    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S1215:\"GC.Collect\" should not be called", Justification = "Only a collection runs the finalizer that reports an unobserved task exception.")]
    public void WaitAsync_TokenCancelledThenTaskFaults_ObservesTheFault()
    {
        // Arrange
        var reported = new List<string>();
        EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
        {
            lock (reported)
                reported.AddRange(e.Exception.InnerExceptions.Select(inner => inner.Message).Where(message => message is AbandonedReadMessage or ControlMessage));
        };
        TaskScheduler.UnobservedTaskException += handler;

        try
        {
            // Act
            AbandonThenFault();
            FaultUnobserved();
            for (var attempt = 0; attempt < 20 && !HasControl(reported); attempt++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= handler;
        }

        // Assert
        lock (reported)
        {
            reported.ShouldContain(ControlMessage, "the finalizers never reported the control task, so the test proves nothing");
            reported.ShouldNotContain(AbandonedReadMessage);
        }

        static bool HasControl(List<string> reported)
        {
            lock (reported)
                return reported.Contains(ControlMessage);
        }
    }

    // The project's own: when the task completes first, the wait unregisters from the token (CancellationPromise's Dispose of its
    // registration, as .NET's Cleanup does), so a long-lived token doesn't keep the wait alive.
    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S1215:\"GC.Collect\" should not be called", Justification = "Only a collection shows whether the token still holds the wait.")]
    public void WaitAsync_TaskCompletesFirst_ReleasesTheTokenRegistration()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        var wait = CompleteBeforeTheToken(cts.Token);
        for (var attempt = 0; attempt < 5 && wait.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        // Assert
        wait.IsAlive.ShouldBeFalse("the token's registration still holds the completed wait");
        GC.KeepAlive(cts);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompleteBeforeTheToken(CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<int>();
        var wait = WaitAsync(tcs.Task, cancellationToken);
        tcs.SetResult(42);
        wait.Result.ShouldBe(42);
        return new WeakReference(wait);
    }

    // Not inlined, so no local of the test keeps the tasks alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AbandonThenFault()
    {
        using var cts = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<int>();
        var wait = WaitAsync(tcs.Task, cts.Token);
        cts.Cancel();
        Should.Throw<TaskCanceledException>(() => wait.GetAwaiter().GetResult());
        tcs.SetException(new InvalidOperationException(AbandonedReadMessage));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FaultUnobserved()
    {
        var tcs = new TaskCompletionSource<int>();
        tcs.SetException(new InvalidOperationException(ControlMessage));
    }

    // Messages no other test uses, so the handler ignores what other tests leave unobserved.
    private const string AbandonedReadMessage = "HttpPolyfillsTest: the abandoned read faulted.";

    private const string ControlMessage = "HttpPolyfillsTest: the control task faulted.";
#endif
}
