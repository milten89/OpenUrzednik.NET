using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0016, ADR-0025 and .claude/rules/telemetry.md: the names a provider's telemetry is found by. A provider is a package with a public
// *LogEvents class; its short name is the package id without "OpenUrzednik.", each segment in snake_case, joined with "_" (nbp,
// mf_white_list). Checked by reflection (SourceName) and on src/ as syntax, with no compilation; a file with #if is read once per
// build (SourceBuilds), so code in every branch is checked:
// - its *Telemetry.SourceName (the ActivitySource and Meter name) is the package id;
// - the span names it passes to StartOperation in src/<package>/ are literals <short>.<area>.<operation>, unique in the provider; a
//   name passed through a parameter is checked at each call of that method in the same project; uniqueness is checked per build,
//   so the same name in both branches of an #if isn't a duplicate;
// - the tag keys it passes to SetTag and SetTagIfRecording are literals starting with <short>.;
// - its RestProviderProfile (span <short>.http.get, the {provider} log property) is named with the short name, a literal or a const
//   of the same file;
// - the shared code (src/Http, Core) sets only OpenTelemetry's HTTP client tags and error.type, as literals; a method that passes
//   its own key parameter on (SpanTags.SetTagIfRecording, ActivitySpan.SetTag) is skipped.
public class TelemetryNamesTest
{
    private const string ProfileType = "RestProviderProfile";

    private static readonly string[] SharedFolders = ["src/Http/", "src/OpenUrzednik.Core/"];

    // OpenTelemetry's HTTP client span attributes and error.type, the keys the shared code sets (http.request.resend_count on a
    // download's resume, #457).
    private static readonly HashSet<string> OpenTelemetryTags = new(StringComparer.Ordinal)
    {
        "http.request.method", "server.address", "server.port", "url.path", "http.response.status_code", "http.request.resend_count", "error.type",
    };

    private static readonly Lazy<IReadOnlyList<Provider>> Providers = new(ReadProviders);

    [Fact]
    public void ProviderSourceName_Always_IsThePackageId()
    {
        // Arrange
        var providers = Providers.Value;

        // Act
        var violations = providers.SelectMany(SourceNameViolations).ToList();

        // Assert
        providers.ShouldNotBeEmpty("no provider (a package with a public *LogEvents class) found: the detection broke");
        violations.ShouldBeEmpty("a provider's public <Prefix>Telemetry has const string SourceName, the package id (its ActivitySource and Meter)");
    }

    [Fact]
    public void SpanName_InAProvider_StartsWithTheProviderShortName()
    {
        // Arrange
        var names = Providers.Value.Select(provider => (provider, names: SpanNames(provider).ToList())).ToList();

        // Act
        var violations = names
            .SelectMany(found => found.names
                .Where(name => name.Value is null || !Regex.IsMatch(name.Value, $@"^{Regex.Escape(found.provider.ShortName)}\.[a-z0-9_]+\.[a-z0-9_]+$", RegexOptions.None, RegexTimeouts.Default))
                .Select(name => $"{found.provider.ShortName}: {name.Describe()}"))
            .ToList();

        // Assert
        names.ShouldNotBeEmpty("no provider found: the detection broke");
        names.ShouldAllBe(found => found.names.Count > 0, "a provider with no StartOperation call: the detection broke");
        violations.ShouldBeEmpty("a span name is a literal <provider>.<area>.<operation> in snake_case, with the provider's short name");
    }

    [Fact]
    public void SpanName_InAProvider_IsUnique()
    {
        // Act: per build, so a name in both branches of an #if counts once.
        var violations = Providers.Value
            .SelectMany(provider => Enumerable.Range(0, SourceBuilds.Count).SelectMany(build => SpanNames(provider, build)
                .Where(name => name.Value is not null)
                .GroupBy(name => name.Value!, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => $"{provider.ShortName}: \"{group.Key}\" at {string.Join(", ", group.Select(name => name.Location))}")))
            .Distinct()
            .ToList();

        // Assert
        violations.ShouldBeEmpty("each operation has its own span name");
    }

    [Fact]
    public void SpanTag_InAProvider_StartsWithTheProviderShortName()
    {
        // Arrange
        var tags = Providers.Value.SelectMany(provider => TagCalls(provider.Sources).Select(tag => (provider, tag))).ToList();

        // Act
        var violations = tags
            .Where(found => found.tag.Value is null || !found.tag.Value.StartsWith(found.provider.ShortName + ".", StringComparison.Ordinal))
            .Select(found => $"{found.provider.ShortName}: {found.tag.Describe()}")
            .ToList();

        // Assert
        tags.ShouldNotBeEmpty("no SetTag call in a provider found: the detection broke");
        violations.ShouldBeEmpty("a provider's tag key is a literal <provider>.<parameter>, with the provider's short name");
    }

    [Fact]
    public void SpanTag_InSharedCode_IsAnOpenTelemetryName()
    {
        // Arrange
        var tags = TagCalls(SharedFolders.SelectMany(ReadFolder).ToList()).Where(tag => !tag.PassedThrough).ToList();

        // Act
        var violations = tags.Where(tag => tag.Value is null || !OpenTelemetryTags.Contains(tag.Value)).Select(tag => tag.Describe()).ToList();

        // Assert
        tags.ShouldNotBeEmpty("no SetTag call in src/Http or Core found: the detection broke");
        violations.ShouldBeEmpty($"the shared code sets only these tags, as literals: {string.Join(", ", OpenTelemetryTags)}");
    }

    [Fact]
    public void ProviderProfile_Always_UsesTheProviderShortName()
    {
        // Arrange
        var profiles = Providers.Value.Select(provider => (provider, profiles: Profiles(provider).ToList())).ToList();

        // Act
        var violations = profiles
            .SelectMany(found => found.profiles.Count == 0
                ? [$"{found.provider.ShortName}: no {ProfileType} found in src/{found.provider.Assembly.GetName().Name}/"]
                : found.profiles.Where(profile => profile.Value != found.provider.ShortName)
                    .Select(profile => $"{found.provider.ShortName}: {profile.Describe()}"))
            .ToList();

        // Assert
        profiles.ShouldNotBeEmpty("no provider found: the detection broke");
        violations.ShouldBeEmpty($"name the provider's {ProfileType} with its short name (span <provider>.http.get, the {{provider}} log property)");
    }

    /// <summary>The provider's short name (ADR-0016): <c>OpenUrzednik.MF.WhiteList</c> is <c>mf_white_list</c>.</summary>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "Telemetry names are lower case (ADR-0016); the lower-case form is what the test builds.")]
    private static string ShortName(string assemblyName)
        => string.Join("_", assemblyName.Substring("OpenUrzednik.".Length).Split('.')
            .Select(segment => Regex.Replace(segment, "(?<=[a-z])(?=[A-Z])", "_", RegexOptions.None, RegexTimeouts.Default).ToLowerInvariant()));

    private static IEnumerable<string> SourceNameViolations(Provider provider)
    {
        var packageId = provider.Assembly.GetName().Name!;
        var sourceNames = provider.Assembly.GetTypes()
            .Where(type => type.IsPublic && type.Name.EndsWith("Telemetry", StringComparison.Ordinal))
            .Select(type => (type, field: type.GetField("SourceName", BindingFlags.Public | BindingFlags.Static)))
            .Where(found => found.field is { IsLiteral: true } && found.field.FieldType == typeof(string))
            .Select(found => (found.type, value: (string?)found.field!.GetRawConstantValue()))
            .ToList();
        if (sourceNames.Count == 0)
            return [$"{packageId}: no public *Telemetry type with a const string SourceName"];
        return sourceNames.Where(found => found.value != packageId).Select(found => $"{found.type.FullName}.SourceName = \"{found.value}\", not \"{packageId}\"");
    }

    // The span names of StartOperation calls: the literal argument, or the literals each call of the enclosing method passes for it.
    // StartOperation methods that pass their own parameter on (the request pipelines) are definitions: their callers are checked.
    // Of one build (an index into SourceBuilds.Symbols), or of every build when build is null.
    private static IEnumerable<Found> SpanNames(Provider provider, int? build = null)
        => Invocations(provider.Sources, build)
            .Where(call => NameOf(call.Invocation) == "StartOperation" && call.Invocation.ArgumentList.Arguments.Count == 1
                && EnclosingMethod(call.Invocation)?.Name != "StartOperation")
            .SelectMany(call => Resolve(provider.Sources, build, call.Path, call.Invocation.ArgumentList.Arguments[0].Expression, depth: 0))
            .Distinct();

    private static IEnumerable<Found> Resolve(IReadOnlyList<SourceFile> sources, int? build, string path, ExpressionSyntax expression, int depth)
    {
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            yield return Found.At(path, expression, literal.Token.ValueText);
            yield break;
        }

        var method = EnclosingMethod(expression);
        var parameter = expression is IdentifierNameSyntax identifier && method is not null
            ? method.Value.Parameters.Select((p, index) => (p.Identifier.ValueText, index)).FirstOrDefault(p => p.ValueText == identifier.Identifier.ValueText)
            : default;
        if (parameter.ValueText is null || depth > 2)
        {
            yield return Found.At(path, expression, null);
            yield break;
        }

        var callers = Invocations(sources, build).Where(call => NameOf(call.Invocation) == method!.Value.Name).ToList();
        if (callers.Count == 0)
            yield return Found.At(path, expression, null);
        foreach (var caller in callers)
        {
            foreach (var found in ResolveAtCaller(sources, build, caller, parameter, depth))
                yield return found;
        }
    }

    // What one caller passes for the parameter: its argument by name or position, resolved further; unknown when it passes none.
    private static IEnumerable<Found> ResolveAtCaller(IReadOnlyList<SourceFile> sources, int? build,
        (string Path, InvocationExpressionSyntax Invocation) caller, (string ValueText, int index) parameter, int depth)
    {
        var arguments = caller.Invocation.ArgumentList.Arguments;
        var argument = arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == parameter.ValueText)
            ?? (parameter.index < arguments.Count && arguments[parameter.index].NameColon is null ? arguments[parameter.index] : null);
        if (argument is null)
            return [Found.At(caller.Path, caller.Invocation, null)];

        return Resolve(sources, build, caller.Path, argument.Expression, depth + 1);
    }

    // SetTag and SetTagIfRecording calls with their key: a string literal's value, or null.
    private static List<Found> TagCalls(IReadOnlyList<SourceFile> sources)
        => Invocations(sources)
            .Where(call => NameOf(call.Invocation) is "SetTag" or "SetTagIfRecording" && call.Invocation.ArgumentList.Arguments.Count >= 1)
            .Select(call =>
            {
                var key = call.Invocation.ArgumentList.Arguments[0].Expression;
                var value = key is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) ? literal.Token.ValueText : null;
                var passedThrough = key is IdentifierNameSyntax identifier
                    && EnclosingMethod(call.Invocation)?.Parameters.Any(p => p.Identifier.ValueText == identifier.Identifier.ValueText) == true;
                return Found.At(call.Path, key, value) with { PassedThrough = passedThrough };
            })
            .Distinct()
            .ToList();

    // `new RestProviderProfile(name, …)` or a target-typed new() of a field, local or property of that type; the name is a literal or a
    // const field of the same file.
    private static IEnumerable<Found> Profiles(Provider provider)
        => provider.Sources.SelectMany(source => source.Trees.SelectMany(tree => tree.GetRoot().DescendantNodes()
                .OfType<BaseObjectCreationExpressionSyntax>()
                .Where(creation => IsProfile(creation) && creation.ArgumentList?.Arguments.Count > 0)
                .Select(creation =>
                {
                    var name = creation.ArgumentList!.Arguments[0].Expression;
                    return Found.At(source.Path, name, name switch
                    {
                        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
                        IdentifierNameSyntax identifier => ConstantOf(tree.GetRoot(), identifier.Identifier.ValueText),
                        _ => null,
                    });
                })))
            .Distinct();

    private static bool IsProfile(BaseObjectCreationExpressionSyntax creation) => creation switch
    {
        ObjectCreationExpressionSyntax explicitType => IsProfileType(explicitType.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax clause } => clause.Parent switch
        {
            VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } => IsProfileType(declaration.Type),
            PropertyDeclarationSyntax property => IsProfileType(property.Type),
            _ => false,
        },
        _ => false,
    };

    private static bool IsProfileType(TypeSyntax type)
        => type is IdentifierNameSyntax { Identifier.ValueText: ProfileType } or QualifiedNameSyntax { Right.Identifier.ValueText: ProfileType };

    private static string? ConstantOf(SyntaxNode root, string name)
        => root.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Where(field => field.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ConstKeyword)))
            .SelectMany(field => field.Declaration.Variables)
            .Where(variable => variable.Identifier.ValueText == name)
            .Select(variable => variable.Initializer?.Value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
                ? literal.Token.ValueText
                : null)
            .FirstOrDefault();

    // The calls in the trees of one build, or of every build when build is null; a file without #if has one tree, which every build reads.
    private static IEnumerable<(string Path, InvocationExpressionSyntax Invocation)> Invocations(IReadOnlyList<SourceFile> sources, int? build = null)
        => sources.SelectMany(source => (build is null || source.Trees.Length == 1 ? source.Trees : [source.Trees[build.Value]])
            .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Select(invocation => (source.Path, invocation))));

    private static string? NameOf(InvocationExpressionSyntax invocation)
        => invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            SimpleNameSyntax name => name.Identifier.ValueText,
            _ => null,
        };

    // The method or local function the node is in, with its parameters.
    private static (string Name, SeparatedSyntaxList<ParameterSyntax> Parameters)? EnclosingMethod(SyntaxNode node)
        => node.Ancestors().Select<SyntaxNode, (string Name, SeparatedSyntaxList<ParameterSyntax> Parameters)?>(ancestor => ancestor switch
            {
                MethodDeclarationSyntax method => (method.Identifier.ValueText, method.ParameterList.Parameters),
                LocalFunctionStatementSyntax function => (function.Identifier.ValueText, function.ParameterList.Parameters),
                _ => null,
            })
            .FirstOrDefault(found => found is not null);

    private static List<Provider> ReadProviders()
        => SrcAssemblies.All
            .Where(assembly => assembly.GetTypes().Any(type => type.IsPublic && type.Name.EndsWith("LogEvents", StringComparison.Ordinal)))
            .Select(assembly => new Provider(assembly, ShortName(assembly.GetName().Name!), ReadFolder($"src/{assembly.GetName().Name}/")))
            .ToList();

    private static List<SourceFile> ReadFolder(string folder)
        => new DirectoryInfo(RepositoryFiles.PathOf(folder)).EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => (file, path: RepositoryFiles.Relative(file)))
            .Where(f => !f.path.Contains("/bin/", StringComparison.Ordinal) && !f.path.Contains("/obj/", StringComparison.Ordinal))
            .Select(f => new SourceFile(f.path, SourceBuilds.Parse(File.ReadAllText(f.file.FullName))))
            .ToList();

    private sealed record Provider(Assembly Assembly, string ShortName, IReadOnlyList<SourceFile> Sources);

    private sealed record SourceFile(string Path, SyntaxTree[] Trees);

    // A name found in the code: its file:line, its value (null when it isn't a literal or a resolvable const) and the code written.
    private sealed record Found(string Location, string? Value, string Code)
    {
        public bool PassedThrough { get; init; }

        public static Found At(string path, SyntaxNode node, string? value)
            => new(Invariant($"{path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"), value, node.ToString().Split('\n')[0].Trim());

        public string Describe() => Value is null ? $"{Location}: {Code} (not a literal)" : $"{Location}: \"{Value}\"";
    }
}
