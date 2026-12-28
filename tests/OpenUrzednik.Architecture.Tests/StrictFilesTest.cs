using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// Stryker skill, section 5: a file on a strict list of tests/Mutation/shards.json is gated at 100 %, and Stryker compiles all its
// mutants together. A pattern variable or an out variable declared inside `&&`, `||` or a ternary's condition makes mutants that
// don't compile (CS0165, CS0128: the mutant leaves the variable unassigned or declares it twice), and the compiler's error then
// discards the compilable mutants around it, which no test ever sees (#446). The fix is a local declared in its own statement
// first. Checked on syntax, with no compilation, in every build a file can be part of (SourceBuilds).
public class StrictFilesTest
{
    // The syntax a variable declaration can't cross: its own statement, a lambda or a local function (they scope the variable),
    // and a switch arm or label (its pattern variables belong to the arm, not to a condition around the switch).
    private static readonly Type[] ScopeTypes =
    [
        typeof(StatementSyntax), typeof(AnonymousFunctionExpressionSyntax), typeof(LocalFunctionStatementSyntax),
        typeof(SwitchExpressionArmSyntax), typeof(SwitchLabelSyntax), typeof(ArrowExpressionClauseSyntax),
    ];

    [Fact]
    public void StrictFile_Always_DeclaresNoVariableInsideACondition()
    {
        // Arrange
        var files = StrictSourceFiles().ToList();

        // Act
        var violations = files
            .SelectMany(file => Violations(file.Path, SourceBuilds.Parse(File.ReadAllText(RepositoryFiles.PathOf(file.Path)))))
            .Distinct()
            .ToList();

        // Assert
        files.ShouldNotBeEmpty("no strict file found in tests/Mutation/shards.json: the detection broke");
        violations.ShouldBeEmpty("a strict file (tests/Mutation/shards.json) declares no pattern variable or `out var` inside `&&`, `||` or a ternary's "
            + "condition (stryker skill, section 5): declare the local in its own statement first, then test it (`TryGet(out var x)` as a "
            + "statement, `is not null` on a local)");
    }

    [Fact]
    public void Violations_PatternVariableInAndCondition_IsFlagged()
    {
        // Act
        var violations = Violations("A.cs", Parse("class A { bool M(object o) => o is string s && s.Length > 0; }"));

        // Assert
        violations.ShouldBe(["A.cs:1 declares a variable inside `&&`, `||` or a ternary's condition"]);
    }

    [Theory]
    [InlineData("int M(object o) => o is { } value || o is null ? 1 : 2;")]
    [InlineData("int M(object o) => o is int code ? code : 0;")]
    [InlineData("int M(string t) => int.TryParse(t, out var n) ? n : 0;")]
    [InlineData("bool M(string t) => t.Length > 0 && int.TryParse(t, out var n);")]
    [InlineData("bool M(object o) => o is var x || x is null;")]
    [InlineData("bool M(object o) => o is { Length: var n } && n > 0;")]
    public void Violations_VariableInAConditionOfAnyShape_IsFlagged(string member)
    {
        // Act
        var violations = Violations("A.cs", Parse("class A { " + member + " }"));

        // Assert
        violations.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("void M(object o) { if (o is string s) { _ = s; } }")]
    [InlineData("void M(object o) { var ok = o is string; _ = ok; }")]
    [InlineData("bool M(string t) { var parsed = int.TryParse(t, out var n); return parsed && n > 0; }")]
    [InlineData("bool M(object o) => o is not null && o is not string;")]
    [InlineData("int M(object o) => o switch { int i when i > 0 && i < 9 => i, _ => 0 };")]
    public void Violations_VariableInItsOwnStatementOrScope_IsNotFlagged(string member)
    {
        // Act
        var violations = Violations("A.cs", Parse("class A { " + member + " }"));

        // Assert
        violations.ShouldBeEmpty();
    }

    // The files of src/ that a strict glob of a shard names.
    private static IEnumerable<(string Path, string Shard)> StrictSourceFiles()
    {
        using var shards = JsonDocument.Parse(RepositoryFiles.Read("tests/Mutation/shards.json"));
        var globs = new List<(string Shard, Regex Regex)>();
        using var shardList = shards.RootElement.GetProperty("shards").EnumerateObject();
        foreach (var shard in shardList)
        {
            using var strict = shard.Value.GetProperty("strict").EnumerateArray();
            globs.AddRange(strict.Select(glob => (shard.Name, ProjectListsTest.GlobRegex(glob.GetString()!))));
        }

        return new DirectoryInfo(RepositoryFiles.PathOf("src")).EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => RepositoryFiles.Relative(file))
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal))
            .Select(path => (Path: path, Shard: globs.Find(glob => glob.Regex.IsMatch(path)).Shard))
            .Where(file => file.Shard is not null);
    }

    private static SyntaxTree[] Parse(string code) => SourceBuilds.Parse(code);

    private static List<string> Violations(string path, SyntaxTree[] trees)
        => trees
            .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<SingleVariableDesignationSyntax>()
                .Where(IsInCondition)
                .Select(designation => string.Create(CultureInfo.InvariantCulture, $"{path}:{designation.GetLocation().GetLineSpan().StartLinePosition.Line + 1} ")
                    + "declares a variable inside `&&`, `||` or a ternary's condition"))
            .Distinct()
            .ToList();

    // Walks up to the statement (or lambda) that holds the declaration: a logical `&&` or `||` on the way, or a ternary whose
    // condition holds the declaration, is the shape.
    private static bool IsInCondition(SingleVariableDesignationSyntax designation)
    {
        SyntaxNode child = designation;
        for (var node = designation.Parent; node is not null && !IsScope(node); node = node.Parent)
        {
            if (node is BinaryExpressionSyntax binary && binary.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression)
                return true;
            if (node is ConditionalExpressionSyntax conditional && conditional.Condition == child)
                return true;
            child = node;
        }

        return false;
    }

    private static bool IsScope(SyntaxNode node) => Array.Exists(ScopeTypes, type => type.IsInstanceOfType(node));
}
