using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0030 and .claude/rules/code-conventions.md: a warning is fixed, or suppressed for one place with its reason. A
// `#pragma warning disable` names its rules, says why on the same line (`#pragma warning disable ID // reason`) and is
// restored later in the same file (`#pragma warning restore ID`), so it covers only the lines between. A CodeQL suppression
// (`// codeql[<query id>] reason`) names its query and says why on the same line, and an [assembly: SuppressMessage(...)] names
// the member it covers (Target): one without a Target silences the rule in the whole project. Checked as syntax, with no
// compilation, over the C# files of src/, tests/, samples/ and benchmarks/; a file with #if is read once per build
// (SourceBuilds), so a suppression in any branch is found.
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

    [Fact]
    public void CodeqlSuppression_InRepositoryCode_NamesItsQueryAndSaysWhy()
    {
        // Act
        var violations = Files.Value.SelectMany(file => file.CodeqlComments.Where(comment => !comment.IsValid).Select(comment => file.Describe(comment.Line))).ToList();

        // Assert
        Files.Value.ShouldContain(file => file.CodeqlComments.Count != 0, "no // codeql[...] comment found: the detection broke");
        violations.ShouldBeEmpty("name the query and write the reason on the same line: // codeql[<query id>] reason");
    }

    [Fact]
    public void AssemblySuppressMessage_InRepositoryCode_NamesItsTarget()
    {
        // Act
        var violations = Files.Value.SelectMany(file => file.AssemblySuppressions.Where(suppression => !suppression.HasTarget).Select(suppression => file.Describe(suppression.Line))).ToList();

        // Assert
        Files.Value.ShouldContain(file => file.AssemblySuppressions.Count != 0, "no [assembly: SuppressMessage(...)] found: the detection broke");
        violations.ShouldBeEmpty("give an [assembly: SuppressMessage(...)] a Target (and Scope): without one it silences the rule in the whole project; prefer the attribute on the member");
    }

    [Theory]
    [InlineData("// codeql[cs/path-combine] The second part is a constant file name.\nclass C { }\n", 1, 0)]
    [InlineData("class C\n{\n    void M() { } // codeql[cs/path-combine] The second part is a constant file name.\n}\n", 1, 0)]
    [InlineData("// codeql[cs/path-combine]\nclass C { }\n", 1, 1)]
    [InlineData("// codeql[cs/path-combine]   \nclass C { }\n", 1, 1)]
    [InlineData("// codeql[] a reason without a query\nclass C { }\n", 1, 1)]
    [InlineData("#if NET\n// codeql[cs/path-combine]\n#endif\nclass C { }\n", 1, 1)]
    [InlineData("class C { string S = \"// codeql[cs/path-combine]\"; }\n", 0, 0)]
    [InlineData("// See codeql's docs.\nclass C { }\n", 0, 0)]
    public void CodeqlCheck_OnASnippet_FindsCommentsWithoutAReason(string source, int comments, int invalid)
    {
        // Arrange
        var file = PragmaFile.Parse("snippet.cs", source);

        // Act
        var found = file.CodeqlComments.Count;
        var withoutReason = file.CodeqlComments.Count(comment => !comment.IsValid);

        // Assert
        found.ShouldBe(comments);
        withoutReason.ShouldBe(invalid);
    }

    [Theory]
    [InlineData("[assembly: SuppressMessage(\"Major Code Smell\", \"S107:Too many parameters\", Scope = \"member\", Target = \"~M:C.M\", Justification = \"reason\")]\n", 1, 0)]
    [InlineData("[assembly: SuppressMessage(\"Major Code Smell\", \"S107:Too many parameters\", Justification = \"reason\")]\n", 1, 1)]
    [InlineData("[assembly: System.Diagnostics.CodeAnalysis.SuppressMessageAttribute(\"Major Code Smell\", \"S107:Too many parameters\")]\n", 1, 1)]
    [InlineData("[module: SuppressMessage(\"Major Code Smell\", \"S107:Too many parameters\", Justification = \"reason\")]\n", 1, 1)]
    [InlineData("#if !NET\n[assembly: SuppressMessage(\"Major Code Smell\", \"S107:Too many parameters\", Justification = \"reason\")]\n#endif\n", 1, 1)]
    [InlineData("[assembly: InternalsVisibleTo(\"Other\")]\n[SuppressMessage(\"Major Code Smell\", \"S107:Too many parameters\", Justification = \"reason\")]\nclass C { }\n", 0, 0)]
    public void AssemblySuppressionCheck_OnASnippet_FindsSuppressionsWithoutATarget(string source, int suppressions, int withoutTarget)
    {
        // Arrange
        var file = PragmaFile.Parse("snippet.cs", source);

        // Act
        var found = file.AssemblySuppressions.Count;
        var untargeted = file.AssemblySuppressions.Count(suppression => !suppression.HasTarget);

        // Assert
        found.ShouldBe(suppressions);
        untargeted.ShouldBe(withoutTarget);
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

    private sealed record CodeqlComment(int Line, bool IsValid);

    private sealed record AssemblySuppression(int Line, bool HasTarget);

    private sealed class PragmaFile(string path, IReadOnlyList<Pragma> pragmas, IReadOnlyList<CodeqlComment> codeqlComments, IReadOnlyList<AssemblySuppression> assemblySuppressions)
    {
        // As CodeQL's AlertSuppression.ql reads it: `// codeql[<query id>]`, then the reason.
        private static readonly Regex CodeqlCommentPattern = new(@"^//\s*codeql\[(?<query>[^\]]*)\](?<reason>.*)$", RegexOptions.CultureInvariant, RegexTimeouts.Default);

        public List<Pragma> Disables { get; } = pragmas.Where(pragma => pragma.IsDisable).ToList();

        public IReadOnlyList<CodeqlComment> CodeqlComments => codeqlComments;

        public IReadOnlyList<AssemblySuppression> AssemblySuppressions => assemblySuppressions;

        // Each build's tree of a file with #if: a pragma in an inactive branch is disabled text, not a directive, in that tree.
        public static PragmaFile Parse(string path, string text)
        {
            var trees = SourceBuilds.Parse(text);
            var trivia = trees.SelectMany(tree => tree.GetRoot().DescendantTrivia(descendIntoTrivia: true)).ToList();
            var pragmas = trivia
                .Where(item => item.IsKind(SyntaxKind.PragmaWarningDirectiveTrivia))
                .Select(item => (PragmaWarningDirectiveTriviaSyntax)item.GetStructure()!)
                .Select(ToPragma)
                .Distinct(PragmaComparer.Instance)
                .OrderBy(pragma => pragma.Line)
                .ToList();
            var codeqlComments = trivia
                .Where(item => item.IsKind(SyntaxKind.SingleLineCommentTrivia))
                .Select(item => (line: LineOf(item.GetLocation()), match: CodeqlCommentPattern.Match(item.ToString())))
                .Where(comment => comment.match.Success)
                .Select(comment => new CodeqlComment(comment.line, comment.match.Groups["query"].Value.Trim().Length != 0 && comment.match.Groups["reason"].Value.Trim().Length != 0))
                .GroupBy(comment => comment.Line)
                .Select(group => group.First())
                .ToList();
            var assemblySuppressions = trees
                .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<AttributeListSyntax>())
                .Where(list => list.Target is { } target && (target.Identifier.IsKind(SyntaxKind.AssemblyKeyword) || target.Identifier.IsKind(SyntaxKind.ModuleKeyword)))
                .SelectMany(list => list.Attributes)
                .Where(IsSuppressMessage)
                .Select(attribute => new AssemblySuppression(LineOf(attribute.GetLocation()), HasTarget(attribute)))
                .GroupBy(suppression => suppression.Line)
                .Select(group => group.First())
                .ToList();
            return new PragmaFile(path, pragmas, codeqlComments, assemblySuppressions);
        }

        public bool IsRestoredAfter(Pragma disable, string code) => pragmas
            .Any(pragma => !pragma.IsDisable && pragma.Line > disable.Line && (pragma.Codes.Count == 0 || pragma.Codes.Contains(code, StringComparer.Ordinal)));

        public string Describe(Pragma pragma) => Describe(pragma.Line);

        public string Describe(int line) => FormattableString.Invariant($"{path}:{line}");

        private static int LineOf(Location location) => location.GetLineSpan().StartLinePosition.Line + 1;

        private static bool IsSuppressMessage(AttributeSyntax attribute)
        {
            var name = attribute.Name is QualifiedNameSyntax qualified ? qualified.Right.Identifier.Text : attribute.Name.ToString();
            return name is "SuppressMessage" or "SuppressMessageAttribute";
        }

        private static bool HasTarget(AttributeSyntax attribute) => attribute.ArgumentList is { } arguments
            && arguments.Arguments.Any(argument => argument.NameEquals?.Name.Identifier.Text == "Target");


        private static Pragma ToPragma(PragmaWarningDirectiveTriviaSyntax directive)
        {
            var line = LineOf(directive.GetLocation());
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
