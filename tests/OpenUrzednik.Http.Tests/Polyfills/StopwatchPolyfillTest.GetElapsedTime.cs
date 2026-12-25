// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: .NET's tests have no case for Stopwatch.GetElapsedTime(long) (TimeProviderTests only compare it with TimeProvider).
// Stopwatch.GetElapsedTime(long): .NET's tests have no case for it (TimeProviderTests only compare it with TimeProvider), so this
// checks the conversion of dotnet/runtime's Stopwatch.cs it ports: a timestamp one Frequency ago is at least a second ago. On net472
// it runs src/Polyfills/CollectionAndDiagnosticsPolyfills.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using System.Diagnostics;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class StopwatchPolyfillTest
{
    [Fact]
    public void GetElapsedTime_TimestampOneFrequencyAgo_ReturnsAtLeastASecond()
    {
        // Arrange
        var startingTimestamp = Stopwatch.GetTimestamp() - Stopwatch.Frequency;

        // Act
        var elapsed = Stopwatch.GetElapsedTime(startingTimestamp);

        // Assert
        elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(1));
        elapsed.ShouldBeLessThan(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void GetElapsedTime_CurrentTimestamp_ReturnsNoNegativeTime()
    {
        // Arrange
        var startingTimestamp = Stopwatch.GetTimestamp();

        // Act
        var elapsed = Stopwatch.GetElapsedTime(startingTimestamp);

        // Assert
        elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.Zero);
    }
}
