using System.Reflection;

using OpenUrzednik.Core.Telemetry;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0025: a client takes its logger, trace source and metrics as one OpenUrzednikTelemetry, never as separate parameters. Since
// 2.0 every client has (HttpClient) and one constructor with default values that ends in the telemetry (#387).
public class TelemetryConstructorsTest
{
    private static readonly Type[] TelemetryKinds = [typeof(IOpenUrzednikLogger), typeof(IOpenUrzednikTraceSource), typeof(IOpenUrzednikMetrics)];

    // A client is a public type built from an HttpClient, so one that takes no telemetry at all is found too.
    private static List<Type> Clients() => PublicSurface.Types()
        .Where(type => PublicSurface.Constructors(type).Any(constructor => constructor.GetParameters().FirstOrDefault()?.ParameterType == typeof(HttpClient)))
        .ToList();

    [Fact]
    public void Client_Always_HasAConstructorTakingOpenUrzednikTelemetry()
    {
        // Arrange
        var clients = Clients();

        // Act
        var violations = clients
            .Where(type => !PublicSurface.Constructors(type).Any(constructor => Takes(constructor, typeof(OpenUrzednikTelemetry))))
            .Select(type => type.FullName)
            .ToList();

        // Assert
        clients.ShouldNotBeEmpty("no client constructor with telemetry found: the discovery broke");
        violations.ShouldBeEmpty();
    }

    [Fact]
    public void Client_Never_TakesTelemetryKindsOutsideOpenUrzednikTelemetry()
    {
        // Act: a logger, trace source or metrics passed on its own instead of in an OpenUrzednikTelemetry
        var violations = Clients()
            .SelectMany(PublicSurface.Constructors)
            .Where(constructor => TelemetryKinds.Any(kind => Takes(constructor, kind)))
            .Select(constructor => constructor.DeclaringType!.FullName)
            .ToList();

        // Assert
        violations.ShouldBeEmpty();
    }

    private static bool Takes(MethodBase member, Type type) => member.GetParameters().Any(parameter => parameter.ParameterType == type);
}
