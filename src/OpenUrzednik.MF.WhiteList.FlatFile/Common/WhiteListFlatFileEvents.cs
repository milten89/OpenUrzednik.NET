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
}
