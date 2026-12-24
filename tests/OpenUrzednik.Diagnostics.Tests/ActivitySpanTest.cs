using System.Diagnostics;

using OpenUrzednik.Core.Telemetry;

using Shouldly;

namespace OpenUrzednik.Diagnostics.Tests;

// Shared helpers; tests are in one file per method.
public sealed partial class ActivitySpanTest : IDisposable
{
    private readonly ActivityRecorder _recorder = new();

    public void Dispose() => _recorder.Dispose();

    // A cast, not ShouldBeOfType: IDisposableAnalyzers reports the span handed to that extension as ignored (IDISP004) or not disposed (IDISP001).
    private ActivitySpan StartSpan() => (ActivitySpan)new ActivityTraceSource(_recorder.Source).StartSpan("test.span");

    // Stops the span and returns the recorded activity.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected",
        Justification = "Stopping the span is this helper's job: the test hands it the span it started.")]
    private Activity Stop(ActivitySpan span)
    {
        span.Dispose();
        return _recorder.Stopped.ShouldHaveSingleItem();
    }
}
