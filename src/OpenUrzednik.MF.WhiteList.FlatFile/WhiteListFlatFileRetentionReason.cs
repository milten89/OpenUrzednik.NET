using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Why the refresher asks a retention policy (<see cref="WhiteListFlatFileRetentionContext.Reason"/>, ADR-0027). The values start at
/// 1, so <see langword="default"/>(<see cref="WhiteListFlatFileRetentionReason"/>) is no reason.
/// </summary>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "The values start at 1 on purpose, as the summary says: default(WhiteListFlatFileRetentionReason) is no reason, and a None member would be a reason the refresher never gives.")]
public enum WhiteListFlatFileRetentionReason
{
    /// <summary>After <see cref="WhiteListFlatFileRefresher.RefreshAsync(DateTime, CancellationToken)"/>: the day was downloaded or
    /// restored, or the hot store had it already.</summary>
    Refresh = 1,

    /// <summary>After <see cref="WhiteListFlatFileRefresher.RestoreAsync(DateTime, CancellationToken)"/>: a day restored from the cold
    /// cache, e.g. for an audit of a past day.</summary>
    Restore = 2,
}
