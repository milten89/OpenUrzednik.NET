using System.Globalization;

using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// <c>pairs [--candidates file]</c> (#465): picks the library comparison's checks on the data set's day and writes them into its folder
/// (<see cref="ComparisonSet"/>). The package's verifier checks every candidate pair of the file (<c>[label;]nip;account</c> per line,
/// digits only, <c>#</c> for a comment; an account whose ISO 13616 check digits fail is skipped) on the day, through its default disk store: the first pair found on the active list without a
/// mask is the listed pair, the first found through a mask the virtual-account hit, and a made-up NIP with a made-up account at the bank
/// with the most masks the miss. Every other candidate the package can check follows, in the file's order. Nothing calls the White List
/// API: the answers are the package's, and the other side stops on any answer of its own that differs.
/// </summary>
internal static class PairsCommand
{
    private const int NipLength = 10;
    private const int AccountLength = 26;

    // "PL" in ISO 13616's check: P = 25, L = 21.
    private const string CountryDigits = "2521";

    internal static async Task<int> RunAsync(CommandOptions options)
    {
        var given = options.Get("--candidates");
        var candidatesPath = given is null ? ComparisonSet.CandidatesPath() : Path.GetFullPath(given);
        options.ThrowIfUnknown();
        if (!File.Exists(candidatesPath))
        {
            throw new InvalidOperationException($"No candidate pairs at {candidatesPath}: give --candidates <file>, set "
                + $"{ComparisonSet.CandidatesVariable} or put {ComparisonSet.CandidatesFileName} into the cache folder (see benchmarks/README.md).");
        }

        var data = DataSet.OpenCurrent();
        Console.WriteLine("Data set: " + data.Describe());
        Console.WriteLine("Candidates: " + candidatesPath);
        using var store = LibraryStore.Load(StoreKind.LibraryDisk, data);
        var verifier = PackageSide.Verifier(store.Store, WhiteListFlatFileProfile.Balanced);
        var masks = (await store.Store.GetDayAsync(store.Day).ConfigureAwait(false)).EnsureSuccess().Masks;
        if (masks.Count == 0)
            throw new InvalidOperationException("The day has no masks, so it has no miss at a bank with masks and no virtual-account hit.");

        var candidates = await CheckCandidatesAsync(candidatesPath, verifier, store.Day).ConfigureAwait(false);
        var (bank, maskCount) = ChainInputs.BusiestBank(masks);
        var missAccount = VerifierBenchmarks.AccountAt(bank);
        var miss = (await verifier.CheckNipBankAccountAsync(ChainInputs.BenchmarkNip, missAccount, store.Day).ConfigureAwait(false)).EnsureSuccess();
        var cases = Pick(data, candidates, new ComparisonCase(ComparisonSet.MissAtMaskedBankName, ChainInputs.BenchmarkNip, missAccount, PackageSide.Answer(miss)));
        ComparisonSet.Write(data, candidatesPath, cases);

        Console.WriteLine(FormattableString.Invariant($"Bank with the most masks: {bank} ({maskCount} masks)"));
        foreach (var check in cases)
            Console.WriteLine(FormattableString.Invariant($"  {check.Name,-17} {check.Nip} {check.Account} {check.Answer}"));
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} cases written to {1}", cases.Count, ComparisonSet.PathIn(data)));
        return 0;
    }

    // Every candidate of the file the package can check, with its answer, in the file's order.
    private static async Task<List<ComparisonCase>> CheckCandidatesAsync(string path, WhiteListFlatFileVerifier verifier, DateTime day)
    {
        var candidates = new List<ComparisonCase>();
        var lines = (await File.ReadAllTextAsync(path).ConfigureAwait(false)).Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var text = lines[index].Trim();
            if (text.Length == 0 || text[0] == '#')
                continue;

            if (!TryParse(text, out var nip, out var account))
            {
                Console.WriteLine(FormattableString.Invariant($"  line {index + 1}: skipped, not [label;]nip;account with 10 and 26 digits"));
                continue;
            }

            // The package checks only the account's shape; the other library refuses it in its global setup, after building its index.
            if (!HasValidCheckDigits(account))
            {
                Console.WriteLine(FormattableString.Invariant($"  line {index + 1}: skipped, the account's check digits fail ISO 13616 (mod 97)"));
                continue;
            }

            var check = await verifier.CheckNipBankAccountAsync(nip, account, day).ConfigureAwait(false);
            if (check.IsFailure)
                Console.WriteLine(FormattableString.Invariant($"  line {index + 1}: skipped, the package can't check it: {check.Errors[0].Message}"));
            else
                candidates.Add(new ComparisonCase(ComparisonSet.CandidateName, nip, account, PackageSide.Answer(check.Value)));
        }

        return candidates;
    }

    // The listed pair, the miss and the virtual-account hit first, then the other candidates.
    private static List<ComparisonCase> Pick(DataSet data, List<ComparisonCase> candidates, ComparisonCase miss)
    {
        var listed = candidates.Find(static check => check.Answer == ComparisonSet.Answer(found: true, exempt: false, virtualAccount: false))
            ?? throw new InvalidOperationException(FormattableString.Invariant(
                $"No candidate is on the active list on {data.Day:yyyy-MM-dd} without a mask: add listed pairs."));
        var virtualHit = candidates.Find(static check => ComparisonSet.IsVirtual(check.Answer))
            ?? throw new InvalidOperationException(FormattableString.Invariant(
                $"No candidate is found through a mask on {data.Day:yyyy-MM-dd}: add virtual-account pairs."));
        if (miss.Answer != ComparisonSet.Answer(found: false, exempt: false, virtualAccount: false))
            throw new InvalidOperationException("The made-up pair at the bank with the most masks is on the day's lists.");

        var cases = new List<ComparisonCase>
        {
            listed with { Name = ComparisonSet.ListedName },
            miss,
            virtualHit with { Name = ComparisonSet.VirtualHitName },
        };
        cases.AddRange(candidates.Where(check => !ReferenceEquals(check, listed) && !ReferenceEquals(check, virtualHit)));
        return cases;
    }

    // "[label;]nip;account" with the NIP's 10 digits and the account's 26.
    private static bool TryParse(string line, out string nip, out string account)
    {
        var fields = line.Split(';');
        nip = fields.Length is 2 or 3 ? fields[fields.Length - 2].Trim() : "";
        account = fields.Length is 2 or 3 ? fields[fields.Length - 1].Trim() : "";
        return IsDigits(nip, NipLength) && IsDigits(account, AccountLength);
    }

    // ISO 13616 for a Polish account: the 24 digits after the check digits, "PL" as 2521 and the check digits, modulo 97, give 1.
    private static bool HasValidCheckDigits(string account)
    {
        var remainder = 0;
        for (var i = 0; i < account.Length + CountryDigits.Length; i++)
        {
            var c = i < account.Length - 2 ? account[i + 2] : i < account.Length + 2 ? CountryDigits[i - (account.Length - 2)] : account[i - (account.Length + 2)];
            remainder = ((remainder * 10) + (c - '0')) % 97;
        }

        return remainder == 1;
    }

    private static bool IsDigits(string value, int length) => value.Length == length && value.All(static c => c is >= '0' and <= '9');
}
