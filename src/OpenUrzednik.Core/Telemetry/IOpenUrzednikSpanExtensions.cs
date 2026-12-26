using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.Core.Telemetry;

/// <summary>
/// Records <see cref="OpenUrzednikError"/>s on an <see cref="IOpenUrzednikSpan"/>.
/// </summary>
public static class IOpenUrzednikSpanExtensions
{
    /// <summary>
    /// Marks the span as failed with the error's message and sets the OpenTelemetry <c>error.type</c> tag to <see cref="OpenUrzednikError.Code"/>.
    /// Checks both arguments for <see langword="null"/> first, then does nothing when the span isn't recording.
    /// </summary>
    /// <param name="span">Span to update.</param>
    /// <param name="error">Error to record.</param>
    /// <exception cref="ArgumentNullException"><paramref name="span"/> or <paramref name="error"/> is <see langword="null"/>.</exception>
    public static void RecordError(this IOpenUrzednikSpan span, OpenUrzednikError error)
    {
        ArgumentNullException.ThrowIfNull(span);
        ArgumentNullException.ThrowIfNull(error);

        if (!span.IsRecording) return;
        span.SetTag("error.type", error.Code);
        span.SetStatus(OpenUrzednikSpanStatus.Error, error.Message);
    }

    /// <summary>
    /// Sets the <c>error.type</c> tag to the first error's code, adds an <c>error</c> event with the <c>error.type</c> tag per error,
    /// and marks the span as failed: with the error's message for one error, or with the number of errors for several.
    /// Checks both arguments for <see langword="null"/> first, then does nothing when the span isn't recording or the list is empty.
    /// </summary>
    /// <remarks>The <c>error</c> events are best-effort: unlike the tag, they aren't part of the telemetry contract (ADR-0025).</remarks>
    /// <param name="span">Span to update.</param>
    /// <param name="errors">Errors to record.</param>
    /// <exception cref="ArgumentNullException"><paramref name="span"/> or <paramref name="errors"/> is <see langword="null"/>.</exception>
    public static void RecordErrors(this IOpenUrzednikSpan span, IReadOnlyList<OpenUrzednikError> errors)
    {
        ArgumentNullException.ThrowIfNull(span);
        ArgumentNullException.ThrowIfNull(errors);

        if (!span.IsRecording) return;
        if (errors.Count == 0) return;

        span.SetTag("error.type", errors[0].Code);
        foreach (var error in errors)
            span.AddEvent("error", "error.type", error.Code);

        span.SetStatus(OpenUrzednikSpanStatus.Error,
            errors.Count == 1 ? errors[0].Message : $"{errors.Count} errors occurred");
    }
}
