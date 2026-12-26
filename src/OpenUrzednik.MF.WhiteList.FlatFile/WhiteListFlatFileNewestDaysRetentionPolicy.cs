namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The default retention policy (ADR-0027): keeps the newest days when a new newest day arrives, and nothing else. It trims only when
/// the added day is newer than every other stored day, and then keeps the <c>maxDays</c> newest (the added day among them); a restored
/// older day, or a refresh with nothing to import, deletes nothing.
/// </summary>
/// <remarks>
/// <para>
/// Days are compared by their date only. With the defaults (<see cref="WhiteListFlatFileOptions.HotCacheMaxDays"/> 2) and a hot store
/// of [11.12, 10.12]: restoring 07.12 gives [11.12, 10.12, 07.12], restoring 06.12 gives [11.12, 10.12, 07.12, 06.12], and the refresh
/// of 12.12 gives [12.12, 11.12]. So restored days stay until the next new day arrives, about 250 MB each (on the managed heap of
/// every process with <see cref="WhiteListFlatFileMemoryStore"/>); an app that needs a cap during audits supplies its own policy.
/// </para>
/// <para>The policy is immutable and thread-safe.</para>
/// </remarks>
public sealed class WhiteListFlatFileNewestDaysRetentionPolicy : IWhiteListFlatFileRetentionPolicy
{
    private readonly int _maxDays;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileNewestDaysRetentionPolicy"/> class.
    /// </summary>
    /// <param name="maxDays">How many of the newest days stay when a new newest day arrives; at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDays"/> is less than 1.</exception>
    public WhiteListFlatFileNewestDaysRetentionPolicy(int maxDays)
    {
        if (maxDays < 1)
            throw new ArgumentOutOfRangeException(nameof(maxDays), maxDays, "The number of days kept must be at least 1.");

        _maxDays = maxDays;
    }

    /// <inheritdoc/>
    public IReadOnlyList<DateTime> SelectDaysToDelete(WhiteListFlatFileRetentionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var addedDay = context.AddedDay;
        if (addedDay is null)
            return [];

        // The other stored days, each date once (midnight); none may be as new as the added day.
        var added = DateOnly.FromDateTime(addedDay.Value).ToPublicDate();
        var others = new SortedSet<DateTime>();
        foreach (var stored in context.StoredDays)
        {
            var day = DateOnly.FromDateTime(stored).ToPublicDate();
            if (day > added)
                return [];
            if (day < added)
                others.Add(day);
        }

        // The added day is the newest and stays: the maxDays - 1 newest others stay with it, the older ones go.
        var kept = _maxDays - 1;
        var deleted = new List<DateTime>();
        foreach (var day in others.Reverse())
        {
            if (kept > 0)
                kept--;
            else
                deleted.Add(day);
        }

        return deleted;
    }
}
