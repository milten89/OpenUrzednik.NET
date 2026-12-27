namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What <see cref="WhiteListFlatFileRefresher"/> tells a retention policy (ADR-0027): the days the hot store lists after the import,
/// the day just imported and why. Only the refresher creates it; minor versions may add members (ADR-0029).
/// </summary>
public sealed class WhiteListFlatFileRetentionContext
{
    internal WhiteListFlatFileRetentionContext(IReadOnlyList<DateTime> storedDays, DateTime? addedDay, WhiteListFlatFileRetentionReason reason)
    {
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
}
