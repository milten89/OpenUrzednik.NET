// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/tests/System/TimeProviderTests.cs
// .NET's tests of Task.Delay(TimeSpan, TimeProvider, CancellationToken), ported from dotnet/runtime
// (src/libraries/Common/tests/System/TimeProviderTests.cs: RunDelayTests, which on .NET
// Framework runs the same call as TestCommon's polyfill, TimeProviderTaskExtensions.Delay), with TimeProvider.System and a
// FakeTimeProvider. On net472 they run tests/OpenUrzednik.TestCommon/Polyfills/AsyncPolyfills.cs, on .NET the BCL's member.
using Microsoft.Extensions.Time.Testing;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class CancellationPolyfillsTest
{
    public static TheoryData<bool> FakeProvider => new() { false, true };

    [Theory]
    [MemberData(nameof(FakeProvider))]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The overload without a token is one of the cases .NET's test covers.")]
    public async Task Delay_ZeroDelay_RunsToCompletion(bool fake)
    {
        // Arrange
        TimeProvider provider = fake ? new FakeTimeProvider() : TimeProvider.System;
        using var cts = new CancellationTokenSource();

        // Act
        var task1 = Task.Delay(TimeSpan.Zero, provider);
        var task2 = Task.Delay(TimeSpan.Zero, provider, cts.Token);
        await Task.WhenAll(task1, task2);

        // Assert
        task1.Status.ShouldBe(TaskStatus.RanToCompletion);
        task2.Status.ShouldBe(TaskStatus.RanToCompletion);
    }

    [Theory]
    [MemberData(nameof(FakeProvider))]
    public async Task Delay_CancelledToken_IsCanceled(bool fake)
    {
        // Arrange
        TimeProvider provider = fake ? new FakeTimeProvider() : TimeProvider.System;

        // Act
        var task = Task.Delay(TimeSpan.Zero, provider, new CancellationToken(true));

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => task);
        task.Status.ShouldBe(TaskStatus.Canceled);
    }

    [Theory]
    [MemberData(nameof(FakeProvider))]
    public async Task Delay_LongDelay_IsNotCompletedSoon(bool fake)
    {
        // Arrange
        TimeProvider provider = fake ? new FakeTimeProvider() : TimeProvider.System;

        // Act
        var task = Task.Delay(TimeSpan.FromMilliseconds(20000), provider, TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        // Assert
        task.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public void Delay_FakeTimeAdvanced_Completes()
    {
        // Arrange
        var provider = new FakeTimeProvider();
        var task = Task.Delay(TimeSpan.FromSeconds(10), provider, TestContext.Current.CancellationToken);

        // Act
        provider.Advance(TimeSpan.FromSeconds(10));

        // Assert
        task.Status.ShouldBe(TaskStatus.RanToCompletion);
    }

    [Fact]
    public void Delay_NullTimeProvider_ThrowsBeforeReturningATask()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = Task.Delay(TimeSpan.Zero, null!, TestContext.Current.CancellationToken); });
    }
}
