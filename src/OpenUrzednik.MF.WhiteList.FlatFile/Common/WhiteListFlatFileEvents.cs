using OpenUrzednik.Core.Telemetry;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// The MF White List flat file's own log events, built from <see cref="WhiteListFlatFileLogEvents"/>. The HTTP events are in
/// <c>RestLogEvents</c>.
/// </summary>
internal static class WhiteListFlatFileEvents
{
    internal static readonly OpenUrzednikEventId ValidationFailed = new(WhiteListFlatFileLogEvents.ValidationFailed, nameof(WhiteListFlatFileLogEvents.ValidationFailed));
    internal static readonly OpenUrzednikEventId FileRejected = new(WhiteListFlatFileLogEvents.FileRejected, nameof(WhiteListFlatFileLogEvents.FileRejected));
    internal static readonly OpenUrzednikEventId DayNotFound = new(WhiteListFlatFileLogEvents.DayNotFound, nameof(WhiteListFlatFileLogEvents.DayNotFound));
    internal static readonly OpenUrzednikEventId StoreFailed = new(WhiteListFlatFileLogEvents.StoreFailed, nameof(WhiteListFlatFileLogEvents.StoreFailed));
    internal static readonly OpenUrzednikEventId StoredDayDamaged = new(WhiteListFlatFileLogEvents.StoredDayDamaged, nameof(WhiteListFlatFileLogEvents.StoredDayDamaged));
    internal static readonly OpenUrzednikEventId ArchiveDamaged = new(WhiteListFlatFileLogEvents.ArchiveDamaged, nameof(WhiteListFlatFileLogEvents.ArchiveDamaged));
    internal static readonly OpenUrzednikEventId DamagedDayImported = new(WhiteListFlatFileLogEvents.DamagedDayImported, nameof(WhiteListFlatFileLogEvents.DamagedDayImported));
    internal static readonly OpenUrzednikEventId ArchiveLayoutAccepted = new(WhiteListFlatFileLogEvents.ArchiveLayoutAccepted, nameof(WhiteListFlatFileLogEvents.ArchiveLayoutAccepted));
}
