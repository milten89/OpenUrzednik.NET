// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Diagnostics.Process/tests/ProcessWaitingTests.cs
// .NET's tests of Process.WaitForExitAsync(CancellationToken), ported from dotnet/runtime
// (src/libraries/System.Diagnostics.Process/tests/ProcessWaitingTests.cs: WaitForExitAsync_NotDirected_ThrowsInvalidOperationException,
// CurrentProcess_WaitAsyncNeverCompletes, SingleProcess_TryWaitAsyncMultipleTimesBeforeCompleting and
// WaitForExitAsync_AfterProcessExit_ShouldConsumeOutputDataReceived). .NET's start a copy of the test host through RemoteExecutor; these
// start the system's ping or sleep (a long process) and echo (a short one) instead. On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using System.Diagnostics;
using System.Runtime.InteropServices;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    private const int WaitInMS = 30 * 1000;

    [Fact]
    public async Task WaitForExitAsync_NoProcess_ThrowsInvalidOperationException()
    {
        // Arrange
        using var process = new Process();

        // Act & Assert
        await Should.ThrowAsync<InvalidOperationException>(() => process.WaitForExitAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task WaitForExitAsync_CurrentProcess_NeverCompletes(int milliseconds)
    {
        // Arrange
        var clock = new FakeTimeProvider();
        using var cts = TimeProviderCancellation.CreateSource(clock, TimeSpan.FromMilliseconds(milliseconds));
        var token = cts.Token;
        using var process = Process.GetCurrentProcess();

        // Act
        var exception = await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            var wait = process.WaitForExitAsync(token);
            clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
            await wait;
        });

        // Assert
        exception.CancellationToken.ShouldBe(token);
        process.HasExited.ShouldBeFalse();
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The test reads the status of the tasks WaitForExitAsync returns before awaiting them, as .NET's test does; each is awaited before the process is disposed.")]
    public async Task WaitForExitAsync_LongProcess_WaitsUntilItIsKilled()
    {
        // Arrange
        using var process = StartLongProcess();
        try
        {
            for (var i = 0; i < 2; i++)
            {
                var canceled = new CancellationToken(canceled: true);
                var canceledTask = process.WaitForExitAsync(canceled);
                canceledTask.Status.ShouldBe(TaskStatus.Canceled);
                (await Should.ThrowAsync<OperationCanceledException>(() => canceledTask)).CancellationToken.ShouldBe(canceled);
                process.HasExited.ShouldBeFalse();
            }

            using (var cts = new CancellationTokenSource())
            {
                var token = cts.Token;
                var pending = process.WaitForExitAsync(token);
                await cts.CancelAsync();
                (await Should.ThrowAsync<OperationCanceledException>(() => pending)).CancellationToken.ShouldBe(token);
                process.HasExited.ShouldBeFalse();
            }

            // The real clock: a limit on the wait for a real process to exit.
            using var timeout = TimeProviderCancellation.CreateSource(TimeProvider.System, TimeSpan.FromMilliseconds(WaitInMS));
            var wait = process.WaitForExitAsync(timeout.Token);

            // Act
            process.Kill();
            await wait;

            // Assert
            process.HasExited.ShouldBeTrue();
            process.WaitForExitAsync(TestContext.Current.CancellationToken).Status.ShouldBe(TaskStatus.RanToCompletion);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
        }
    }

    [Fact]
    public async Task WaitForExitAsync_AfterProcessExit_ConsumesTheOutput()
    {
        // Arrange
        using var process = CreateProcess(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "cmd.exe" : "echo", RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "/c echo test" : "test");
        var linesReceived = 0;
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
                Interlocked.Increment(ref linesReceived);
        };
        process.Start().ShouldBeTrue();
        while (!process.HasExited)
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);

        process.BeginOutputReadLine();

        // Act
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Assert
        linesReceived.ShouldBe(1);
    }

    private static Process StartLongProcess()
    {
        var process = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? CreateProcess("ping.exe", "-n 120 127.0.0.1") : CreateProcess("sleep", "120");
        process.Start();
        process.BeginOutputReadLine();
        return process;
    }

    private static Process CreateProcess(string fileName, string arguments) => new()
    {
        StartInfo = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        },
    };
}
