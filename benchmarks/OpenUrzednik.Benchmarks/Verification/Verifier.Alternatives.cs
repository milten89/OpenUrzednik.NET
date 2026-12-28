using System.Globalization;
using System.Security.Cryptography;

using OpenUrzednik.Benchmarks.Alternatives;
using OpenUrzednik.Benchmarks.Alternatives.Archive;
using OpenUrzednik.Benchmarks.Alternatives.Checksum;
using OpenUrzednik.Benchmarks.Alternatives.Compare;
using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.Benchmarks.Alternatives.JsonDecode;
using OpenUrzednik.Benchmarks.Alternatives.Lookup;
using OpenUrzednik.Benchmarks.Alternatives.MaskCandidates;
using OpenUrzednik.Benchmarks.Alternatives.Profiles;
using OpenUrzednik.Benchmarks.Alternatives.Writer;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Prepare;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

namespace OpenUrzednik.Benchmarks.Verification;

/// <summary>
/// <c>verify</c>'s checks of the alternative implementations of #464 (<c>Alternatives/</c>): each against the package's real code or
/// the step's baseline, on the data set and on the ministry's known answers. <c>verify --alternatives</c> runs only these.
/// </summary>
internal sealed partial class Verifier
{
    private async Task RunAlternativesAsync()
    {
        var work = data.PrepareWorkDirectory("verify-alternatives");
        var day = DayFile.Open(data.BinaryPath);
        var queries = QuerySet.Load(data.QueriesPath);
        await CheckAlternativesAsync(day, queries, work).ConfigureAwait(false);

        await log.WriteLineAsync().ConfigureAwait(false);
        await log.WriteLineAsync(_failures == 0
            ? string.Format(CultureInfo.InvariantCulture, "verify: all checks passed ({0} skipped)", _skipped)
            : string.Format(CultureInfo.InvariantCulture, "verify: {0} check(s) FAILED", _failures)).ConfigureAwait(false);
    }

    private async Task CheckAlternativesAsync(DayFile day, QuerySet queries, string work)
    {
        await CheckChainAlternativesAsync(day).ConfigureAwait(false);
        await CheckScannerAlternativesAsync(day, work).ConfigureAwait(false);
        await CheckArchiveAlternativesAsync(work).ConfigureAwait(false);
        await CheckStoreAlternativesAsync(queries).ConfigureAwait(false);
        await CheckIntegrityAlternativesAsync(queries, work).ConfigureAwait(false);
    }

    // The hash chains, the mask candidates and the sort checks.
    private async Task CheckChainAlternativesAsync(DayFile day)
    {
        await CheckAsync("#464 hash chain: every implementation against the baseline", () => Task.FromResult<string?>(CheckChainsAgree()))
            .ConfigureAwait(false);

        var pairsPath = ChainInputs.PairsPath();
        var fixturePath = ChainInputs.FixturePath();
        if (pairsPath is null || fixturePath is null)
        {
            Skip("#464 hash chain: the ministry's test pairs", pairsPath is null
                ? "no test pairs: save " + ChainInputs.PairsUrl + " as dane_testowe.txt in the cache folder, or set " + ChainInputs.PairsVariable
                : "the test JSON 20191121.json wasn't found (run from the repository)");
        }
        else
        {
            await CheckAsync("#464 hash chain: the ministry's test pairs against 20191121.json",
                () => Task.FromResult<string?>(CheckKnownAnswers(pairsPath, fixturePath))).ConfigureAwait(false);
        }

        await CheckAsync("#464 mask candidates: every strategy against one by one", () => Task.FromResult<string?>(CheckCandidateStrategies()))
            .ConfigureAwait(false);

        await CheckAsync("#464 hash compare and sort check: every comparer and sort check against the package's", () =>
            Task.FromResult<string?>(CheckSortChecks(day))).ConfigureAwait(false);
    }

    // The JSON scanner, the day file validators and the writers.
    private async Task CheckScannerAlternativesAsync(DayFile day, string work)
    {
        foreach (HexDecoderKind hex in Enum.GetValues<HexDecoderKind>())
        {
            if (hex == HexDecoderKind.Simd && !RunsOnAttribute.CanRunHere(Runs.Net))
                continue;
            await CheckAsync("#464 JSON -> binary day file, scanner with " + hex + " hex", async () =>
            {
                var output = Path.Join(work, "scanner-" + hex + ".bin");
                using (var json = new FileStream(data.JsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
                    CheckDay(await ScannerDayDecoder.DecodeAsync(json, output, data.Day, 256 * 1024, hex, CancellationToken.None).ConfigureAwait(false), data, "the scanner");
                CheckSameFile(data.BinaryPath, output, "the scanner's output");
                PathUtil.DeleteQuietly(output);
                return "same bytes as day.bin";
            }).ConfigureAwait(false);
        }

        if (ChainInputs.FixturePath() is { } fixture)
        {
            await CheckAsync("#464 JSON scanner on the ministry's test JSON and damaged copies of it", () => CheckScannerOnFixtureAsync(fixture, work))
                .ConfigureAwait(false);
        }
        else
        {
            Skip("#464 JSON scanner on the ministry's test JSON", "20191121.json wasn't found (run from the repository)");
        }

        await CheckAsync("#464 day file checksum and validator: every checksum, sequential and parallel", () => CheckDayValidatorsAsync(day, work))
            .ConfigureAwait(false);

        await CheckAsync("#464 day file writer: every mode writes day.bin's bytes", () => CheckWritersAsync(day, work)).ConfigureAwait(false);
    }

    // The 7z paths: the layout, every variant, the refresh profiles, and a wrong .sha512sum.
    private async Task CheckArchiveAlternativesAsync(string work)
    {
        if (data.HasArchive)
            await CheckArchiveVariantsAsync(work).ConfigureAwait(false);
        else
            Skip("#464 7z -> day file", "the data set has no .7z");

        if (SevenZip.Find() is { } sevenZip && ChainInputs.FixturePath() is { } testJson)
        {
            await CheckAsync("#464 7z -> day file: a wrong .sha512sum fails every checked variant", () => CheckWrongChecksumAsync(sevenZip, testJson, work))
                .ConfigureAwait(false);
        }
        else
        {
            Skip("#464 7z -> day file: a wrong .sha512sum", "needs 7-Zip and 20191121.json");
        }
    }

    private async Task CheckArchiveVariantsAsync(string work)
    {
        await CheckAsync("#464 7z layout: the solid block's entries and lengths", () => Task.FromResult<string?>(CheckLayout())).ConfigureAwait(false);
        foreach (var (name, options) in ArchiveVariants())
        {
            await CheckAsync("#464 7z -> day file: " + name, async () =>
            {
                var output = Path.Join(work, "archive.bin");
                PathUtil.DeleteQuietly(output);
                CheckDay(await ArchiveRefresh.RunAsync(data.ArchivePath, output, data.Day, options, work).ConfigureAwait(false), data, name);
                CheckSameFile(data.BinaryPath, output, name);
                PathUtil.DeleteQuietly(output);
                return "same bytes as day.bin";
            }).ConfigureAwait(false);
        }

        foreach (var profile in Profiles.Refreshes)
        {
            await CheckAsync("#464 refresh profile " + profile, async () =>
            {
                var output = Path.Join(work, "profile.bin");
                PathUtil.DeleteQuietly(output);
                CheckDay(await Profiles.RefreshAsync(profile, data, output, work).ConfigureAwait(false), data, profile.ToString());
                CheckSameFile(data.BinaryPath, output, profile.ToString());
                PathUtil.DeleteQuietly(output);
                return "same bytes as day.bin";
            }).ConfigureAwait(false);
        }
    }

    private async Task CheckStoreAlternativesAsync(QuerySet queries)
    {
        foreach (var store in Profiles.Stores)
        {
            await CheckAsync("#464 profile store " + store, () =>
            {
                using var opened = Profiles.Open(store, data);
                CheckStore(opened, queries, store.ToString());
                return Task.FromResult<string?>(null);
            }).ConfigureAwait(false);
        }

        foreach (var method in LookupStores.All)
        {
            await CheckAsync("#464 lookup " + method, () =>
            {
                using var store = LookupStores.Open(method, data);
                CheckStore(store, queries, method.ToString());
                return Task.FromResult<string?>("mapped " + Megabytes(store.SizeInBytes) + ", extra " + Megabytes(LookupStores.ExtraBytes(method, data)));
            }).ConfigureAwait(false);
        }
    }

    // Every chain implementation and lane width this process can run gives the baseline's digests: the benchmarks' message at 5,000
    // rounds, a NIP-only message, and groups of 1 to 17 messages (partly filled vectors).
    private static string CheckChainsAgree()
    {
        var message = ChainInputs.Message("20261214", ChainInputs.BenchmarkNip, ChainInputs.BenchmarkAccount);
        var nipOnly = ChainInputs.Message("20261214", ChainInputs.BenchmarkNip, "");
        var expected = new byte[64];
        var actual = new byte[64];
        var checkedCount = 0;
        foreach (var (input, rounds) in new[] { (message, ChainInputs.Rounds), (nipOnly, ChainInputs.Rounds), (message, 1), (message, 2) })
        {
            HashChains.Baseline(input, rounds, expected);
            foreach (var (name, runs, function) in HashChains.All)
            {
                if (!RunsOnAttribute.CanRunHere(runs))
                    continue;
                Array.Clear(actual, 0, actual.Length);
                function(input, rounds, actual);
                Expect(actual.AsSpan().SequenceEqual(expected),
                    string.Format(CultureInfo.InvariantCulture, "{0} differs ({1} bytes, {2} rounds)", name, input.Length, rounds));
                checkedCount++;
            }
        }

        // Several messages per vector: each lane its own chain, groups partly filled.
        const int maxCount = 17;
        const int fewRounds = 7;
        var messages = new byte[maxCount * ChainInputs.MessageLength];
        var reference = new byte[maxCount * 64];
        for (var i = 0; i < maxCount; i++)
        {
            var account = string.Concat(ChainInputs.BenchmarkAccount.AsSpan(0, 24), i.ToString("D2", CultureInfo.InvariantCulture));
            ChainInputs.Message("20261214", ChainInputs.BenchmarkNip, account).CopyTo(messages, i * ChainInputs.MessageLength);
            HashChains.Baseline(messages.AsSpan(i * ChainInputs.MessageLength, ChainInputs.MessageLength), fewRounds, reference.AsSpan(i * 64, 64));
        }

        foreach (var width in new[] { LaneWidth.Scalar, LaneWidth.V128, LaneWidth.V256, LaneWidth.V512 }.Where(Sha512Fused.IsSupported))
        {
            for (var count = 1; count <= maxCount; count++)
            {
                var digests = new byte[count * 64];
                Sha512Fused.Chains(width, messages, ChainInputs.MessageLength, count, fewRounds, digests);
                Expect(digests.AsSpan().SequenceEqual(reference.AsSpan(0, count * 64)),
                    string.Format(CultureInfo.InvariantCulture, "the fused SHA-512 {0} differs for {1} messages", width, count));
                checkedCount++;
            }
        }

        return checkedCount.ToString(CultureInfo.InvariantCulture) + " runs";
    }

    // The ministry's known answers: 14 of the 17 test pairs hash into 20191121.json directly (12 active, 2 exempt), the other three
    // through a candidate of the file's one mask; then every implementation and width gives the same 17 digests.
    private static string CheckKnownAnswers(string pairsPath, string fixturePath)
    {
        var pairs = ChainInputs.LoadPairs(pairsPath);
        Expect(pairs.Count == 17, "the test pairs file holds " + pairs.Count + " pairs, not 17");
        var (active, exempt, masks) = ChainInputs.LoadFixture(fixturePath);
        var digest = new byte[64];
        int direct = 0, directActive = 0, throughMask = 0;
        var messages = new byte[pairs.Count * ChainInputs.MessageLength];
        var reference = new byte[pairs.Count * 64];
        for (var i = 0; i < pairs.Count; i++)
        {
            var (nip, account) = pairs[i];
            var message = ChainInputs.Message(ChainInputs.FixtureDate, nip, account);
            message.CopyTo(messages, i * ChainInputs.MessageLength);
            HashChains.Baseline(message, ChainInputs.Rounds, reference.AsSpan(i * 64, 64));
            var hex = HexEncoder.ToLowerString(reference.AsSpan(i * 64, 64));
            if (active.Contains(hex) || exempt.Contains(hex))
            {
                direct++;
                directActive += active.Contains(hex) ? 1 : 0;
                continue;
            }

            foreach (var candidate in ChainInputs.MaskCandidates(account, masks))
            {
                HashChains.Baseline(ChainInputs.Message(ChainInputs.FixtureDate, nip, candidate), ChainInputs.Rounds, digest);
                if (active.Contains(HexEncoder.ToLowerString(digest)))
                {
                    throughMask++;
                    break;
                }
            }
        }

        Expect(direct == 14 && directActive == 12 && throughMask == 3, string.Format(CultureInfo.InvariantCulture,
            "{0} pairs matched directly ({1} active), {2} through a mask; expected 14 (12 active) and 3", direct, directActive, throughMask));

        CheckImplementationsOnPairs(messages, reference, pairs.Count);
        return "14 direct (12 active, 2 exempt), 3 through the mask; every implementation agrees";
    }

    // Every implementation and width gives the reference digests of the test pairs' messages.
    private static void CheckImplementationsOnPairs(byte[] messages, byte[] reference, int pairCount)
    {
        var actual = new byte[64];
        foreach (var (name, runs, function) in HashChains.All)
        {
            if (!RunsOnAttribute.CanRunHere(runs))
                continue;
            for (var i = 0; i < pairCount; i++)
            {
                function(messages.AsSpan(i * ChainInputs.MessageLength, ChainInputs.MessageLength), ChainInputs.Rounds, actual);
                Expect(actual.AsSpan().SequenceEqual(reference.AsSpan(i * 64, 64)), name + " differs on a test pair");
            }
        }

        foreach (var width in new[] { LaneWidth.V128, LaneWidth.V256, LaneWidth.V512 }.Where(Sha512Fused.IsSupported))
        {
            var digests = new byte[reference.Length];
            Sha512Fused.Chains(width, messages, ChainInputs.MessageLength, pairCount, ChainInputs.Rounds, digests);
            Expect(digests.AsSpan().SequenceEqual(reference), "the fused SHA-512 " + width + " differs on the test pairs");
        }
    }

    private static string CheckCandidateStrategies()
    {
        var masks = MaskCandidateAlternatives.Masks();
        var (bank, maskCount) = ChainInputs.BusiestBank(masks);
        var messages = CandidateChains.Messages("20261214", ChainInputs.BenchmarkNip, ChainInputs.AccountAt(bank), masks, out var count);
        Expect(count == maskCount + 1, "the candidates of the busiest bank aren't one per mask");
        var expected = new byte[count * 64];
        CandidateChains.Sequential(HashChains.Baseline, messages, count, expected);
        var strategies = 0;
        foreach (var (name, runs, strategy) in MaskCandidateAlternatives.Strategies)
        {
            if (!RunsOnAttribute.CanRunHere(runs))
                continue;
            var digests = new byte[expected.Length];
            strategy(messages, count, digests);
            Expect(digests.AsSpan().SequenceEqual(expected), name + " gives other digests");
            strategies++;
        }

        return string.Format(CultureInfo.InvariantCulture, "{0} chains (bank with {1} masks), {2} strategies", count, maskCount, strategies);
    }

    // Each sort check finds what the package's scanner finds (count, prefix counts, the first hash out of order) on both lists as they
    // are, with two neighbours swapped and with a duplicate; each comparer orders random pairs and neighbours as SequenceCompareTo does.
    private static string CheckSortChecks(DayFile day)
    {
        var checks = 0;
        foreach (var list in new[] { WhiteListFlatFileList.Active, WhiteListFlatFileList.Exempt })
        {
            var bytes = day.ReadListBytes(list);
            var count = bytes.Length / WhiteListFlatFileHash.Size;
            foreach (var damage in new[] { "none", "swap", "duplicate" })
            {
                CheckSortChecksOn(bytes, count, damage, list);
                checks += 3;
            }

            CheckComparers(bytes, count);
        }

        return checks.ToString(CultureInfo.InvariantCulture) + " sort checks, 200,000 pairs";
    }

    // The list's bytes as they are, with two neighbours swapped ("swap") or with a duplicate ("duplicate"), through every sort check.
    private static void CheckSortChecksOn(byte[] bytes, int count, string damage, WhiteListFlatFileList list)
    {
        var at = count / 3;
        var input = Damage(bytes, at, damage);
        var expected = SortChecks.Scanner(input);
        Expect(damage == "none" ? expected.IsSorted : !expected.IsSorted && expected.FirstUnsortedIndex == at + 1,
            "the package's scanner doesn't see the " + damage + " in the " + list + " list");
        Expect(SortChecks.Sequence(input).SameAs(expected), "the SequenceCompareTo sort check differs (" + list + ", " + damage + ")");
        Expect(SortChecks.Ulong(input).SameAs(expected), "the ulong sort check differs (" + list + ", " + damage + ")");
        Expect(SortChecks.Vector(input).SameAs(expected), "the vector sort check differs (" + list + ", " + damage + ")");
    }

    private static byte[] Damage(byte[] bytes, int at, string damage)
    {
        if (damage == "none")
            return bytes;
        var input = (byte[])bytes.Clone();
        var size = WhiteListFlatFileHash.Size;
        if (damage == "swap")
        {
            Buffer.BlockCopy(bytes, at * size, input, (at + 1) * size, size);
            Buffer.BlockCopy(bytes, (at + 1) * size, input, at * size, size);
        }
        else
        {
            Buffer.BlockCopy(bytes, at * size, input, (at + 1) * size, size);
        }

        return input;
    }

    // Every comparer orders 100,000 random pairs and equal neighbours as SequenceCompareTo does.
    private static void CheckComparers(byte[] bytes, int count)
    {
        var random = new Random(464);
        for (var i = 0; i < 100_000; i++)
        {
            var a = bytes.AsSpan(random.Next(count) * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size);
            var b = i % 2 == 0 ? bytes.AsSpan(random.Next(count) * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size) : a;
            var expectedOrder = Math.Sign(a.SequenceCompareTo(b));
            Expect(Math.Sign(HashComparers.UlongCompare(a, b)) == expectedOrder && Math.Sign(HashComparers.VectorCompare(a, b)) == expectedOrder,
                "a comparer orders a pair differently from SequenceCompareTo");
            Expect(HashComparers.VectorEquals(a, b) == (expectedOrder == 0), "the vector equality disagrees with SequenceCompareTo");
            Expect(Math.Sign(WhiteListFlatFileHash.FromBytes(a).CompareTo(WhiteListFlatFileHash.FromBytes(b))) == expectedOrder,
                "the struct's order disagrees with SequenceCompareTo");
        }
    }

    // The scanner and the package's decoder on the ministry's test JSON (tabs, mixed line endings): the same file; and on damaged
    // copies (two hashes swapped, a digit that isn't hex, a list cut short): both fail, with the same kind of error.
    private static async Task<string?> CheckScannerOnFixtureAsync(string fixture, string work)
    {
        var text = await File.ReadAllTextAsync(fixture).ConfigureAwait(false);
        var first = text.IndexOf("\"3ee8177a", StringComparison.Ordinal);
        var second = text.IndexOf("\"42a381ec", StringComparison.Ordinal);
        Expect(first > 0 && second > first, "the test JSON doesn't start its active list as expected");
        var swapped = new System.Text.StringBuilder()
            .Append(text, 0, first).Append(text, second, 130).Append(text, first + 130, second - first - 130)
            .Append(text, first, 130).Append(text, second + 130, text.Length - second - 130).ToString();
        var cases = new (string Name, string Json, Type? Error)[]
        {
            ("as published", text, null),
            ("two hashes swapped", swapped, typeof(WhiteListFlatFileNotSortedError)),
            ("a digit that isn't hex", new System.Text.StringBuilder(text) { [first + 5] = 'g' }.ToString(), typeof(SerializationError)),
            ("cut inside a list", text.Remove(second + 60), typeof(SerializationError)),
        };
        foreach (var (name, json, error) in cases)
            await CheckFixtureCaseAsync(name, System.Text.Encoding.UTF8.GetBytes(json), error, work).ConfigureAwait(false);

        return cases.Length.ToString(CultureInfo.InvariantCulture) + " cases, 4 hex decoders";
    }

    // One test JSON through the package's decoder and the scanner with every hex decoder: both succeed with the same file, or both fail with `error`.
    private static async Task CheckFixtureCaseAsync(string name, byte[] bytes, Type? error, string work)
    {
        var day = new DateOnly(2019, 11, 21);
        var expectedPath = Path.Join(work, "fixture-expected.bin");
        var actualPath = Path.Join(work, "fixture-scanner.bin");
        OpenUrzednik.Core.OpenUrzednikResult<OpenUrzednik.MF.WhiteList.FlatFile.Binary.BinaryDayInfo> expected;
        using (var stream = new MemoryStream(bytes))
            expected = await JsonDayDecoder.DecodeAsync(stream, expectedPath, day, CancellationToken.None).ConfigureAwait(false);
        foreach (HexDecoderKind hex in Enum.GetValues<HexDecoderKind>())
        {
            OpenUrzednik.Core.OpenUrzednikResult<OpenUrzednik.MF.WhiteList.FlatFile.Binary.BinaryDayInfo> actual;
            using (var stream = new MemoryStream(bytes))
                actual = await ScannerDayDecoder.DecodeAsync(stream, actualPath, day, 4096, hex, CancellationToken.None).ConfigureAwait(false);
            if (error is null)
            {
                Expect(expected.IsSuccess && actual.IsSuccess, "a decoder rejects the test JSON " + name);
                CheckSameFile(expectedPath, actualPath, "the scanner's output of the test JSON");
            }
            else
            {
                Expect(expected.IsFailure && error.IsInstanceOfType(expected.Errors[0]), "the package's decoder doesn't fail on the test JSON " + name);
                Expect(actual.IsFailure && error.IsInstanceOfType(actual.Errors[0]), "the scanner (" + hex + ") doesn't fail as the package's decoder on the test JSON " + name);
                Expect(!File.Exists(actualPath), "the scanner left its output after a failure");
            }

            PathUtil.DeleteQuietly(actualPath);
        }

        PathUtil.DeleteQuietly(expectedPath);
    }

    // Each prototype accepts the data set's day.bin with the package's counts and prefix counts and the checksum of the same bytes in
    // memory; on a copy with one byte changed in the exempt list SHA-256 fails, as the package's validator does, and on a copy with two
    // active neighbours swapped the active list's check fails at the package scanner's index.
    private static async Task<string?> CheckDayValidatorsAsync(DayFile day, string work)
    {
        var bytes = await File.ReadAllBytesAsync(day.Path).ConfigureAwait(false);
        var runs = await CheckValidatorsAcceptAsync(day, bytes).ConfigureAwait(false);
        var damaged = Path.Join(work, "damaged-day.bin");
        try
        {
            await CheckFlippedByteAsync(day, bytes, damaged).ConfigureAwait(false);
            await CheckSwappedNeighboursAsync(day, bytes, damaged).ConfigureAwait(false);
        }
        finally
        {
            PathUtil.DeleteQuietly(damaged);
        }

        return runs.ToString(CultureInfo.InvariantCulture) + " runs, 2 damaged copies";
    }

    // Every checksum, sequential and parallel, with and without the checks: the prototype accepts day.bin with the package's numbers.
    private static async Task<int> CheckValidatorsAcceptAsync(DayFile day, byte[] bytes)
    {
        var expectedActive = SortChecks.Scanner(day.ReadListBytes(WhiteListFlatFileList.Active));
        var runs = 0;
        foreach (DayChecksum checksum in Enum.GetValues<DayChecksum>())
        {
            var reference = DayValidators.Reference(bytes, checksum);
            foreach (var parallel in new[] { false, true })
            {
                foreach (var check in checksum == DayChecksum.None ? new[] { true } : new[] { true, false })
                {
                    await CheckValidatorRunAsync(day, checksum, parallel, check, reference, expectedActive).ConfigureAwait(false);
                    runs++;
                }
            }
        }

        return runs;
    }

    private static async Task CheckValidatorRunAsync(DayFile day, DayChecksum checksum, bool parallel, bool check, byte[] reference, SortedHashScanner expectedActive)
    {
        var result = await DayValidators.RunAsync(day.Path, checksum, check, parallel, DayValidators.DefaultBuffer).ConfigureAwait(false);
        var what = checksum + (parallel ? ", parallel" : ", sequential") + (check ? "" : ", checksum only");
        Expect(result.IsValid, "the prototype (" + what + ") rejects day.bin");
        Expect(result.Checksum.AsSpan().SequenceEqual(reference), "the prototype's checksum (" + what + ") differs from the bytes' in memory");
        if (check)
            CheckCounts(result, day, expectedActive, what);
    }

    private static void CheckCounts(DayCheck result, DayFile day, SortedHashScanner expectedActive, string what)
    {
        Expect(result.Active.Count == day.ActiveCount && result.Exempt.Count == day.ExemptCount, "the prototype (" + what + ") counts other hashes");
        Expect(result.Active.PrefixCounts.AsSpan().SequenceEqual(expectedActive.PrefixCounts), "the prototype's prefix counts (" + what + ") differ");
    }

    // One byte changed in the exempt list: the package's validator and the SHA-256 prototype both reject it.
    private static async Task CheckFlippedByteAsync(DayFile day, byte[] bytes, string damaged)
    {
        var flipped = (byte[])bytes.Clone();
        flipped[day.ListOffset(WhiteListFlatFileList.Exempt) + (day.ExemptCount / 2 * WhiteListFlatFileHash.Size) + 7] ^= 1;
        await File.WriteAllBytesAsync(damaged, flipped).ConfigureAwait(false);
        using (var file = new FileStream(damaged, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous))
        {
            var package = await BinaryDayValidator.ValidateAsync(file, day.Header.Date, false, CancellationToken.None).ConfigureAwait(false);
            Expect(package.IsFailure, "the package's validator accepts a changed byte");
        }

        foreach (var parallel in new[] { false, true })
        {
            var result = await DayValidators.RunAsync(damaged, DayChecksum.Sha256, check: true, parallel, DayValidators.DefaultBuffer).ConfigureAwait(false);
            Expect(!result.ChecksumMatches && !result.IsValid, "the SHA-256 prototype accepts a changed byte");
        }
    }

    // Two active neighbours swapped: the active list's check fails at the package scanner's index.
    private static async Task CheckSwappedNeighboursAsync(DayFile day, byte[] bytes, string damaged)
    {
        var size = WhiteListFlatFileHash.Size;
        var swapped = (byte[])bytes.Clone();
        var at = (int)(day.ActiveCount / 2);
        var offset = (int)day.ListOffset(WhiteListFlatFileList.Active) + (at * size);
        Buffer.BlockCopy(bytes, offset, swapped, offset + size, size);
        Buffer.BlockCopy(bytes, offset + size, swapped, offset, size);
        await File.WriteAllBytesAsync(damaged, swapped).ConfigureAwait(false);
        foreach (var parallel in new[] { false, true })
        {
            var result = await DayValidators.RunAsync(damaged, DayChecksum.None, check: true, parallel, DayValidators.DefaultBuffer).ConfigureAwait(false);
            Expect(!result.Active.IsSorted && result.Active.FirstUnsortedIndex == at + 1 && !result.IsValid,
                "the prototype's checks miss two swapped hashes");
        }
    }

    // The archive paths verify runs: each decoder, checksum placement and pipeline the step 8 and 9 classes measure.
    private static IEnumerable<(string Name, RefreshOptions Options)> ArchiveVariants()
    {
        yield return ("archive API, SHA-512 inline", new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Inline));
        yield return ("archive API, SHA-512 in a separate pass", new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.SeparatePass));
        yield return ("archive API, pipelined, SHA-512 inline", new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Inline, Pipelined: true));
        yield return ("archive API, pipelined, SHA-512 on a thread", new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Thread, Pipelined: true));
        yield return ("raw LZMA2, SHA-512 inline", new RefreshOptions(ArchiveSource.SharpCompressRaw, ArchiveChecksum.Inline));
        yield return ("raw LZMA2, pipelined, scanner, write-behind",
            new RefreshOptions(ArchiveSource.SharpCompressRaw, ArchiveChecksum.Thread, Pipelined: true, DecoderBuffer: 256 * 1024, Scanner: true, WriteBehind: true));
        if (SevenZip.Find() is not null)
            yield return ("7-Zip's decoder, SHA-512 inline", new RefreshOptions(ArchiveSource.NativeSevenZip, ArchiveChecksum.Inline));
    }

    // Each writer mode this runtime has writes the same file as the package's writer did (day.bin).
    private async Task<string?> CheckWritersAsync(DayFile day, string work)
    {
        var active = day.ReadListBytes(WhiteListFlatFileList.Active);
        var exempt = day.ReadListBytes(WhiteListFlatFileList.Exempt);
        var modes = 0;
        foreach (WriterMode mode in Enum.GetValues<WriterMode>())
        {
            if (mode == WriterMode.Preallocated && !RunsOnAttribute.CanRunHere(Runs.Net))
                continue;
            foreach (var block in new[] { 1 << 20, 4 << 20 })
            {
                var output = Path.Join(work, "writer-" + mode + ".bin");
                PathUtil.DeleteQuietly(output);
                var info = await WriterAlternatives.WriteAsync(output, mode, block, active, exempt, day, DataSet.SizeOf(data.JsonPath)).ConfigureAwait(false);
                Expect(info.ActiveCount == day.ActiveCount && info.ExemptCount == day.ExemptCount, "the " + mode + " writer returned other counts");
                CheckSameFile(data.BinaryPath, output, "the " + mode + " writer's file");
                PathUtil.DeleteQuietly(output);
            }

            modes++;
        }

        return modes.ToString(CultureInfo.InvariantCulture) + " modes, 1 and 4 MiB blocks";
    }

    // The layout reader finds the JSON and its .sha512sum with the lengths of the data set's files, and the three decoders give the
    // solid block's length.
    private string CheckLayout()
    {
        var layout = SevenZipLayout.Read(data.ArchivePath);
        var json = layout.Entries.Single(entry => entry.Name.EndsWith(".json", StringComparison.Ordinal));
        var checksum = layout.Entries.Single(entry => entry.Name.EndsWith(".sha512sum", StringComparison.Ordinal));
        Expect(json.Length == DataSet.SizeOf(data.JsonPath) && checksum.Length == DataSet.SizeOf(data.ChecksumPath), "the layout's entry lengths differ from the files'");
        Expect(layout.UnpackLength == json.Length + checksum.Length, "the solid block's length isn't its entries'");
        var sources = new List<ArchiveSource> { ArchiveSource.SharpCompressArchive, ArchiveSource.SharpCompressRaw };
        if (SevenZip.Find() is not null)
            sources.Add(ArchiveSource.NativeSevenZip);
        foreach (var source in sources)
            Expect(ArchiveRefresh.DecompressOnly(data.ArchivePath, source) == layout.UnpackLength, source + " decodes another length");
        return (layout.IsLzma2 ? "LZMA2" : "LZMA") + ", " + layout.Entries.Count.ToString(CultureInfo.InvariantCulture) + " entries, "
            + sources.Count.ToString(CultureInfo.InvariantCulture) + " decoders";
    }

    // Every archive variant on the test archive: with a wrong .sha512sum each fails with a checksum mismatch and leaves no day file, with the
    // right one each writes the file the package wrote. Returns how many variants ran.
    private static async Task<int> CheckVariantsOnArchiveAsync(string archive, string expected, DateOnly day, string folder, bool wrong)
    {
        var cases = 0;
        foreach (var (variant, options) in ArchiveVariants())
        {
            var output = Path.Join(folder, "actual.bin");
            var result = await ArchiveRefresh.RunAsync(archive, output, day, options, folder).ConfigureAwait(false);
            if (wrong)
            {
                Expect(result.IsFailure && result.Errors[0] is WhiteListFlatFileChecksumMismatchError, variant + " accepts a wrong .sha512sum");
                Expect(!File.Exists(output), variant + " left its day file after a checksum mismatch");
            }
            else
            {
                Expect(result.IsSuccess, variant + " rejects the right .sha512sum");
                CheckSameFile(expected, output, variant + " on the test JSON");
            }

            PathUtil.DeleteQuietly(output);
            cases++;
        }

        return cases;
    }

    // The ministry's test JSON in a 7z with a .sha512sum that doesn't match: the package and every checked variant fail with a checksum
    // mismatch and leave no day file; with the right .sha512sum, every variant writes the package's file.
    private static async Task<string?> CheckWrongChecksumAsync(string sevenZip, string testJson, string work)
    {
        var folder = Path.Join(work, "wrong-checksum");
        Directory.CreateDirectory(folder);
        PathUtil.EmptyDirectory(folder);
        const string name = "20191121.json";
        var json = await File.ReadAllBytesAsync(testJson).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Join(folder, name), json).ConfigureAwait(false);
        var day = new DateOnly(2019, 11, 21);
        var right = Convert.ToHexStringLower(SHA512.HashData(json));
        var cases = 0;
        foreach (var wrong in new[] { false, true })
        {
            var digest = wrong ? new string('0', 128) : right;
            await File.WriteAllTextAsync(Path.Join(folder, name + ".sha512sum"), digest + "  " + name + "\n").ConfigureAwait(false);
            SevenZip.Create(sevenZip, folder, "test.7z", name, name + ".sha512sum");
            var archive = Path.Join(folder, "test.7z");
            var expected = Path.Join(folder, "expected.bin");
            var package = await Components.ArchiveReading.StreamAsync(archive, expected, day).ConfigureAwait(false);
            Expect(wrong ? package.IsFailure && package.Errors[0] is WhiteListFlatFileChecksumMismatchError : package.IsSuccess,
                "the package's decoder " + (wrong ? "accepts a wrong" : "rejects the right") + " .sha512sum");
            cases += await CheckVariantsOnArchiveAsync(archive, expected, day, folder, wrong).ConfigureAwait(false);
            PathUtil.DeleteQuietly(expected);
        }

        PathUtil.EmptyDirectory(folder);
        return cases.ToString(CultureInfo.InvariantCulture) + " runs (right and wrong .sha512sum)";
    }
}
