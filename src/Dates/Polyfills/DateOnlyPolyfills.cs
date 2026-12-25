// Matches the semantics of dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e (src/libraries/System.Private.CoreLib/src/System/
// DateOnly.cs): DateOnly.FromDateTime keeps the day of DateTime.Ticks / TimeSpan.TicksPerDay (DayNumberFromDateTime) and drops the
// time and the kind; DayNumber is that day count. On netstandard2.0 DateOnly is DateTime itself, so FromDateTime returns that day's
// midnight with DateTimeKind.Unspecified. tests/OpenUrzednik.Core.Tests/Dates/DateOnlyPolyfillsTest.*.cs runs .NET's tests of both.
#if !NET
namespace OpenUrzednik.Dates;

/// <summary>
/// On netstandard2.0, <c>DateOnly</c> is an alias for <see cref="DateTime"/> (see <c>Dates.props</c>, ADR-0005).
/// These members give it the <c>DateOnly</c> API the code uses, so call sites need no <c>#if</c>.
/// </summary>
internal static class DateOnlyPolyfills
{
    extension(DateTime)
    {
        /// <summary>The date part, with <see cref="DateTimeKind.Unspecified"/>, like <c>DateOnly.FromDateTime</c>.</summary>
        internal static DateTime FromDateTime(DateTime dateTime) => DateTime.SpecifyKind(dateTime.Date, DateTimeKind.Unspecified);
    }

    extension(DateTime date)
    {
        /// <summary>Days since 0001-01-01, like <c>DateOnly.DayNumber</c>.</summary>
        internal int DayNumber => (int)(date.Ticks / TimeSpan.TicksPerDay);
    }
}
#endif
