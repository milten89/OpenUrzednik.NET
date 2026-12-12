namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Names for connecting the MF White List flat-file package to logging, tracing and metrics (ADR-0025).
/// </summary>
public static class WhiteListFlatFileTelemetry
{
    /// <summary>
    /// The <c>ActivitySource</c> name for MF White List flat-file spans, e.g. for <c>AddSource</c> in OpenTelemetry or
    /// <c>ActivityTraceSource.GetShared</c> in <c>OpenUrzednik.Diagnostics</c>.
    /// It is also the <c>Meter</c> name, for <c>AddMeter</c> in OpenTelemetry or <c>MeterMetrics.GetShared</c>.
    /// It is also the logger category prefix: <c>CreateOpenUrzednikLogger&lt;TClient&gt;</c> in <c>OpenUrzednik.Extensions.Logging</c>
    /// uses the type's full type name, which starts with it. Span names start with <c>mf_white_list_flat_file.</c>.
    /// </summary>
    public const string SourceName = "OpenUrzednik.MF.WhiteList.FlatFile";
}
