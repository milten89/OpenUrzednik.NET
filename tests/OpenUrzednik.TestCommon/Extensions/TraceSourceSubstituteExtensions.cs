using System.Diagnostics.CodeAnalysis;

using NSubstitute;

using OpenUrzednik.Core.Telemetry;

namespace OpenUrzednik.TestCommon.Extensions;

/// <summary>
/// Checks and setups of <see cref="IOpenUrzednikTraceSource.StartSpan"/> on an NSubstitute substitute. <c>Received()</c>,
/// <c>DidNotReceive()</c> and the call inside a <c>Returns(...)</c> setup only record or configure the call and start no span, but
/// IDisposableAnalyzers sees a span that is never disposed (IDISP004). These helpers keep that one justified suppression in one place.
/// A <see langword="null"/> operation name matches any name.
/// </summary>
[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "NSubstitute's call checks and setups start no span; there is nothing to dispose.")]
public static class TraceSourceSubstituteExtensions
{
    /// <summary>Checks that at least one span was started, with any name.</summary>
    public static void ReceivedStartSpan(this IOpenUrzednikTraceSource tracer)
        => tracer.Received().StartSpan(Arg.Any<string>());

    /// <summary>Checks that exactly <paramref name="requiredNumberOfCalls"/> spans named <paramref name="operationName"/> were started.</summary>
    public static void ReceivedStartSpan(this IOpenUrzednikTraceSource tracer, int requiredNumberOfCalls, string? operationName = null)
        => tracer.Received(requiredNumberOfCalls).StartSpan(operationName ?? Arg.Any<string>());

    /// <summary>Checks that no span named <paramref name="operationName"/> was started.</summary>
    public static void DidNotReceiveStartSpan(this IOpenUrzednikTraceSource tracer, string? operationName = null)
        => tracer.DidNotReceive().StartSpan(operationName ?? Arg.Any<string>());

    /// <summary>Makes <see cref="IOpenUrzednikTraceSource.StartSpan"/> return <paramref name="span"/> for any name.</summary>
    public static void ReturnsSpan(this IOpenUrzednikTraceSource tracer, IOpenUrzednikSpan span)
    {
        ArgumentNullException.ThrowIfNull(tracer);
        tracer.StartSpan(Arg.Any<string>()).Returns(span);
    }

    /// <summary>Makes <see cref="IOpenUrzednikTraceSource.StartSpan"/> return <paramref name="first"/>, then each of <paramref name="next"/> in turn (the last one again after them), for any name.</summary>
    public static void ReturnsSpans(this IOpenUrzednikTraceSource tracer, IOpenUrzednikSpan first, params IOpenUrzednikSpan[] next)
    {
        ArgumentNullException.ThrowIfNull(tracer);
        tracer.StartSpan(Arg.Any<string>()).Returns(first, next);
    }

    /// <summary>Makes <see cref="IOpenUrzednikTraceSource.StartSpan"/> return <paramref name="span"/> for <paramref name="operationName"/>.</summary>
    public static void ReturnsSpan(this IOpenUrzednikTraceSource tracer, string operationName, IOpenUrzednikSpan span)
    {
        ArgumentNullException.ThrowIfNull(tracer);
        tracer.StartSpan(operationName).Returns(span);
    }
}
