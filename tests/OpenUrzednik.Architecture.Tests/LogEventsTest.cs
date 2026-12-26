using System.Reflection;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0025 and .claude/rules/telemetry.md: the shared HTTP layer's log events (src/Http/Infrastructure/RestLogEvents.cs, internal, so
// read as syntax) have 1xxx ids; every provider lists them with the same names and ids in its public <Prefix>LogEvents class, next
// to its own events, which have 2xxx ids; an id is used once in a class (a provider's 2001 may repeat another provider's 2001).
// The provider classes are the public static *LogEvents types of the packages, read by reflection: their public const int fields.
public class LogEventsTest
{
    private const string RestLogEventsFile = "src/Http/Infrastructure/RestLogEvents.cs";

    private static readonly Lazy<IReadOnlyList<LogEvent>> RestEvents = new(ReadRestEvents);

    private static readonly Lazy<IReadOnlyList<LogEventsClass>> ProviderClasses = new(ReadProviderClasses);

    [Fact]
    public void RestLogEvent_Always_HasA1xxxId()
    {
        // Arrange
        var events = RestEvents.Value;

        // Act
        var violations = events.Where(e => e.Id is < 1000 or > 1999).Select(e => e.Describe()).ToList();

        // Assert
        events.ShouldNotBeEmpty($"no log event found in {RestLogEventsFile}: the detection broke");
        violations.ShouldBeEmpty("a log event of the shared HTTP layer has an id from 1000 to 1999");
    }

    [Fact]
    public void ProviderLogEvent_Always_HasA2xxxId()
    {
        // Arrange
        var restNames = RestEvents.Value.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        var classes = ProviderClasses.Value;

        // Act
        var violations = classes
            .SelectMany(c => c.Events.Where(e => !restNames.Contains(e.Name) && e.Id is < 2000 or > 2999).Select(e => $"{c.Name}.{e.Describe()}"))
            .ToList();

        // Assert
        classes.ShouldNotBeEmpty("no public *LogEvents class found: the detection broke");
        violations.ShouldBeEmpty("a provider's own log event has an id from 2000 to 2999 (1xxx belongs to the shared HTTP layer)");
    }

    [Fact]
    public void LogEventsClass_Always_RepeatsEveryRestLogEvent()
    {
        // Arrange
        var restEvents = RestEvents.Value;
        var restNames = restEvents.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);

        // Act
        var missing = ProviderClasses.Value.SelectMany(c => restEvents
            .Where(rest => !c.Events.Any(e => e.Name == rest.Name && e.Id == rest.Id))
            .Select(rest => Invariant($"{c.Name}: no {rest.Name} = {rest.Id} ({rest.Describe()})")));
        var unknown = ProviderClasses.Value.SelectMany(c => c.Events
            .Where(e => e.Id is >= 1000 and <= 1999 && !restNames.Contains(e.Name))
            .Select(e => $"{c.Name}.{e.Describe()}: a 1xxx id that isn't a {RestLogEventsFile} event"));
        var violations = missing.Concat(unknown).ToList();

        // Assert
        restEvents.ShouldNotBeEmpty($"no log event found in {RestLogEventsFile}: the detection broke");
        violations.ShouldBeEmpty("a provider's <Prefix>LogEvents lists every RestLogEvents event with the same name and id, and no other 1xxx id");
    }

    [Fact]
    public void LogEventId_InOneClass_IsUsedOnce()
    {
        // Arrange
        var classes = ProviderClasses.Value.Prepend(new LogEventsClass("RestLogEvents", RestEvents.Value)).ToList();

        // Act
        var violations = classes
            .SelectMany(c => c.Events.GroupBy(e => e.Id).Where(group => group.Count() > 1)
                .Select(group => Invariant($"{c.Name}: {group.Key} is {string.Join(", ", group.Select(e => e.Describe()))}")))
            .ToList();

        // Assert
        violations.ShouldBeEmpty("a new log event gets a new id: never reuse one");
    }

    // RestLogEvents: `Name = new(<id>, nameof(Name))` fields.
    private static List<LogEvent> ReadRestEvents()
    {
        var root = CSharpSyntaxTree.ParseText(RepositoryFiles.Read(RestLogEventsFile)).GetCompilationUnitRoot();
        return root.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .Select(declarator => (declarator, creation: declarator.Initializer?.Value as BaseObjectCreationExpressionSyntax))
            .Where(field => field.creation?.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax { Token.Value: int })
            .Select(field => new LogEvent(
                field.declarator.Identifier.ValueText,
                (int)((LiteralExpressionSyntax)field.creation!.ArgumentList!.Arguments[0].Expression).Token.Value!,
                Invariant($"{RestLogEventsFile}:{field.declarator.GetLocation().GetLineSpan().StartLinePosition.Line + 1}")))
            .ToList();
    }

    private static List<LogEventsClass> ReadProviderClasses()
        => SrcAssemblies.All.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsPublic && type.IsAbstract && type.IsSealed && type.Name.EndsWith("LogEvents", StringComparison.Ordinal))
            .Select(type => new LogEventsClass(type.FullName!, type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(field => field.IsLiteral && field.FieldType == typeof(int))
                .Select(field => new LogEvent(field.Name, (int)field.GetRawConstantValue()!, null))
                .ToList()))
            .ToList();

    private sealed record LogEventsClass(string Name, IReadOnlyList<LogEvent> Events);

    // Location: file:line for a syntax-read event, null for a constant read by reflection (its class names it).
    private sealed record LogEvent(string Name, int Id, string? Location)
    {
        public string Describe() => Location is null ? Invariant($"{Name} = {Id}") : Invariant($"{Location} {Name} = {Id}");
    }
}
