using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// .claude/rules/testing.md: a test's name follows the standard of its kind of test, a unit-test file holds the tests of one method or
// of one concern that spans methods, and Faker data is seeded and created inside the test that uses it (no shared Faker field or
// property). Checked on tests/ as syntax, with no compilation. The kind comes from
// the project folder:
// - Rule tests (this project): <Subject>_<Scope>_<Expectation>, exactly three parts; the scope is Always when there's no condition.
// - Integration tests (tests/OpenUrzednik.IntegrationTests: WireMock and real API): <Method>[_<Overload>]_<Response>_<Result>,
//   three or four parts; their files group the tests by scenario.
// - Unit tests (every other test project): <Method>[_<Overload>]_<Condition>_<Result>, three or four parts. A file <Class>.<Part>.cs
//   holds only tests whose name starts with <Part>_ (or <Part>Async_), unless <Part> is one of CrossMethodConcerns.
// A test is a method with [Fact], [Theory], [ManualFact] or [ManualTheory]; a name part is letters and digits, the first starting
// with an upper-case letter.
public class TestConventionsTest
{
    private const string RuleTestsFolder = "tests/OpenUrzednik.Architecture.Tests/";

    private const string IntegrationTestsFolder = "tests/OpenUrzednik.IntegrationTests/";

    // File parts of unit-test classes that name a concern spanning several methods, not a method. Add one only for such a concern.
    private static readonly HashSet<string> CrossMethodConcerns = new(StringComparer.Ordinal)
    {
        "ctor",
        "BodyLimit",
        "Derived",
        "DisplayPathLogging",
        "Hosts",
        "Metadata",
        "Metrics",
        "NetworkBody",
        "NotFound",
        "ResilienceHandlerOnNetFramework",
        "SynchronizationContext",
        "Telemetry",
    };

    private static readonly HashSet<string> TestAttributes = new(StringComparer.Ordinal)
    {
        "Fact", "Theory", "ManualFact", "ManualTheory",
    };

    private static readonly Regex NamePart = new("^[A-Za-z0-9]+$", RegexOptions.CultureInvariant);

    private static readonly Lazy<IReadOnlyList<TestSource>> Sources = new(ReadSources);

    private static readonly Lazy<IReadOnlyList<TestMethod>> Tests = new(() => Sources.Value.SelectMany(TestMethods).ToList());

    [Fact]
    public void RuleTest_Always_HasThreeNameParts()
    {
        // Arrange
        var tests = Tests.Value.Where(test => test.Kind == TestKind.Rule).ToList();

        // Act
        var violations = tests.Where(test => !HasParts(test.Name, 3, 3)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no rule test found: the detection broke");
        violations.ShouldBeEmpty("name a rule test <Subject>_<Scope>_<Expectation>, with Always as the scope when there's no condition");
    }

    [Fact]
    public void IntegrationTest_Always_HasThreeOrFourNameParts()
    {
        // Arrange
        var tests = Tests.Value.Where(test => test.Kind == TestKind.Integration).ToList();

        // Act
        var violations = tests.Where(test => !HasParts(test.Name, 3, 4)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no integration test found: the detection broke");
        violations.ShouldBeEmpty("name an integration test <Method>[_<Overload>]_<Response>_<Result>");
    }

    [Fact]
    public void UnitTest_Always_HasThreeOrFourNameParts()
    {
        // Arrange
        var tests = Tests.Value.Where(test => test.Kind == TestKind.Unit).ToList();

        // Act
        var violations = tests.Where(test => !HasParts(test.Name, 3, 4)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no unit test found: the detection broke");
        violations.ShouldBeEmpty("name a unit test <Method>[_<Overload>]_<Condition>_<Result>");
    }

    [Fact]
    public void UnitTest_InAMethodFile_StartsWithTheMethodName()
    {
        // Arrange
        var tests = Tests.Value.Where(test => test.Kind == TestKind.Unit && test.FilePart is not null && !CrossMethodConcerns.Contains(test.FilePart)).ToList();

        // Act
        var violations = tests
            .Where(test => !test.Name.StartsWith(test.FilePart + "_", StringComparison.Ordinal)
                && !test.Name.StartsWith(test.FilePart + "Async_", StringComparison.Ordinal))
            .Select(test => test.Describe())
            .ToList();

        // Assert
        tests.ShouldNotBeEmpty("no unit test in a <Class>.<Method>.cs file found: the detection broke");
        violations.ShouldBeEmpty("a <Class>.<Method>.cs file holds the tests of that method: move the test to its method's file, or rename it");
    }

    [Fact]
    public void CrossMethodConcern_Always_NamesAnExistingFile()
    {
        // Arrange
        var parts = Sources.Value.Select(source => source.FilePart).OfType<string>().ToHashSet(StringComparer.Ordinal);

        // Act
        var stale = CrossMethodConcerns.Where(concern => !parts.Contains(concern)).ToList();

        // Assert
        stale.ShouldBeEmpty("remove the concern from CrossMethodConcerns: no test file uses it any more");
    }

    [Fact]
    public void FakerCreation_Always_UsesAConstantSeed()
    {
        // Arrange
        var creations = Sources.Value
            .SelectMany(source => source.Root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Where(IsFaker).Select(node => (source, node)))
            .ToList();

        // Act
        var violations = creations
            .Where(creation => !IsSeeded(creation.node))
            .Select(creation => $"{creation.source.Path}:{creation.node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}")
            .ToList();

        // Assert
        creations.ShouldNotBeEmpty("no Faker creation found: the detection broke");
        violations.ShouldBeEmpty("seed the Faker where it's created: new Faker().WithConstantSeed() (TestCommon)");
    }

    [Fact]
    public void Faker_Always_BelongsToOneTest()
    {
        // Arrange: Faker fields and properties, and Faker creations outside a method, local function or lambda body.
        var members = Sources.Value.SelectMany(source => source.Root.DescendantNodes()
            .Where(node => node is FieldDeclarationSyntax field ? IsFakerType(field.Declaration.Type)
                : node is PropertyDeclarationSyntax property && IsFakerType(property.Type))
            .Select(node => (source, node)));
        var creations = Sources.Value.SelectMany(source => source.Root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()
            .Where(creation => IsFaker(creation) && !creation.Ancestors().Any(IsBody))
            .Select(node => (source, node: (SyntaxNode)node)));

        // Act
        var violations = members.Concat(creations)
            .Select(found => $"{found.source.Path}:{found.node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}")
            .Distinct()
            .ToList();

        // Assert
        violations.ShouldBeEmpty("create the Faker inside the test (var faker = new Faker().WithConstantSeed();), never in a shared field or property");
    }

    // A body that runs per call: a method, constructor excluded (it would only fill a shared field), a local function or a lambda.
    private static bool IsBody(SyntaxNode node) => node is MethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax;

    private static bool HasParts(string name, int min, int max)
    {
        var parts = name.Split('_');
        return parts.Length >= min && parts.Length <= max && parts.All(NamePart.IsMatch) && char.IsUpper(parts[0][0]);
    }

    // new Faker(…) or new Faker<T>(…), and a target-typed new() whose field, local or property is declared as one of those.
    private static bool IsFaker(BaseObjectCreationExpressionSyntax creation) => creation switch
    {
        ObjectCreationExpressionSyntax explicitType => IsFakerType(explicitType.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax clause } => clause.Parent switch
        {
            VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } => IsFakerType(declaration.Type),
            PropertyDeclarationSyntax property => IsFakerType(property.Type),
            _ => false,
        },
        _ => false,
    };

    private static bool IsFakerType(TypeSyntax type) => type is IdentifierNameSyntax { Identifier.ValueText: "Faker" }
        or GenericNameSyntax { Identifier.ValueText: "Faker" } or QualifiedNameSyntax { Right.Identifier.ValueText: "Faker" };

    // The creation is the receiver of .WithConstantSeed() or Bogus's .UseSeed(…), parentheses allowed.
    private static bool IsSeeded(BaseObjectCreationExpressionSyntax creation)
    {
        SyntaxNode node = creation;
        var parent = creation.Parent;
        while (parent is ParenthesizedExpressionSyntax)
        {
            node = parent;
            parent = parent.Parent;
        }

        return parent is MemberAccessExpressionSyntax access && access.Expression == node
            && access.Name.Identifier.ValueText is "WithConstantSeed" or "UseSeed"
            && access.Parent is InvocationExpressionSyntax;
    }

    private static IEnumerable<TestMethod> TestMethods(TestSource source) => source.Root
        .DescendantNodes()
        .OfType<MethodDeclarationSyntax>()
        .Where(method => method.AttributeLists.SelectMany(list => list.Attributes).Any(IsTestAttribute))
        .Select(method => new TestMethod(source, method.Identifier.ValueText, method.GetLocation().GetLineSpan().StartLinePosition.Line + 1));

    private static bool IsTestAttribute(AttributeSyntax attribute)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        return TestAttributes.Contains(name.EndsWith("Attribute", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Attribute".Length) : name);
    }

    private static List<TestSource> ReadSources()
    {
        var tests = new DirectoryInfo(RepositoryFiles.PathOf("tests"));
        return tests.EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => (file, path: RepositoryFiles.Relative(file)))
            .Where(f => !f.path.Contains("/bin/", StringComparison.Ordinal) && !f.path.Contains("/obj/", StringComparison.Ordinal))
            .Select(f => new TestSource(f.path, CSharpSyntaxTree.ParseText(File.ReadAllText(f.file.FullName)).GetCompilationUnitRoot()))
            .ToList();
    }

    private enum TestKind
    {
        Unit,
        Integration,
        Rule,
    }

    private sealed record TestSource(string Path, CompilationUnitSyntax Root)
    {
        public TestKind Kind => Path.StartsWith(RuleTestsFolder, StringComparison.Ordinal) ? TestKind.Rule
            : Path.StartsWith(IntegrationTestsFolder, StringComparison.Ordinal) ? TestKind.Integration
            : TestKind.Unit;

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

    private sealed record TestMethod(TestSource Source, string Name, int Line)
    {
        public TestKind Kind => Source.Kind;

        public string? FilePart => Source.FilePart;

        public string Describe() => $"{Source.Path}:{Line} {Name}";
    }
}
