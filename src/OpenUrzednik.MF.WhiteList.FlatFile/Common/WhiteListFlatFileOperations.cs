using OpenUrzednik.Http.Infrastructure;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// Starts the operations of the flat file's local checks (ADR-0025, ADR-0027): a span and, while the metric is enabled, the shared
/// <c>openurzednik.client.operation.duration</c> measurement, as <see cref="RestRequestExecutor.StartOperation"/> does for an HTTP
/// operation, but without the <c>server.*</c> tags: a check sends no request.
/// </summary>
internal sealed class WhiteListFlatFileOperations(ClientTelemetry telemetry, TimeProvider timeProvider)
{
    /// <summary>The logger, trace source and metrics, with the defaults resolved.</summary>
    internal ClientTelemetry Telemetry => telemetry;

    /// <summary>Starts an operation named <paramref name="operationName"/>, a span name <c>mf_white_list_flat_file.&lt;area&gt;.&lt;operation&gt;</c>.</summary>
    internal OperationScope StartOperation(string operationName)
    {
        var span = telemetry.TraceSource.StartSpan(operationName);
        var metrics = telemetry.Metrics;
        if (metrics.IsEnabled(OperationMeasurement.InstrumentName))
        {
            return new OperationScope(span, new OperationMeasurement(operationName, WhiteListFlatFileConnection.ProviderName, serverAddress: null,
                serverPort: null, metrics, timeProvider));
        }

        // Only a recording span needs to know whether the operation completed (to mark it failed); a span nobody records costs nothing.
        return span.IsRecording ? new OperationScope(span, new OperationCompletion()) : new OperationScope(span);
    }
}
