using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// Describes a REST provider to <see cref="RestRequestExecutor"/>: its names in telemetry and messages, and an optional
/// override of how error responses become errors. For provider authors.
/// </summary>
internal sealed class RestProviderProfile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RestProviderProfile"/> class.
    /// </summary>
    /// <param name="name">Short lowercase name used in span names (e.g. <c>nbp</c> gives <c>nbp.http.get</c>) and as the <c>{provider}</c> log property.</param>
    /// <param name="displayName">Name used in error messages, e.g. <c>NBP API</c>.</param>
    /// <param name="mapErrorAsync">
    /// Optional override for non-success responses. Return <see langword="null"/> to use the default mapping (ADR-0031).
    /// Expected failures, e.g. an error body that isn't valid JSON, must be returned as errors or <see langword="null"/>:
    /// anything the override throws reaches the caller of <see cref="RestRequestExecutor.GetAsync{TDto}(string, System.Text.Json.Serialization.Metadata.JsonTypeInfo{TDto}, CancellationToken)"/>.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> or <paramref name="displayName"/> is empty or white space.</exception>
    public RestProviderProfile(string name, string displayName, Func<ErrorResponseContext, Task<OpenUrzednikError?>>? mapErrorAsync = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        Name = name;
        DisplayName = displayName;
        MapErrorAsync = mapErrorAsync;
    }

    /// <summary>
    /// Gets the short name used in span names (<c>&lt;name&gt;.http.get</c>) and as the <c>{provider}</c> log property.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the name used in error messages.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// Gets the optional override for non-success responses. It runs before the default mapping; a <see langword="null"/> result falls back to it.
    /// An error it returns for a response is the HTTP subclass of its condition from <c>OpenUrzednik.Transport.Http</c> (e.g. <c>HttpBadRequestError</c>,
    /// with the response's status code) or a provider's subclass of it, never the plain condition type (ADR-0031).
    /// Exceptions it throws aren't caught: they reach the caller and mark the span as failed.
    /// </summary>
    public Func<ErrorResponseContext, Task<OpenUrzednikError?>>? MapErrorAsync { get; }
}
