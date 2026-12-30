namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// A clock that stays on the data set's day (10:00 UTC: 11:00 or, in summer, 12:00 in Warsaw), so both sides of the library comparison (#465)
/// accept the day whenever the run happens: PolishOpenData.BialaLista.Offline refuses a day more than 30 days before its today, and the
/// package's download client (and the refresher through it) checks the day against its own today too. The verifier reads its clock only
/// for its metrics, so it keeps the default one.
/// </summary>
/// <param name="day">The data set's day.</param>
internal sealed class FixedTimeProvider(DateOnly day) : TimeProvider
{
    private readonly DateTimeOffset _now = new(day.Year, day.Month, day.Day, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
}
