using System.Text;

using OpenUrzednik.Benchmarks.Data;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// The checks both sides of the library comparison measure (#465), on the data set's day: <c>pairs</c> writes them into the data set's
/// folder (<see cref="FileName"/>) and both <c>CheckComparisonBenchmarks</c> classes, this project's and
/// <c>OpenUrzednik.Benchmarks.ThirdParty</c>'s, read them, so both check the same pairs. One line per case, <c>name;nip;account;answer</c>:
/// a listed pair, a miss at the bank with the most masks, a virtual-account hit, then every other candidate pair. <c>CheckMany</c> checks
/// every line, in order, repeated to <see cref="BatchSize"/> pairs.
/// </summary>
/// <remarks>
/// The day's file holds only hashes, so the listed pairs can't come from it: they come from a candidate file of NIP and account pairs
/// (<see cref="CandidatesPath"/>), kept in the cache folder like the data, never in the repository, and <c>pairs</c> keeps those the
/// package finds on that day.
/// </remarks>
internal sealed class ComparisonSet
{
    /// <summary>The cases' file in the data set's folder.</summary>
    internal const string FileName = "comparison.txt";

    /// <summary>The environment variable naming the candidate file; without it, <see cref="CandidatesFileName"/> in the cache folder.</summary>
    internal const string CandidatesVariable = "OUN_BENCH_CHECK_PAIRS";

    /// <summary>The candidate file's name in the cache folder.</summary>
    internal const string CandidatesFileName = "check-pairs.txt";

    /// <summary>The pairs of one <c>CheckMany</c> call.</summary>
    internal const int BatchSize = 1024;

    internal const string ListedName = "listed";
    internal const string MissAtMaskedBankName = "miss-masked-bank";
    internal const string VirtualHitName = "virtual";
    internal const string CandidateName = "candidate";

    private const string NotFound = "none";
    private const string Active = "active";
    private const string Exempt = "exempt";
    private const string VirtualSuffix = "-virtual";

    private ComparisonSet(IReadOnlyList<ComparisonCase> cases)
    {
        Cases = cases;
        Listed = Single(cases, ListedName);
        MissAtMaskedBank = Single(cases, MissAtMaskedBankName);
        VirtualHit = Single(cases, VirtualHitName);
    }

    /// <summary>Every case, in the file's order.</summary>
    internal IReadOnlyList<ComparisonCase> Cases { get; }

    /// <summary>A pair on the active list, found without a mask.</summary>
    internal ComparisonCase Listed { get; }

    /// <summary>A made-up account at the bank with the most masks: one chain, then one per mask, and none found.</summary>
    internal ComparisonCase MissAtMaskedBank { get; }

    /// <summary>A pair found through a virtual-account mask.</summary>
    internal ComparisonCase VirtualHit { get; }

    /// <summary>The cases' file of <paramref name="data"/>.</summary>
    internal static string PathIn(DataSet data) => Path.Join(data.Directory, FileName);

    /// <summary>The candidate file: <see cref="CandidatesVariable"/>, else <see cref="CandidatesFileName"/> in the cache folder.</summary>
    internal static string CandidatesPath()
    {
        var configured = Environment.GetEnvironmentVariable(CandidatesVariable);
        return string.IsNullOrWhiteSpace(configured) ? Path.Join(DataSet.CacheRoot, CandidatesFileName) : Path.GetFullPath(configured);
    }

    /// <summary>The answer of a check as the file writes it: <c>none</c>, <c>active</c> or <c>exempt</c>, and <c>-virtual</c> when a mask matched.</summary>
    internal static string Answer(bool found, bool exempt, bool virtualAccount)
    {
        if (!found)
            return NotFound;

        var list = exempt ? Exempt : Active;
        return virtualAccount ? list + VirtualSuffix : list;
    }

    /// <summary>Whether <paramref name="answer"/> (<see cref="Answer"/>) says a mask matched.</summary>
    internal static bool IsVirtual(string answer) => answer.EndsWith(VirtualSuffix, StringComparison.Ordinal);

    /// <summary>Stops the run when a side's answer differs from the case's.</summary>
    internal static void Expect(ComparisonCase check, string answer, string side)
    {
        if (!string.Equals(check.Answer, answer, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{side} answered {answer} for the {check.Name} pair {check.Nip};{check.Account}, the package {check.Answer}.");
        }
    }

    /// <summary>The cases <c>pairs</c> wrote for <paramref name="data"/>.</summary>
    internal static ComparisonSet Read(DataSet data)
    {
        var path = PathIn(data);
        if (!File.Exists(path))
            throw new InvalidOperationException($"{path} doesn't exist: run `pairs` first (see benchmarks/README.md).");

        var cases = new List<ComparisonCase>();
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
                continue;

            var fields = line.Split(';');
            if (fields.Length != 4)
                throw new InvalidOperationException($"{path} has a line that isn't name;nip;account;answer: run `pairs` again.");
            cases.Add(new ComparisonCase(fields[0], fields[1], fields[2], fields[3]));
        }

        return new ComparisonSet(cases);
    }

    /// <summary>Writes the cases' file of <paramref name="data"/>; <paramref name="source"/> names the candidate file in its header.</summary>
    internal static void Write(DataSet data, string source, IEnumerable<ComparisonCase> cases)
    {
        var text = new StringBuilder();
        text.Append(FormattableString.Invariant($"# The library comparison's checks (#465) on {data.Day:yyyy-MM-dd}, picked by `pairs` from {source}.\n"))
            .Append("# name;nip;account;answer (the package's): never commit this file.\n");
        foreach (var check in cases)
            text.Append(check.Name).Append(';').Append(check.Nip).Append(';').Append(check.Account).Append(';').Append(check.Answer).Append('\n');
        File.WriteAllText(PathIn(data), text.ToString(), new UTF8Encoding(false));
    }

    /// <summary>The pairs of one <c>CheckMany</c> call: every case in order, repeated to <see cref="BatchSize"/>.</summary>
    internal ComparisonCase[] Batch()
    {
        var batch = new ComparisonCase[BatchSize];
        for (var i = 0; i < batch.Length; i++)
            batch[i] = Cases[i % Cases.Count];
        return batch;
    }

    private static ComparisonCase Single(IReadOnlyList<ComparisonCase> cases, string name)
        => cases.FirstOrDefault(check => check.Name == name)
            ?? throw new InvalidOperationException($"The comparison's file has no {name} pair: run `pairs` again.");
}
