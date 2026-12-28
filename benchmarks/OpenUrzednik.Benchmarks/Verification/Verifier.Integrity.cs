using System.Globalization;
using System.IO.Hashing;
using System.Text;

using OpenUrzednik.Benchmarks.Alternatives.Integrity;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Verification;

/// <summary>
/// <c>verify</c>'s checks of #505's prototypes (<c>Alternatives/Integrity</c>): the checksums against their known answers, the streamed
/// table against one built block by block, every variant against the known answers, and what each finds in damaged copies.
/// <c>verify --integrity</c> runs only these.
/// </summary>
internal sealed partial class Verifier
{
    private static readonly IntegrityVariant[] CheckedVariants =
    [
        .. IntegrityVariant.ScenarioVariants,
        new(IntegrityMode.EveryTouch, TablePlacement.InFile, 4096),
        new(IntegrityMode.EveryTouch, TablePlacement.InFile, 16384),
        new(IntegrityMode.EveryTouch, TablePlacement.InFile, 65536),
        new(IntegrityMode.EveryTouch, TablePlacement.Sidecar, 4096, BlockHash.Crc32C),
        new(IntegrityMode.FullBlocks, TablePlacement.InFile, 4096),
    ];

    private async Task RunIntegrityAsync()
    {
        var work = data.PrepareWorkDirectory("verify-integrity");
        await CheckIntegrityAlternativesAsync(QuerySet.Load(data.QueriesPath), work).ConfigureAwait(false);
        PathUtil.EmptyDirectory(work);

        await log.WriteLineAsync().ConfigureAwait(false);
        await log.WriteLineAsync(_failures == 0
            ? string.Format(CultureInfo.InvariantCulture, "verify: all checks passed ({0} skipped)", _skipped)
            : string.Format(CultureInfo.InvariantCulture, "verify: {0} check(s) FAILED", _failures)).ConfigureAwait(false);
    }

    private async Task CheckIntegrityAlternativesAsync(QuerySet queries, string work)
    {
        await CheckAsync("#505 block checksums: known answers, and a streamed table against one hashed block by block",
            () => Task.FromResult<string?>(CheckBlockHashes())).ConfigureAwait(false);

        foreach (var variant in CheckedVariants)
        {
            if (variant.HasTable && !BlockHashes.IsSupported(variant.Hash))
            {
                Skip("#505 integrity " + variant.Name, variant.Hash + " needs .NET");
                continue;
            }

            await CheckAsync("#505 integrity " + variant.Name, () =>
            {
                using var store = variant.Open(data);
                CheckStore(store, queries, variant.Name);
                var day = DayFile.Open(data.BinaryPath);
                if (store is IntegrityStore prototype)
                    Expect(prototype.Masks.SequenceEqual(day.Masks), variant.Name + ": the masks differ from day.bin's");
                return Task.FromResult<string?>("extra " + (IntegrityImages.ExtraBytes(data, variant) / 1024.0).ToString("N1", CultureInfo.InvariantCulture) + " KiB");
            }).ConfigureAwait(false);
        }

        await CheckAsync("#505 Lazy: a block is checked once, EveryTouch on every lookup", () => Task.FromResult<string?>(CheckBlockCounts(queries)))
            .ConfigureAwait(false);
        await CheckAsync("#505 damage: what each variant finds in a damaged copy", () => Task.FromResult<string?>(CheckDamage(queries, work)))
            .ConfigureAwait(false);
    }

    private static string CheckBlockHashes()
    {
        var check = "123456789"u8;
        Expect(BlockHashes.Compute(BlockHash.Crc32, check) == 0xCBF43926, "CRC-32 of 123456789 isn't CBF43926");
        if (BlockHashes.IsSupported(BlockHash.Crc32C))
            Expect(BlockHashes.Compute(BlockHash.Crc32C, check) == 0xE3069283, "CRC-32C of 123456789 isn't E3069283");
        Expect(Crc32.HashToUInt32(Crc32ParameterSet.Crc32C, check) == 0xE3069283,
            "System.IO.Hashing's CRC-32C of 123456789 isn't E3069283");
        Expect(BlockHashes.Compute(BlockHash.XxHash3, check) == XxHash3.HashToUInt64(check), "XXH3 differs from System.IO.Hashing's");

        // 1 MiB and 1,000 bytes of pseudo-random data, streamed in chunks of uneven sizes, against each block hashed alone.
        var random = new Random(505);
        var bytes = new byte[(1 << 20) + 1000];
        random.NextBytes(bytes);
        foreach (var hash in Enum.GetValues<BlockHash>().Where(BlockHashes.IsSupported))
        {
            foreach (var blockSize in IntegrityImages.BlockSizes)
            {
                var builder = new Alternatives.Integrity.BlockTableBuilder(hash, blockSize, bytes.Length);
                var offset = 0;
                var chunk = 1;
                while (offset < bytes.Length)
                {
                    var length = Math.Min(chunk, bytes.Length - offset);
                    builder.Append(bytes.AsSpan(offset, length));
                    offset += length;
                    chunk = (chunk * 7) + 3;
                }

                var table = builder.Finish();
                for (var block = 0L; block < builder.BlockCount; block++)
                {
                    var start = (int)(block * blockSize);
                    var expected = BlockHashes.Compute(hash, bytes.AsSpan(start, Math.Min(blockSize, bytes.Length - start)));
                    Expect(BlockHashes.Read(hash, table, block) == expected, FormattableString.Invariant($"{hash} {blockSize}: block {block} differs"));
                }
            }
        }

        return "CRC-32, CRC-32C" + (BlockHashes.IsSupported(BlockHash.Crc32C) ? "" : " (skipped)") + ", XXH3";
    }

    // A first lookup checks the blocks under its index slot and bucket; the same lookup again checks none (Lazy) or the same (EveryTouch).
    private string CheckBlockCounts(QuerySet queries)
    {
        var hit = queries.ActiveHits[1];
        using var lazy = (IntegrityStore)new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 4096).Open(data);
        var opened = lazy.BlocksChecked;
        Expect(lazy.Find(hit) == WhiteListFlatFileList.Active, "Lazy: the hit wasn't found");
        var first = lazy.BlocksChecked - opened;
        Expect(first >= 2, "Lazy: the first lookup checked fewer than 2 blocks (slot and bucket)");
        Expect(lazy.Find(hit) == WhiteListFlatFileList.Active && lazy.BlocksChecked - opened == first, "Lazy: the second lookup checked blocks again");

        using var every = (IntegrityStore)new IntegrityVariant(IntegrityMode.EveryTouch, TablePlacement.InFile, 4096).Open(data);
        var start = every.BlocksChecked;
        every.Find(hit);
        var once = every.BlocksChecked - start;
        every.Find(hit);
        Expect(every.BlocksChecked - start == 2 * once, "EveryTouch: the second lookup didn't check its blocks again");

        using var twoLevel = (IntegrityStore)new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.TwoLevel, 4096).Open(data);
        twoLevel.Find(hit);
        Expect(twoLevel.TablePagesChecked is >= 1 and <= 4, "TwoLevel: a lookup didn't check one to four table pages");
        return FormattableString.Invariant($"opening {opened} blocks (the masks), first lookup {first}, table pages {twoLevel.TablePagesChecked}");
    }

    private string CheckDamage(QuerySet queries, string work)
    {
        var targets = DamageTargets.Find(data);
        var hit = queries.ActiveHits[0];
        var report = new StringBuilder();
        var lazy4 = new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 4096);
        var every4 = new IntegrityVariant(IntegrityMode.EveryTouch, TablePlacement.InFile, 4096);
        var twoLevel = new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.TwoLevel, 4096);
        var sidecar64 = new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 65536);
        var full64 = new IntegrityVariant(IntegrityMode.FullBlocks, TablePlacement.InFile, 65536);
        var fullXxh = new IntegrityVariant(IntegrityMode.FullXxh128);
        var none = new IntegrityVariant(IntegrityMode.Unchecked);
        foreach (var variant in new[] { lazy4, every4, twoLevel, sidecar64, full64, fullXxh, none })
            IntegrityImages.Ensure(data, variant);

        // The damage a lookup reads: detected by every checked variant; the unchecked file answers wrong.
        foreach (var variant in new[] { lazy4, every4, twoLevel, sidecar64 })
        {
            ExpectOutcome(variant, targets.Bucket, hit, work, "detected-lookup");
            ExpectOutcome(variant, targets.Slot, hit, work, "detected-lookup");
            ExpectOutcome(variant, targets.Untouched, hit, work, "right");
        }

        foreach (var variant in new[] { full64, fullXxh })
            ExpectOutcome(variant, targets.Untouched, hit, work, "detected-open");
        report.Append("unchecked file, damaged hash: ").Append(Outcome(none, targets.Bucket, null, hit, work));

        // The table and the header: refused at the opening (a two-level file on the first use of the table page).
        var layout = DayFile.Open(data.BinaryPath).Layout;
        var tableOffset = (layout.FileLength + IntegrityImages.Page - 1) / IntegrityImages.Page * IntegrityImages.Page;
        var bucketBlock = (targets.Bucket - BinaryDayFormat.HeaderLength) / 4096;
        ExpectOutcome(lazy4, tableOffset + 5, hit, work, "detected-open");
        ExpectOutcome(twoLevel, tableOffset + (bucketBlock * sizeof(ulong)), hit, work, "detected-lookup");
        ExpectOutcome(lazy4, BinaryDayFormat.TransformationCountOffset, hit, work, "detected-open");
        ExpectOutcome(sidecar64, BinaryDayFormat.TransformationCountOffset, hit, work, "detected-open");
        ExpectOutcome(sidecar64, BinaryDayFormat.ChecksumOffset + 3, hit, work, "detected-open");

        // A damaged sidecar.
        var sidecar = sidecar64.SidecarPath(data)!;
        var damagedSidecar = Path.Join(work, "damaged.blocks");
        IntegrityImages.DamagedCopy(sidecar, damagedSidecar, SidecarLayout.HeaderLength + 3);
        var outcome = Outcome(sidecar64, -1, damagedSidecar, hit, work);
        Expect(string.Equals(outcome, "detected-open", StringComparison.Ordinal), "a damaged sidecar table: " + outcome);
        PathUtil.DeleteQuietly(damagedSidecar);
        return report.ToString();
    }

    private void ExpectOutcome(IntegrityVariant variant, long offset, WhiteListFlatFileHash hit, string work, string expected)
    {
        var outcome = Outcome(variant, offset, null, hit, work);
        Expect(string.Equals(outcome, expected, StringComparison.Ordinal),
            FormattableString.Invariant($"{variant.Name}, byte {offset} damaged: {outcome}, expected {expected}"));
    }

    // Opens the variant over a copy of its day file with one byte damaged (none for a negative offset) and looks the hit up.
    private string Outcome(IntegrityVariant variant, long offset, string? sidecar, WhiteListFlatFileHash hit, string work)
    {
        var copy = Path.Join(work, "damaged.bin");
        if (offset >= 0)
            IntegrityImages.DamagedCopy(variant.DayPath(data), copy, offset);
        else
            File.Copy(variant.DayPath(data), copy, overwrite: true);
        var stage = "open";
        try
        {
            using var store = IntegrityStore.Open(variant, copy, sidecar ?? variant.SidecarPath(data), data);
            stage = "lookup";
            return store.Find(hit) == WhiteListFlatFileList.Active ? "right" : "WRONG";
        }
        catch (InvalidDataException)
        {
            return "detected-" + stage;
        }
        finally
        {
            PathUtil.DeleteQuietly(copy);
        }
    }
}
