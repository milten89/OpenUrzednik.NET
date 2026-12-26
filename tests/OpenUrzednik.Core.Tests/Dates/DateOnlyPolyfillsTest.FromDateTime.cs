// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/DateOnlyTests.cs
// .NET's tests of DateOnly.FromDateTime, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/DateOnlyTests.cs: the FromDateTime parts of DateTimeConversionTest,
// for every DateTimeKind and a time of day), plus the polyfill's own contract on .NET Framework, where DateOnly is DateTime: the time
// and the kind are dropped, as .NET's DateOnly has neither. On net472 they run src/Dates/Polyfills/DateOnlyPolyfills.cs (through
// OpenUrzednik.Dates.TestHost), on .NET the BCL's member.
#if !NET
using OpenUrzednik.Dates;

#endif
using Shouldly;

namespace OpenUrzednik.Core.Tests.Dates;

public partial class DateOnlyPolyfillsTest
{
    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    public void FromDateTime_AnyKindAndTime_KeepsTheDate(DateTimeKind kind)
    {
        // Arrange
        var dateTime = new DateTime(2026, 12, 25, 23, 59, 59, kind);

        // Act
        var dateOnly = DateOnly.FromDateTime(dateTime);

        // Assert
        dateOnly.Year.ShouldBe(dateTime.Year);
        dateOnly.Month.ShouldBe(dateTime.Month);
        dateOnly.Day.ShouldBe(dateTime.Day);
        dateOnly.DayNumber.ShouldBe((int)(dateTime.Ticks / TimeSpan.TicksPerDay));
    }

    [Fact]
    public void FromDateTime_Today_KeepsTheDate()
    {
        // Arrange: a day as DateTime.Today gives it (midnight, DateTimeKind.Local), on a fixed date
        var today = new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Local);

        // Act
        var dateOnly = DateOnly.FromDateTime(today);

        // Assert
        dateOnly.Year.ShouldBe(today.Year);
        dateOnly.Month.ShouldBe(today.Month);
        dateOnly.Day.ShouldBe(today.Day);
    }

#if !NET
    [Fact]
    public void FromDateTime_TimeAndKind_ReturnsUnspecifiedMidnight()
    {
        // Act
        var dateOnly = DateOnly.FromDateTime(new DateTime(2026, 12, 25, 23, 59, 59, DateTimeKind.Utc));

        // Assert
        dateOnly.ShouldBe(new DateTime(2026, 12, 25));
        dateOnly.Kind.ShouldBe(DateTimeKind.Unspecified);
    }
#endif
}
