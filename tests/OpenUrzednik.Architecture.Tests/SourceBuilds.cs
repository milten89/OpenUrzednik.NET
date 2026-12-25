using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

/// <summary>
/// The builds a C# file of the repository can be part of, for the checks that read code as syntax: a file with <c>#if</c> is parsed
/// once per build, so every branch some build compiles is checked.
/// </summary>
internal static class SourceBuilds
{
    private static readonly Lazy<IReadOnlyList<string[]>> BuildSymbols = new(() => Builds().ToList());

    private static readonly Lazy<IReadOnlyList<CSharpParseOptions>> Options = new(() => BuildSymbols.Value
        .Select(symbols => new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: symbols))
        .ToList());

    /// <summary>
    /// The symbols the SDK defines for each build: netstandard2.0 (src/Directory.Build.props), net472 (tests/Directory.Build.props;
    /// it compiles the shared polyfills), TestCommon's net472 build with its linked Path.Join polyfill, and every .NET target of
    /// the root Directory.Build.props.
    /// </summary>
    public static IReadOnlyList<string[]> Symbols => BuildSymbols.Value;

    /// <summary>The number of builds: the length of <see cref="Parse"/>'s result for a file with <c>#if</c>.</summary>
    public static int Count => BuildSymbols.Value.Count;

    /// <summary>
    /// One tree per build (in the order of <see cref="Symbols"/>) when <paramref name="text"/> has <c>#if</c>; otherwise one tree,
    /// which every build reads.
    /// </summary>
    public static SyntaxTree[] Parse(string text)
        => Regex.IsMatch(text, @"^[ \t]*#[ \t]*if\b", RegexOptions.Multiline, RegexTimeouts.Default)
            ? Options.Value.Select(options => CSharpSyntaxTree.ParseText(text, options)).ToArray()
            : [CSharpSyntaxTree.ParseText(text, Options.Value[0])];

    private static IEnumerable<string[]> Builds()
    {
        yield return ["NETSTANDARD", "NETSTANDARD2_0", .. OrGreater("NETSTANDARD", ["1_0", "1_1", "1_2", "1_3", "1_4", "1_5", "1_6", "2_0"])];
        string[] net472 = ["NETFRAMEWORK", "NET472", .. OrGreater("NET", ["20", "30", "35", "40", "45", "451", "452", "46", "461", "462", "47", "471", "472"])];
        yield return net472;
        // TestCommon's net472 build (and the benchmarks' net4* builds, which define the same symbol), which link
        // src/Polyfills/PathPolyfills.cs as the test projects' and the benchmarks' copy.
        yield return [.. net472, "OPEN_URZEDNIK_LINKED_POLYFILL"];
        var targets = Regex.Match(RepositoryFiles.Read("Directory.Build.props"), @"<TargetFrameworks>(?<targets>[^<]+)</TargetFrameworks>", RegexOptions.None, RegexTimeouts.Default).Groups["targets"].Value;
        foreach (var major in Regex.Matches(targets, @"\bnet(?<major>\d+)\.0\b", RegexOptions.None, RegexTimeouts.Default).Cast<Match>().Select(match => int.Parse(match.Groups["major"].Value, System.Globalization.CultureInfo.InvariantCulture)))
        {
            yield return ["NET", "NETCOREAPP", Invariant($"NET{major}_0"),
                .. OrGreater("NETCOREAPP", ["1_0", "1_1", "2_0", "2_1", "2_2", "3_0", "3_1"]),
                .. OrGreater("NET", Enumerable.Range(5, major - 4).Select(version => Invariant($"{version}_0")))];
        }
    }

    private static IEnumerable<string> OrGreater(string prefix, IEnumerable<string> versions)
        => versions.Select(version => $"{prefix}{version}_OR_GREATER");
}
