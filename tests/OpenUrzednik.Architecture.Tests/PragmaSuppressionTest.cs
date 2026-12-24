using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0030 and .claude/rules/code-conventions.md: a warning is fixed, or suppressed for one place with its reason. A
// `#pragma warning disable` names its rules, says why on the same line (`#pragma warning disable ID // reason`) and is
// restored later in the same file (`#pragma warning restore ID`), so it covers only the lines between. Checked as syntax, with
// no compilation, over the C# files of src/, tests/, samples/ and benchmarks/; a file with #if is read once per build
// (SourceBuilds), so a pragma in any branch is found.
public class PragmaSuppressionTest
{
    private static readonly string[] Folders = ["src", "tests", "samples", "benchmarks"];

    private static readonly Lazy<IReadOnlyList<PragmaFile>> Files = new(ReadFiles);

    [Fact]
    public void PragmaWarningDisable_InRepositoryCode_NamesItsRules()
    {
        // Act
        var violations = Files.Value.SelectMany(file => file.Disables.Where(pragma => pragma.Codes.Count == 0).Select(file.Describe)).ToList();

        // Assert
        Files.Value.ShouldContain(file => file.Disables.Count != 0, "no #pragma warning disable found: the detection broke");
        violations.ShouldBeEmpty("name the rules a #pragma warning disable suppresses: one without IDs hides every warning");
    }

    [Fact]
    public void PragmaWarningDisable_InRepositoryCode_SaysWhy()
    {
        // Act
        var violations = Files.Value.SelectMany(file => file.Disables.Where(pragma => !pragma.HasReason).Select(file.Describe)).ToList();

        // Assert
        violations.ShouldBeEmpty("write the reason on the same line: #pragma warning disable ID // reason");
    }

    [Fact]
    public void PragmaWarningDisable_InRepositoryCode_IsRestored()
    {
        // Act
        var violations = Files.Value.SelectMany(file => file.Disables
                .SelectMany(pragma => pragma.Codes.Where(code => !file.IsRestoredAfter(pragma, code)).Select(code => $"{file.Describe(pragma)} ({code})")))
            .ToList();

        // Assert
        violations.ShouldBeEmpty("restore every rule a #pragma warning disable turns off later in the same file: #pragma warning restore ID");
    }

    [Theory]
    [InlineData("#pragma warning disable CA2000 // the caller disposes it\nclass C { }\n#pragma warning restore CA2000\n", 0, 0, 0)]
    [InlineData("#pragma warning disable CA2000\nclass C { }\n#pragma warning restore CA2000\n", 0, 1, 0)]
    [InlineData("#pragma warning disable CA2000 //\nclass C { }\n#pragma warning restore CA2000\n", 0, 1, 0)]
    [InlineData("#pragma warning disable CA2000 // the caller disposes it\nclass C { }\n", 0, 0, 1)]
    [InlineData("#pragma warning disable CA2000, IDISP001 // the caller disposes it\nclass C { }\n#pragma warning restore CA2000\n", 0, 0, 1)]
    [InlineData("#pragma warning restore CA2000\n#pragma warning disable CA2000 // the caller disposes it\nclass C { }\n", 0, 0, 1)]
    [InlineData("#pragma warning disable // everything\nclass C { }\n#pragma warning restore\n", 1, 0, 0)]
    [InlineData("#if NET\n#pragma warning disable CA2000\n#endif\nclass C { }\n", 0, 1, 1)]
    public void PragmaCheck_OnASnippet_FindsEachKindOfViolation(string source, int withoutRules, int withoutReason, int notRestored)
    {
        // Arrange
        var file = PragmaFile.Parse("snippet.cs", source);

        // Act
        var rules = file.Disables.Count(pragma => pragma.Codes.Count == 0);
        var reasons = file.Disables.Count(pragma => !pragma.HasReason);
        var restores = file.Disables.Sum(pragma => pragma.Codes.Count(code => !file.IsRestoredAfter(pragma, code)));

        // Assert
        rules.ShouldBe(withoutRules);
        reasons.ShouldBe(withoutReason);
        restores.ShouldBe(notRestored);
    }

    private static List<PragmaFile> ReadFiles() => Folders
        .SelectMany(folder => new DirectoryInfo(RepositoryFiles.PathOf(folder)).EnumerateFiles("*.cs", SearchOption.AllDirectories))
        .Select(file => (file, path: RepositoryFiles.Relative(file)))
        .Where(f => !f.path.Contains("/bin/", StringComparison.Ordinal) && !f.path.Contains("/obj/", StringComparison.Ordinal))
        .Select(f => PragmaFile.Parse(f.path, File.ReadAllText(f.file.FullName)))
        .ToList();

    private sealed record Pragma(int Line, bool IsDisable, IReadOnlyList<string> Codes, bool HasReason);

    private sealed class PragmaFile(string path, IReadOnlyList<Pragma> pragmas)
    {
        public List<Pragma> Disables { get; } = pragmas.Where(pragma => pragma.IsDisable).ToList();

        // Each build's tree of a file with #if: a pragma in an inactive branch is disabled text, not a directive, in that tree.
        public static PragmaFile Parse(string path, string text)
        {
            var pragmas = SourceBuilds.Parse(text)
                .SelectMany(tree => tree.GetRoot().DescendantTrivia(descendIntoTrivia: true))
                .Where(trivia => trivia.IsKind(SyntaxKind.PragmaWarningDirectiveTrivia))
                .Select(trivia => (PragmaWarningDirectiveTriviaSyntax)trivia.GetStructure()!)
                .Select(ToPragma)
                .Distinct(PragmaComparer.Instance)
                .OrderBy(pragma => pragma.Line)
                .ToList();
            return new PragmaFile(path, pragmas);
        }

        public bool IsRestoredAfter(Pragma disable, string code) => pragmas
            .Any(pragma => !pragma.IsDisable && pragma.Line > disable.Line && (pragma.Codes.Count == 0 || pragma.Codes.Contains(code, StringComparer.Ordinal)));

        public string Describe(Pragma pragma) => FormattableString.Invariant($"{path}:{pragma.Line}");

        private static Pragma ToPragma(PragmaWarningDirectiveTriviaSyntax directive)
        {
            var line = directive.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var isDisable = directive.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword);
            var codes = directive.ErrorCodes.Select(code => code.ToString().Trim()).ToList();
            var hasReason = directive.DescendantTrivia()
                .Any(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && trivia.ToString().TrimStart('/').Trim().Length != 0);
            return new Pragma(line, isDisable, codes, hasReason);
        }
    }

    // One pragma is found once per build that compiles it.
    private sealed class PragmaComparer : IEqualityComparer<Pragma>
    {
        public static readonly PragmaComparer Instance = new();

        public bool Equals(Pragma? x, Pragma? y) => x?.Line == y?.Line;

        public int GetHashCode(Pragma obj) => obj.Line;
    }
}
