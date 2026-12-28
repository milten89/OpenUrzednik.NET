using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// testing.md: the flat file's FsCheck properties run with a fixed seed in CI and with a random seed in the weekly `property` job of
// mutation.yml, which lists them by `--filter-method`. A property missing from that list never runs with a random seed (#479:
// the multi-buffer SHA-512 property). A test is a property when its body, or a helper of its class that it calls, calls
// PropertyChecks.Create.
public class WeeklyPropertiesTest
{
    private static readonly Regex Filter = new(@"--filter-method\s+""\*\.(?<name>\w+)""", RegexOptions.CultureInvariant, RegexTimeouts.Default);

    [Fact]
    public void PropertyTest_Always_IsInTheWeeklyJobsFilterList()
    {
        // Arrange
        var properties = PropertyTests(TestSources.Methods, TestSources.All).Select(test => test.Name).Distinct().ToList();
        var listed = Listed(RepositoryFiles.Read(".github/workflows/mutation.yml"));

        // Act
        var missing = Missing(properties, listed);

        // Assert
        properties.ShouldNotBeEmpty("no test that calls PropertyChecks.Create found: the detection broke");
        missing.ShouldBeEmpty("a test that calls PropertyChecks.Create runs with a random seed only when the `property` job of "
            + ".github/workflows/mutation.yml lists it: add `--filter-method \"*.<name>\"` for it to the job's `dotnet test` command");
    }

    [Fact]
    public void WeeklyFilter_Always_NamesAPropertyTest()
    {
        // Arrange
        var properties = PropertyTests(TestSources.Methods, TestSources.All).Select(test => test.Name).ToHashSet(StringComparer.Ordinal);
        var listed = Listed(RepositoryFiles.Read(".github/workflows/mutation.yml"));

        // Act
        var stale = listed.Where(name => !properties.Contains(name)).ToList();

        // Assert
        stale.ShouldBeEmpty("the `property` job of mutation.yml filters on a test that doesn't call PropertyChecks.Create (renamed or removed): "
            + "fix or remove its `--filter-method`");
    }

    [Fact]
    public void Missing_ATestWithoutAFilter_IsListedWithTheRuleAndTheFix()
    {
        // Arrange
        var workflow = "dotnet test --filter-method \"*.Compute_Random_Agrees\" --filter-method \"*.Read_Random_Matches\"";
        var code = """
            class T
            {
                [Fact] public void Compute_Random_Agrees() { var c = PropertyChecks.Create(1, 2); }
                [Fact] public void Read_Random_Matches() { var c = PropertyChecks.Create(1, 2); }
                [Theory] public void Decode_Random_Agrees(int w) { Check(); }
                private static void Check() { var c = PropertyChecks.Create(1, 2); }
                [Fact] public void Other() { }
            }
            """;
        var (tests, sources) = Snippet(code);

        // Act
        var properties = PropertyTests(tests, sources).Select(test => test.Name).ToList();
        var missing = Missing(properties, Listed(workflow));

        // Assert
        properties.ShouldBe(["Compute_Random_Agrees", "Read_Random_Matches", "Decode_Random_Agrees"]);
        missing.ShouldBe(["Decode_Random_Agrees"]);
    }

    private static List<string> Listed(string workflow)
    {
        var job = workflow.Substring(workflow.IndexOf("--filter-method", StringComparison.Ordinal));
        return Filter.Matches(job).Cast<Match>().Select(match => match.Groups["name"].Value).ToList();
    }

    private static List<string> Missing(IEnumerable<string> properties, IReadOnlyCollection<string> listed)
        => properties.Where(name => !listed.Contains(name)).ToList();

    private static IEnumerable<TestMethod> PropertyTests(IEnumerable<TestMethod> tests, IReadOnlyList<TestSource> sources)
    {
        // The methods of each class (all its parts) by name, built once: the tests are thousands.
        var methods = sources.SelectMany(source => source.Roots)
            .SelectMany(root => root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            .SelectMany(type => type.Members.OfType<MethodDeclarationSyntax>().Select(method => (Class: type.Identifier.ValueText, Method: method)))
            .Where(entry => CallsCreate(entry.Method))
            .Select(entry => (entry.Class, entry.Method.Identifier.ValueText))
            .ToHashSet();
        return tests.Where(test => CallsCreate(test.Declaration)
                                   || CalledNames(test.Declaration).Any(name => methods.Contains((test.ClassName ?? string.Empty, name))));
    }

    private static bool CallsCreate(MethodDeclarationSyntax method) => method.DescendantNodes().OfType<InvocationExpressionSyntax>()
        .Any(call => call.Expression is MemberAccessExpressionSyntax
        {
            Expression: IdentifierNameSyntax { Identifier.ValueText: "PropertyChecks" },
            Name.Identifier.ValueText: "Create",
        });

    private static IEnumerable<string> CalledNames(MethodDeclarationSyntax method) => method.DescendantNodes().OfType<InvocationExpressionSyntax>()
        .Select(call => (call.Expression as IdentifierNameSyntax)?.Identifier.ValueText)
        .OfType<string>()
        .Distinct();

    private static (IReadOnlyList<TestMethod> Tests, IReadOnlyList<TestSource> Sources) Snippet(string code)
    {
        var source = new TestSource("snippet.cs", [CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot()]);
        var tests = source.Roots[0].DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => method.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => TestSources.AttributeName(attribute) is "Fact" or "Theory"))
            .Select(method => new TestMethod(source, method.Identifier.ValueText, 1, method))
            .ToList();
        return (tests, [source]);
    }
}
