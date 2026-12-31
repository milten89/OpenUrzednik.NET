using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

/// <summary>
/// The C# files of tests/ as syntax trees (no compilation), and the tests they declare: the methods with [Fact], [Theory],
/// [ManualFact] or [ManualTheory]. Read once, for every check over the tests. A file with #if has one tree per build
/// (<see cref="SourceBuilds"/>), so a test in any branch is found; a test in several trees is listed once.
/// </summary>
internal static class TestSources
{
    public const string RuleTestsFolder = "tests/OpenUrzednik.Architecture.Tests/";

    public const string IntegrationTestsFolder = "tests/OpenUrzednik.IntegrationTests/";

    private static readonly HashSet<string> TestAttributes = new(StringComparer.Ordinal)
    {
        "Fact", "Theory", "ManualFact", "ManualTheory",
    };

    private static readonly Lazy<IReadOnlyList<TestSource>> Sources = new(ReadSources);

    private static readonly Lazy<IReadOnlyList<TestMethod>> Tests = new(() => Sources.Value.SelectMany(TestMethods).ToList());

    public static IReadOnlyList<TestSource> All => Sources.Value;

    public static IReadOnlyList<TestMethod> Methods => Tests.Value;

    /// <summary>An attribute's name without its namespace and without the <c>Attribute</c> suffix.</summary>
    public static string AttributeName(AttributeSyntax attribute)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        return name.EndsWith("Attribute", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Attribute".Length) : name;
    }

    /// <summary>A snippet of C# as a source of its own, and its tests, for the tests of a rule's detector.</summary>
    /// <param name="code">The snippet: a complete compilation unit.</param>
    /// <returns>The snippet's tests, and the snippet as the only source.</returns>
    public static (IReadOnlyList<TestMethod> Tests, IReadOnlyList<TestSource> Sources) Snippet(string code)
    {
        var source = new TestSource("snippet.cs", [CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot()]);
        return (TestMethods(source).ToList(), [source]);
    }

    private static IEnumerable<TestMethod> TestMethods(TestSource source) => source.Roots
        .SelectMany(root => root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        .Where(method => method.AttributeLists.SelectMany(list => list.Attributes).Any(IsTestAttribute))
        .Select(method => new TestMethod(source, method.Identifier.ValueText, method.GetLocation().GetLineSpan().StartLinePosition.Line + 1, method))
        .GroupBy(test => (test.Name, test.Line))
        .Select(group => group.First());

    private static bool IsTestAttribute(AttributeSyntax attribute) => TestAttributes.Contains(AttributeName(attribute));

    private static List<TestSource> ReadSources()
    {
        var tests = new DirectoryInfo(RepositoryFiles.PathOf("tests"));
        return tests.EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => (file, path: RepositoryFiles.Relative(file)))
            .Where(f => !f.path.Contains("/bin/", StringComparison.Ordinal) && !f.path.Contains("/obj/", StringComparison.Ordinal))
            .Select(f => new TestSource(f.path, SourceBuilds.Parse(File.ReadAllText(f.file.FullName)).Select(tree => tree.GetCompilationUnitRoot()).ToList()))
            .ToList();
    }
}

internal enum TestKind
{
    Unit,
    Integration,
    Rule,
}

// Roots: one per build for a file with #if, else one (SourceBuilds.Parse).
internal sealed record TestSource(string Path, IReadOnlyList<CompilationUnitSyntax> Roots)
{
    public TestKind Kind => Path.StartsWith(TestSources.RuleTestsFolder, StringComparison.Ordinal) ? TestKind.Rule
        : Path.StartsWith(TestSources.IntegrationTestsFolder, StringComparison.Ordinal) ? TestKind.Integration
        : TestKind.Unit;

    /// <summary>An integration-test file under a <c>WireMock/</c> folder: the tests that run in CI against a local server.</summary>
    public bool IsWireMock => Kind == TestKind.Integration && Path.Contains("/WireMock/", StringComparison.Ordinal);

    // The <Part> of a <Class>.<Part>.cs file, or null for a single-part file name.
    public string? FilePart
    {
        get
        {
            var segments = System.IO.Path.GetFileNameWithoutExtension(Path).Split('.');
            return segments.Length == 2 ? segments[1] : null;
        }
    }
}

internal sealed record TestMethod(TestSource Source, string Name, int Line, MethodDeclarationSyntax Declaration)
{
    public TestKind Kind => Source.Kind;

    public string? FilePart => Source.FilePart;

    /// <summary>The name of the class that declares the test.</summary>
    public string? ClassName => (Declaration.Parent as TypeDeclarationSyntax)?.Identifier.ValueText;

    /// <summary>The test's attributes, by <see cref="TestSources.AttributeName"/>.</summary>
    public IEnumerable<string> Attributes => Declaration.AttributeLists.SelectMany(list => list.Attributes).Select(TestSources.AttributeName);

    public string Describe() => Invariant($"{Source.Path}:{Line} {Name}");
}
