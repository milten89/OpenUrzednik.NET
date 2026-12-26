#:package Microsoft.CodeAnalysis.CSharp
#:property TargetFrameworks=net10.0
#:property PublishAot=false

// Tells tests/Mutation/run.py which changed C# files changed their code, so a change to comments, XML docs or whitespace selects no mutation
// shard. Arguments: pairs of files, the old and the new version of each changed file. Prints the 0-based index of every pair whose
// code differs, one per line. Roslyn compares the syntax trees without trivia; the trivia that changes what is compiled or mutated
// counts as code: preprocessor directives, the text of inactive #if branches, and Stryker comments (// Stryker disable ...).
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

if (args.Length % 2 != 0)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run CodeChanges.cs <old file> <new file> [<old file> <new file> ...]").ConfigureAwait(false);
    return 2;
}

for (var i = 0; i < args.Length; i += 2)
{
    var oldTree = CSharpSyntaxTree.ParseText(await File.ReadAllTextAsync(args[i]).ConfigureAwait(false));
    var newTree = CSharpSyntaxTree.ParseText(await File.ReadAllTextAsync(args[i + 1]).ConfigureAwait(false));
    if (!SyntaxFactory.AreEquivalent(oldTree, newTree, topLevel: false) || !CodeTrivia(oldTree).SequenceEqual(CodeTrivia(newTree), StringComparer.Ordinal))
        Console.WriteLine(i / 2);
}

return 0;

// The trivia that changes the build or the mutants, each item without its surrounding whitespace.
static IEnumerable<string> CodeTrivia(SyntaxTree tree) =>
    tree.GetRoot().DescendantTrivia(descendIntoTrivia: true)
        .Where(trivia => trivia.IsDirective || trivia.IsKind(SyntaxKind.DisabledTextTrivia) || IsStrykerComment(trivia))
        .Select(trivia => string.Join(' ', trivia.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

static bool IsStrykerComment(SyntaxTrivia trivia) =>
    (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
    && trivia.ToString().Contains("Stryker", StringComparison.OrdinalIgnoreCase);
