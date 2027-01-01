// The zero-allocation tests are .NET only (ThreadAllocations).
#if NET
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

/// <summary>
/// The span of every check of a test, which marks two of the check's calls to it for
/// <see cref="ThreadAllocations.MeasureBetween"/>: so a test measures what a check allocates from one of them to the other, without what
/// the rest of the check allocates. The span itself allocates nothing.
/// </summary>
/// <param name="start">The first marked call: the key of a tag, or <see cref="Status"/>.</param>
/// <param name="end">The second one: the key of a tag, or <see cref="Ended"/>.</param>
internal sealed class MarkingSpan(string start, string end) : IOpenUrzednikTraceSource, IOpenUrzednikSpan
{
    /// <summary>The call that sets the span's status.</summary>
    internal const string Status = "(status)";

    /// <summary>The call that ends the span.</summary>
    internal const string Ended = "(ended)";

    /// <summary>What a marked call runs.</summary>
    internal Action? Mark { get; set; }

    public bool IsRecording => true;

    public IOpenUrzednikSpan StartSpan(string operationName) => this;

    public void SetTag<T>(string key, T value) => Called(key);

    public void SetStatus(OpenUrzednikSpanStatus status, string? description = null) => Called(Status);

    public void RecordException(Exception exception) { }

    public void AddEvent(string name) { }

    public void AddEvent<T>(string name, string tagKey, T tagValue) { }

    public void Dispose() => Called(Ended);

    private void Called(string call)
    {
        if (call == start || call == end)
            Mark?.Invoke();
    }
}
#endif
