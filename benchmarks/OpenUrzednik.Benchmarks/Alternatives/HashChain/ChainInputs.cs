using System.Text;
using System.Text.Json;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.Alternatives.HashChain;

/// <summary>
/// The inputs of the hash chain (#464): the first message (<c>yyyyMMdd + NIP + account</c>, ADR-0027), the mask candidates of an
/// account, and the ministry's known answers (the 17 test pairs and the test JSON <c>20191121.json</c> they match).
/// </summary>
internal static class ChainInputs
{
    /// <summary>The rounds of every file so far (<c>liczbaTransformacji</c>).</summary>
    internal const int Rounds = 5000;

    /// <summary>The length of <c>date + NIP + account</c>: 8 + 10 + 26.</summary>
    internal const int MessageLength = 44;

    /// <summary>
    /// The environment variable naming the ministry's test pairs (<c>dane_testowe.txt</c>); without it <c>verify</c> looks for
    /// <c>dane_testowe.txt</c> in the cache folder. The file isn't kept in the repository.
    /// </summary>
    internal const string PairsVariable = "OUN_BENCH_PAIRS";

    /// <summary>Where the ministry publishes the test pairs (the flat-file page's attachment <c>dane_testowe.txt</c>).</summary>
    internal const string PairsUrl = "https://www.gov.pl/attachment/7c2ce944-fc0c-4785-bf4b-59649be6f84d";

    /// <summary>The date the test pairs match (ADR-0027: not the header date of the ministry's newer copy).</summary>
    internal const string FixtureDate = "20191121";

    // Made-up values of the right shape, not a taxpayer's: the benchmarks' input. The cost of a chain doesn't depend on them.
    internal const string BenchmarkNip = "1234563218";
    internal const string BenchmarkAccount = "61109010140000071219812874";

    /// <summary>The UTF-8 bytes of <c>date + nip + account</c>.</summary>
    internal static byte[] Message(string date, string nip, string account) => Encoding.ASCII.GetBytes(date + nip + account);

    /// <summary>
    /// The candidate accounts of <paramref name="account"/> for each mask of its bank (the mask's digits, positions 3 to 10, equal the
    /// account's), in the masks' order: the mask with each <c>Y</c> replaced by the account's digit at that position and each
    /// <c>X</c> kept. Verified against <c>20191121.json</c>, whose three test pairs at the bank of its one mask match only this way.
    /// </summary>
    internal static List<string> MaskCandidates(string account, IEnumerable<string> masks)
    {
        var candidates = new List<string>();
        foreach (var mask in masks.Where(mask => string.CompareOrdinal(mask, 2, account, 2, 8) == 0))
        {
            var candidate = new char[mask.Length];
            for (var i = 0; i < mask.Length; i++)
                candidate[i] = mask[i] == 'Y' ? account[i] : mask[i];
            candidates.Add(new string(candidate));
        }

        return candidates;
    }

    /// <summary>The bank (positions 3 to 10 of a mask) with the most masks in <paramref name="masks"/>, and that count.</summary>
    internal static (string Bank, int Count) BusiestBank(IEnumerable<string> masks)
    {
        var best = masks.GroupBy(static mask => mask.Substring(2, 8), StringComparer.Ordinal)
            .OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key, StringComparer.Ordinal).First();
        return (best.Key, best.Count());
    }

    /// <summary>A made-up account at <paramref name="bank"/> (the benchmarks' virtual account).</summary>
    internal static string AccountAt(string bank) => Compat.ConcatFrom("61" + bank, BenchmarkAccount, 10);

    /// <summary>The test pairs file, or null when there is none.</summary>
    internal static string? PairsPath()
    {
        var configured = Environment.GetEnvironmentVariable(PairsVariable);
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? Path.GetFullPath(configured) : null;
        var cached = PathUtil.Join(DataSet.CacheRoot, "dane_testowe.txt");
        return File.Exists(cached) ? cached : null;
    }

    /// <summary>The ministry's test pairs (NIP, account): a header of two lines, then one tab-separated pair per line.</summary>
    internal static List<(string Nip, string Account)> LoadPairs(string path)
    {
        var pairs = new List<(string, string)>();
        foreach (var line in File.ReadAllLines(path).Skip(2))
        {
            var fields = line.Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length == 2 && fields[0].Length == 10 && fields[1].Length == 26)
                pairs.Add((fields[0], fields[1]));
        }

        return pairs;
    }

    /// <summary>The repository's copy of the ministry's test JSON, or null outside a checkout.</summary>
    internal static string? FixturePath()
    {
        var root = PathUtil.FindRepositoryRoot(AppContext.BaseDirectory) ?? PathUtil.FindRepositoryRoot(Directory.GetCurrentDirectory());
        if (root is null)
            return null;
        var path = PathUtil.Join(root, "tests", PathUtil.Join("OpenUrzednik.MF.WhiteList.FlatFile.Tests", "Fixtures", "20191121.json"));
        return File.Exists(path) ? path : null;
    }

    /// <summary>The test JSON's lists (lowercase hex) and masks.</summary>
    internal static (HashSet<string> Active, HashSet<string> Exempt, List<string> Masks) LoadFixture(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = document.RootElement;
        return (Strings(root, "skrotyPodatnikowCzynnych").ToHashSet(StringComparer.Ordinal),
            Strings(root, "skrotyPodatnikowZwolnionych").ToHashSet(StringComparer.Ordinal),
            Strings(root, "maski").ToList());
    }

    private static List<string> Strings(JsonElement root, string name)
    {
        using var elements = root.GetProperty(name).EnumerateArray();
        return elements.Select(static element => element.GetString()!).ToList();
    }
}
