using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;

namespace OpenUrzednik.MF.WhiteList.Common;

/// <summary>
/// The steps every MF White List client method shares: validate, GET with a display path, map to the public model, and record failures
/// on the span. The caller starts the span (its name and tags differ per method) and disposes it.
/// </summary>
/// <remarks>
/// Every request path carries an identifier (NIP, REGON, account number), so every request goes with a display path, which replaces the
/// URI in <c>url.path</c>, logs, messages and <see cref="ErrorResponseContext.RequestPath"/> (ADR-0019, ADR-0023).
/// </remarks>
internal sealed class WhiteListRequestPipeline
{
    private readonly RestRequestExecutor _connection;
    private readonly ClientTelemetry _telemetry;

    internal WhiteListRequestPipeline(RestRequestExecutor connection, ClientTelemetry telemetry)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(telemetry);

        _connection = connection;
        _telemetry = telemetry;
    }

    /// <summary>Starts one client operation: its span and its operation-duration measurement (ADR-0025).</summary>
    internal OperationScope StartOperation(string operationName) => _connection.StartOperation(operationName);

    /// <summary>
    /// Validates, requests <paramref name="path"/> and maps the whole payload.
    /// </summary>
    /// <param name="traceSpan">The span of the client method; failures are recorded on it.</param>
    /// <param name="operation">The client method name, for logs.</param>
    /// <param name="validation">The combined validation result; on failure no request is sent.</param>
    /// <param name="path">Builds the request path. Called only after validation succeeds, because it takes the validated identifiers.</param>
    /// <param name="displayPath">The route template written instead of the path (e.g. <c>search/nip/{nip}</c>), relative like the path.</param>
    /// <param name="typeInfo">Source-generated metadata of the payload.</param>
    /// <param name="map">Maps the payload to the public model; it throws <see cref="InvalidPayloadException"/> for data the model can't take.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "The one internal entry point of every client method (22 calls); each argument is a per-call value, and a parameter object would add a copy or an allocation per request (performance.md) without hiding any of them.")]
    internal async Task<OpenUrzednikResult<TModel>> GetAsync<TDto, TModel>(IOpenUrzednikSpan traceSpan, string operation, OpenUrzednikResult validation,
        Func<string> path, string displayPath, JsonTypeInfo<TDto> typeInfo, Func<TDto, TModel> map, CancellationToken cancellationToken)
    {
        if (validation.IsFailure)
        {
            if (_telemetry.Logger.IsEnabled(OpenUrzednikLogLevel.Debug))
                _telemetry.Logger.Log(OpenUrzednikLogLevel.Debug, WhiteListEvents.ValidationFailed, null, "Validation failed for {operation}", "operation", operation);
            traceSpan.RecordErrors(validation.Errors);
            return validation;
        }

        var response = await _connection.GetAsync(path(), displayPath, typeInfo, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
            traceSpan.RecordErrors(response.Errors);

        return response.Bind(dto => Map(dto, map, traceSpan));
    }

    /// <summary>
    /// Like <see cref="GetAsync{TDto, TModel}"/>, for an answer of the register that may say more than "here is the model": <paramref name="map"/>
    /// returns a success with the model, or a failure. A <see cref="WhiteListNotFoundError"/> (the register has no entity for the query,
    /// with the answer's proof, ADR-0023) is logged as <see cref="WhiteListEvents.NotOnList"/> at Debug; another failure, a rejection
    /// inside a successful answer or an inactive service, as <see cref="WhiteListEvents.QueryRejected"/> at Warning, with the operation and
    /// the API's code. Both are recorded on the span.
    /// </summary>
    /// <param name="traceSpan">The span of the client method; failures are recorded on it.</param>
    /// <param name="operation">The client method name, for logs.</param>
    /// <param name="validation">The combined validation result; on failure no request is sent.</param>
    /// <param name="path">Builds the request path. Called only after validation succeeds, because it takes the validated identifiers.</param>
    /// <param name="displayPath">The route template written instead of the path (e.g. <c>search/nip/{nip}</c>), relative like the path.</param>
    /// <param name="typeInfo">Source-generated metadata of the payload.</param>
    /// <param name="map">Maps the payload to the public model, or to the failure of the answer; it throws <see cref="InvalidPayloadException"/>
    /// for data the model can't take.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "The one internal entry point of every client method (22 calls); each argument is a per-call value, and a parameter object would add a copy or an allocation per request (performance.md) without hiding any of them.")]
    internal async Task<OpenUrzednikResult<TModel>> GetAnswerAsync<TDto, TModel>(IOpenUrzednikSpan traceSpan, string operation,
        OpenUrzednikResult validation, Func<string> path, string displayPath, JsonTypeInfo<TDto> typeInfo, Func<TDto, OpenUrzednikResult<TModel>> map,
        CancellationToken cancellationToken)
    {
        var answer = await GetAsync(traceSpan, operation, validation, path, displayPath, typeInfo, map, cancellationToken).ConfigureAwait(false);

        // No Bind: its lambda would capture traceSpan and operation, one closure per call.
        if (answer.IsFailure)
            return OpenUrzednikResult.Failure<TModel>(answer.Errors);

        var result = answer.Value;
        return result.IsSuccess ? result : AnsweredWithFailure(result, traceSpan, operation);
    }

    private OpenUrzednikResult<TModel> AnsweredWithFailure<TModel>(OpenUrzednikResult<TModel> result, IOpenUrzednikSpan traceSpan, string operation)
    {
        // The operation and the API's code, never the identifier: the query's path and the answer are kept out of logs (ADR-0023).
        var error = result.Errors[0];
        if (error is NotFoundError)
        {
            if (_telemetry.Logger.IsEnabled(OpenUrzednikLogLevel.Debug))
                _telemetry.Logger.Log(OpenUrzednikLogLevel.Debug, WhiteListEvents.NotOnList, null, "MF White List API has no entity on the list for {operation}", "operation", operation);
        }
        else
        {
            var code = (error as IWhiteListErrorCode)?.WhiteListCode;
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListEvents.QueryRejected, null, "MF White List API rejected {operation} with code {code}", "operation", operation, "code", code);
        }

        traceSpan.RecordErrors(result.Errors);
        return result;
    }

    /// <summary>
    /// Logs at Debug how many entries of a successful batch failed: not on the list, or rejected by the API. Only the operation and the
    /// counts, never an identifier (ADR-0023). Nothing is logged when every entry succeeded or Debug is off; the call itself succeeded,
    /// so nothing is recorded on the span.
    /// </summary>
    /// <param name="operation">The client method name, for logs.</param>
    /// <param name="entries">The batch's entries.</param>
    internal void LogFailedEntries(string operation, IReadOnlyList<BatchSearchEntry> entries)
    {
        if (!_telemetry.Logger.IsEnabled(OpenUrzednikLogLevel.Debug))
            return;

        var notOnList = 0;
        var rejected = 0;
        var count = entries.Count;
        for (var i = 0; i < count; i++)
        {
            var error = entries[i].Error;
            if (error is NotFoundError)
                notOnList++;
            else if (error is not null)
                rejected++;
        }

        if (notOnList == 0 && rejected == 0)
            return;

        _telemetry.Logger.Log(OpenUrzednikLogLevel.Debug, WhiteListEvents.NotOnList, null,
            "MF White List API answered {operation} with {notOnList} entries not on the list and {rejected} rejected",
            "operation", operation, "notOnList", notOnList, "rejected", rejected);
    }

    private OpenUrzednikResult<TModel> Map<TDto, TModel>(TDto dto, Func<TDto, TModel> map, IOpenUrzednikSpan traceSpan)
    {
        try
        {
            return OpenUrzednikResult.Success(map(dto));
        }
        catch (InvalidPayloadException ex)
        {
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Error, WhiteListEvents.MappingFailed, ex, "Failed to map MF White List response: {reason}", "reason", ex.Message);
            var error = new SerializationError(ex.Message);
            traceSpan.RecordError(error);
            return OpenUrzednikResult.Failure<TModel>(error);
        }
    }
}

/// <summary>
/// Thrown by mappers when a deserialized MF White List payload is missing data the model needs. Its message names the field, never a value.
/// </summary>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "Internal on purpose: the request pipeline catches it and returns a SerializationError (ADR-0002), so it never leaves the package.")]
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Internal, created only by the mappers with a message that names the missing field; the other constructors would never be called.")]
internal sealed class InvalidPayloadException(string message) : Exception(message);
