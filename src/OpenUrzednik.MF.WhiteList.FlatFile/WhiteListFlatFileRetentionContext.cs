namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What <see cref="WhiteListFlatFileRefresher"/> tells a retention policy (ADR-0027): the days the hot store lists after the import,
/// the day just imported and why. The refresher creates it for each call; the public constructor lets an app unit-test its own
/// <see cref="IWhiteListFlatFileRetentionPolicy"/>. Minor versions may add members, as <c>init</c> properties, never as constructor
/// parameters (ADR-0029).
/// </summary>
public sealed record WhiteListFlatFileRetentionContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileRetentionContext"/> class, as the refresher does after an import.
    /// </summary>
    /// <param name="storedDays">The days the hot store lists after the import.</param>
    /// <param name="addedDay">The day just imported, or <see langword="null"/> when nothing was imported.</param>
    /// <param name="reason">Why the refresher asks.</param>
    /// <exception cref="ArgumentNullException"><paramref name="storedDays"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> isn't a defined value.</exception>
    public WhiteListFlatFileRetentionContext(IReadOnlyList<DateTime> storedDays, DateTime? addedDay, WhiteListFlatFileRetentionReason reason)
    {
        ArgumentNullException.ThrowIfNull(storedDays);
        if (!Enum.IsDefined(reason))
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "Invalid MF White List flat file retention reason.");

        StoredDays = storedDays;
        AddedDay = addedDay;
        Reason = reason;
    }

    /// <summary>Gets the days the hot store lists after the import, oldest first, as the store returned them.</summary>
    public IReadOnlyList<DateTime> StoredDays { get; }

    /// <summary>Gets the day just imported (midnight, <see cref="DateTimeKind.Unspecified"/>), or <see langword="null"/> when the hot
    /// store had the day already and nothing was imported. The refresher never deletes it.</summary>
    public DateTime? AddedDay { get; }

    /// <summary>Gets why the refresher asks: after a refresh or after a restore.</summary>
    public WhiteListFlatFileRetentionReason Reason { get; }

    /// <summary>Determines whether another context has the same days in the same order, day and reason.</summary>
    /// <param name="other">The context to compare with.</param>
    /// <returns><see langword="true"/> when every value is equal.</returns>
    public bool Equals(WhiteListFlatFileRetentionContext? other)
        => other is not null
           && AddedDay == other.AddedDay
           && Reason == other.Reason
           && StoredDays.SequenceEqual(other.StoredDays);

    /// <inheritdoc/>
    public override int GetHashCode() => (AddedDay, Reason, StoredDays.Count).GetHashCode();
}
