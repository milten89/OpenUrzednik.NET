#:package Microsoft.CodeAnalysis.CSharp
#:property TargetFrameworks=net10.0
#:property PublishAot=false

// Tells tests/Mutation/run.py which changed C# files changed their code, so a change to comments, XML docs or whitespace selects no
// mutation shard. Arguments: pairs of files, the old and the new version of each changed file. Prints the 0-based index of every pair
// whose code differs, one per line.
// Roslyn compares the syntax trees without trivia, once per target's preprocessor symbols, so the code of every #if branch the
// targets compile is compared as code. The trivia that changes what is compiled or mutated counts as code, with the token it sits
// at: preprocessor directives, the text of a branch no target compiles, and Stryker comments (// Stryker disable ...), so moving
// one is a change too.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

if (args.Length % 2 != 0)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run CodeChanges.cs <old file> <new file> [<old file> <new file> ...]").ConfigureAwait(false);
    return 2;
}

for (var i = 0; i < args.Length; i += 2)
{
    var oldText = await File.ReadAllTextAsync(args[i]).ConfigureAwait(false);
    var newText = await File.ReadAllTextAsync(args[i + 1]).ConfigureAwait(false);
    if (Targets.Symbols.Any(symbols => !SameCode(oldText, newText, symbols)))
        Console.WriteLine(i / 2);
}

return 0;

static bool SameCode(string oldText, string newText, string[] symbols)
{
    var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest).WithPreprocessorSymbols(symbols);
    var oldTree = CSharpSyntaxTree.ParseText(oldText, options);
    var newTree = CSharpSyntaxTree.ParseText(newText, options);
    return SyntaxFactory.AreEquivalent(oldTree, newTree, topLevel: false) && CodeTrivia(oldTree).SequenceEqual(CodeTrivia(newTree));
}

// The trivia that changes the build or the mutants: each item's token (its index among the file's tokens) and text, without the
// surrounding whitespace.
static IEnumerable<(int Token, string Text)> CodeTrivia(SyntaxTree tree)
{
    var root = tree.GetRoot();
    var tokens = new Dictionary<int, int>();
    foreach (var token in root.DescendantTokens())
        tokens[token.SpanStart] = tokens.Count;
    return root.DescendantTrivia()
        .Where(trivia => trivia.IsDirective || trivia.IsKind(SyntaxKind.DisabledTextTrivia) || IsStrykerComment(trivia))
        .Select(trivia => (tokens.GetValueOrDefault(trivia.Token.SpanStart, -1),
                           string.Join(' ', trivia.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
}

static bool IsStrykerComment(SyntaxTrivia trivia) =>
    (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
    && trivia.ToString().Contains("Stryker", StringComparison.OrdinalIgnoreCase);

/// <summary>The preprocessor symbols of each target the libraries and tests build for (ADR-0005), plus the repository's own.</summary>
internal static class Targets
{
    internal static readonly string[][] Symbols =
    [
        ["NETSTANDARD", "NETSTANDARD2_0", "NETSTANDARD2_0_OR_GREATER", "TRACE"],
        ["NETFRAMEWORK", "NET472", "NET472_OR_GREATER", "NET47_OR_GREATER", "NET46_OR_GREATER", "NET45_OR_GREATER", "NET40_OR_GREATER", "TRACE",
         "OPEN_URZEDNIK_LINKED_POLYFILL"],
        ["NET", "NETCOREAPP", "NET8_0", "NET8_0_OR_GREATER", "NET7_0_OR_GREATER", "NET6_0_OR_GREATER", "NET5_0_OR_GREATER", "TRACE"],
        ["NET", "NETCOREAPP", "NET10_0", "NET10_0_OR_GREATER", "NET9_0_OR_GREATER", "NET8_0_OR_GREATER", "NET7_0_OR_GREATER", "NET6_0_OR_GREATER",
         "NET5_0_OR_GREATER", "TRACE"],
    ];
}
