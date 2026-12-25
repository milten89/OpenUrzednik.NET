// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/DateOnlyTests.cs
// .NET's tests of DateOnly.DayNumber, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/DateOnlyTests.cs: MinMaxValuesTest and the day numbers of
// AddDaysTest). On net472 they run src/Dates/Polyfills/DateOnlyPolyfills.cs (through OpenUrzednik.Dates.TestHost), where DateOnly is
// DateTime, on .NET the BCL's member.
#if !NET
using OpenUrzednik.Dates;

#endif
using Shouldly;

namespace OpenUrzednik.Core.Tests.Dates;

public partial class DateOnlyPolyfillsTest
{
    [Fact]
    public void DayNumber_MinAndMaxValue_ReturnsTheFirstAndLastDay()
    {
        // Act
        var min = DateOnly.MinValue.DayNumber;
        var max = DateOnly.MaxValue.DayNumber;

        // Assert
        min.ShouldBe(0);
        max.ShouldBe(3652058);
    }

    [Fact]
    public void DayNumber_DaysAdded_CountsThem()
    {
        // Act
        var one = DateOnly.MinValue.AddDays(1).DayNumber;
        var hundredAndTwo = DateOnly.MinValue.AddDays(102).DayNumber;
        var beforeMax = DateOnly.MaxValue.AddDays(-1).DayNumber;

        // Assert
        one.ShouldBe(1);
        hundredAndTwo.ShouldBe(102);
        beforeMax.ShouldBe(3652057);
    }
}
