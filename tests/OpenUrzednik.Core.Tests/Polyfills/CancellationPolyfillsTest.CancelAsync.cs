// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Threading.Tasks.Tests/CancellationTokenTests.cs
// .NET's tests of CancellationTokenSource.CancelAsync, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Threading.Tasks.Tests/CancellationTokenTests.cs:
// CancellationTokenSource_CancelAsync_NoRegistrations_CallbackCompletesImmediately, and the disposed source of CancelAsync's code).
// CancellationTokenSource_CancelAsync_CallbacksInvokedAsynchronously and _AllCallbacksInvoked need callbacks on another thread, which
// TestCommon's polyfill doesn't do (see its header): they run on .NET only. On net472 the others run
// tests/OpenUrzednik.TestCommon/Polyfills/AsyncPolyfills.cs, on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class CancellationPolyfillsTest
{
    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The test reads the status of the task CancelAsync returns before awaiting it.")]
    public async Task CancelAsync_NoRegistrations_CompletesImmediately()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        using var withRemovedRegistration = new CancellationTokenSource();
        RemoveRegistration(withRemovedRegistration.Token.Register(() => { }));

        // Act
        var task = cts.CancelAsync();
        var secondTask = withRemovedRegistration.CancelAsync();

        // Assert
        task.Status.ShouldBe(TaskStatus.RanToCompletion);
        cts.IsCancellationRequested.ShouldBeTrue();
        secondTask.Status.ShouldBe(TaskStatus.RanToCompletion);
        withRemovedRegistration.IsCancellationRequested.ShouldBeTrue();
        await Task.WhenAll(task, secondTask);
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The disposed source is the case under test.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The source must be disposed before the call under test.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The test reads the status of the task CancelAsync returns before awaiting it.")]
    public async Task CancelAsync_DisposedSource_ReturnsAFaultedTask()
    {
        // Arrange
        var cts = new CancellationTokenSource();
        cts.Dispose();

        // Act
        var task = cts.CancelAsync();

        // Assert
        task.IsFaulted.ShouldBeTrue();
        await Should.ThrowAsync<ObjectDisposedException>(() => task);
    }

    [Fact]
    public async Task CancelAsync_Registration_RunsIt()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var invoked = 0;
        cts.Token.Register(() => Interlocked.Increment(ref invoked));

        // Act
        await cts.CancelAsync();

        // Assert
        invoked.ShouldBe(1);
        cts.IsCancellationRequested.ShouldBeTrue();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The helper removes the registration its caller just made, as .NET's test does.")]
    private static void RemoveRegistration(CancellationTokenRegistration registration) => registration.Dispose();

#if NET
    [Fact]
    public async Task CancelAsync_BlockingCallback_RunsItAsynchronously()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        using var mres = new ManualResetEventSlim();
        cts.Token.Register(mres.Wait);

        // Act
        var task = cts.CancelAsync();

        // Assert
        task.IsCompleted.ShouldBeFalse();
        cts.IsCancellationRequested.ShouldBeTrue();
        cts.CancelAsync().Status.ShouldBe(TaskStatus.RanToCompletion);
        mres.Set();
        await task;
    }
#endif
}
