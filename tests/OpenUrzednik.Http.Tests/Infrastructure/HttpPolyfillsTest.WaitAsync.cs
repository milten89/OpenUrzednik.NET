// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/tests/System/TimeProviderTests.cs
// Task<T>.WaitAsync(CancellationToken): the token-only cases of .NET's RunWaitAsyncTests, ported from dotnet/runtime
// (src/libraries/Common/tests/System/TimeProviderTests.cs, which runs them on .NET Framework
// against Microsoft.Bcl.TimeProvider's WaitAsync, the one the polyfill calls).
using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpPolyfillsTest
{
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
    public async Task WaitAsync_TokenCancelled_ThrowsTaskCanceledWhileTheTaskRuns()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<int>();
        var task = WaitAsync(tcs.Task, cts.Token);

        // Act
        await cts.CancelAsync();

        // Assert
        await Should.ThrowAsync<TaskCanceledException>(() => task);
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
}
