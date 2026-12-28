using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Alternatives.Checksum;
using OpenUrzednik.Benchmarks.Alternatives.Lookup;
using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Integrity;

/// <summary>
/// #505: one block's checksum by block size, from memory: 16 blocks per operation, cycling through 16 MiB of the active list (more
/// than the CPU caches hold, as a lookup's blocks are). <c>MB/s</c> is the block size over the mean. XXH128 is the header checksum's
/// algorithm (#486), for scale; CRC-32C through <c>BitOperations</c> runs on .NET only, and <c>Crc32CLibrary</c> is
/// <c>System.IO.Hashing</c> 11.0's CRC-32C (<c>Crc32ParameterSet.Crc32C</c>, #506) on every runtime.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class BlockHashAlternatives : DataBenchmark
{
    private const int Blocks = 16;
    private const int Region = 16 << 20;
    private byte[] _bytes = [];
    private int _next;

    [Params(4096, 16384, 65536)]
    public int BlockSize { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        var day = DayFile.Open(Data.BinaryPath);
        _bytes = new byte[Math.Min(Region, day.ActiveCount * WhiteListFlatFileHash.Size / BlockSize * BlockSize)];
        using var file = new FileStream(Data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        file.Position = BinaryDayFormat.ActiveListOffset;
        DayFile.ReadExactly(file, _bytes, _bytes.Length);
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark(Baseline = true, OperationsPerInvoke = Blocks)]
    public ulong XxHash3() => Run(BlockHash.XxHash3);

    [Benchmark(OperationsPerInvoke = Blocks)]
    public ulong Crc32() => Run(BlockHash.Crc32);

    [Benchmark(OperationsPerInvoke = Blocks)]
    [RunsOn(Runs.Net)]
    public ulong Crc32C() => Run(BlockHash.Crc32C);

    [Benchmark(OperationsPerInvoke = Blocks)]
    public ulong Crc32CLibrary()
    {
        var sum = 0UL;
        var next = _next;
        for (var i = 0; i < Blocks; i++)
        {
            sum += System.IO.Hashing.Crc32.HashToUInt32(System.IO.Hashing.Crc32ParameterSet.Crc32C, _bytes.AsSpan(next, BlockSize));
            next = Advance(next);
        }

        _next = next;
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Blocks)]
    public ulong XxHash128()
    {
        var sum = 0UL;
        var next = _next;
        Span<byte> digest = stackalloc byte[16];
        for (var i = 0; i < Blocks; i++)
        {
            System.IO.Hashing.XxHash128.Hash(_bytes.AsSpan(next, BlockSize), digest);
            sum += digest[0];
            next = Advance(next);
        }

        _next = next;
        return sum;
    }

    internal static BenchmarkVolume Volume(DataSet _, BenchmarkCase benchmarkCase) => new(Parameter<int>(benchmarkCase, nameof(BlockSize)), 0, 0);

    private ulong Run(BlockHash hash)
    {
        if (!BlockHashes.IsSupported(hash))
            throw new NotSupportedException(hash + " isn't available on this runtime.");
        var sum = 0UL;
        var next = _next;
        for (var i = 0; i < Blocks; i++)
        {
            sum += BlockHashes.Compute(hash, _bytes.AsSpan(next, BlockSize));
            next = Advance(next);
        }

        _next = next;
        return sum;
    }

    private int Advance(int offset)
    {
        offset += BlockSize;
        return offset + BlockSize > _bytes.Length ? 0 : offset;
    }
}

/// <summary>
/// #505: one warm lookup in steady state (every block it touches checked before, for <c>Lazy</c>), as <see cref="LookupAlternatives"/>
/// measures it. <c>Baseline</c> is the mapped day file without checks (the package's lookup). <c>Lazy</c> reads a bit per touched block;
/// <c>Every</c> hashes the index slot's block and the bucket's blocks on each lookup. The format-2 file holds the table (a sidecar's
/// lookup is the same code over another mapping); the CRC-32C case uses a sidecar, so it needs no format-2 copy of its own.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class IntegrityLookupAlternatives : DataBenchmark
{
    private const int Lookups = 256;

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [GlobalCleanup] disposes it.")]
    private IHashStore? _store;
    private QuerySet? _queries;
    private int _next;

    [Params(LookupQuery.ActiveHit, LookupQuery.Miss, LookupQuery.Candidates24)]
    public LookupQuery Query { get; set; }

    [GlobalSetup(Target = nameof(Baseline))]
    public void SetupBaseline() => Open(new IntegrityVariant(IntegrityMode.Unchecked));

    [GlobalSetup(Target = nameof(Lazy4K))]
    public void SetupLazy4K() => Open(InFile(IntegrityMode.Lazy, 4096));

    [GlobalSetup(Target = nameof(Lazy16K))]
    public void SetupLazy16K() => Open(InFile(IntegrityMode.Lazy, 16384));

    [GlobalSetup(Target = nameof(Lazy64K))]
    public void SetupLazy64K() => Open(InFile(IntegrityMode.Lazy, 65536));

    [GlobalSetup(Target = nameof(Every4K))]
    public void SetupEvery4K() => Open(InFile(IntegrityMode.EveryTouch, 4096));

    [GlobalSetup(Target = nameof(Every16K))]
    public void SetupEvery16K() => Open(InFile(IntegrityMode.EveryTouch, 16384));

    [GlobalSetup(Target = nameof(Every64K))]
    public void SetupEvery64K() => Open(InFile(IntegrityMode.EveryTouch, 65536));

    [GlobalSetup(Target = nameof(Every4KCrc32C))]
    public void SetupEvery4KCrc32C() => Open(new IntegrityVariant(IntegrityMode.EveryTouch, TablePlacement.Sidecar, 4096, BlockHash.Crc32C));

    [GlobalCleanup]
    public void Cleanup()
    {
        _store?.Dispose();
        CloseData();
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Lookups)]
    public int Baseline() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Lazy4K() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Lazy16K() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Lazy64K() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Every4K() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Every16K() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Every64K() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    [RunsOn(Runs.Net)]
    public int Every4KCrc32C() => Run();

    private static IntegrityVariant InFile(IntegrityMode mode, int blockSize) => new(mode, TablePlacement.InFile, blockSize);

    private void Open(IntegrityVariant variant)
    {
        if (variant.HasTable && !BlockHashes.IsSupported(variant.Hash))
            throw new NotSupportedException(variant.Hash + " isn't available on this runtime.");
        OpenData();
        _queries = QuerySet.Load(Data.QueriesPath);
        _store?.Dispose();
        _store = variant.Open(Data);
        Verifier.CheckStore(_store, _queries, variant.Name);
    }

    // As LookupAlternatives.Run: single lookups, or groups of 24 candidates (so Candidates24 reports the time per group).
    private int Run()
    {
        var store = _store!;
        var queries = _queries!;
        if (Query == LookupQuery.Candidates24)
        {
            var found = 0;
            for (var i = 0; i < Lookups; i++)
            {
                if (store.FindFirst(queries.Candidates(_next++ % queries.CandidateGroups), out _) >= 0)
                    found++;
            }

            return found;
        }

        var hashes = Query == LookupQuery.ActiveHit ? queries.ActiveHits : queries.Misses;
        var hits = 0;
        var next = _next % hashes.Length;
        for (var i = 0; i < Lookups; i++)
        {
            if (store.Find(hashes[next]) != WhiteListFlatFileList.None)
                hits++;
            if (++next == hashes.Length)
                next = 0;
        }

        _next = next;
        return hits;
    }
}

/// <summary>
/// #505: a day's first lookup in a process, warm cache, in-process: open the day, look one active hit up (a new one each time), close.
/// <c>Library</c> is the package's disk store (SHA-256, the order and the indexes on the first lookup), <c>FullXxh128</c> the same
/// check after #486 (prototype), <c>Unchecked</c> the lower bound. The table variants check the table and the blocks the opening and
/// the lookup touch; <c>FullBlocks</c> checks every block (format 2's full check, what detecting damage in an untouched block costs).
/// <c>Size MB</c> is what a variant adds beside the format-1 file (the table, level 0, or the sidecar). The JIT and a cold page cache
/// are the <c>integrity</c> scenario's, which runs each variant in a fresh process.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class IntegrityOpenAlternatives : DataBenchmark
{
    private QuerySet? _queries;
    private IntegrityVariant? _variant;
    private int _next;

    [GlobalSetup(Target = nameof(Library))]
    public void SetupLibrary() => Setup(new IntegrityVariant(IntegrityMode.Library));

    [GlobalSetup(Target = nameof(FullXxh128))]
    public void SetupFullXxh128() => Setup(new IntegrityVariant(IntegrityMode.FullXxh128));

    [GlobalSetup(Target = nameof(Unchecked))]
    public void SetupUnchecked() => Setup(new IntegrityVariant(IntegrityMode.Unchecked));

    [GlobalSetup(Target = nameof(InFile4K))]
    public void SetupInFile4K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 4096));

    [GlobalSetup(Target = nameof(InFile16K))]
    public void SetupInFile16K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 16384));

    [GlobalSetup(Target = nameof(InFile64K))]
    public void SetupInFile64K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 65536));

    [GlobalSetup(Target = nameof(TwoLevel4K))]
    public void SetupTwoLevel4K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.TwoLevel, 4096));

    [GlobalSetup(Target = nameof(Sidecar4K))]
    public void SetupSidecar4K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 4096));

    [GlobalSetup(Target = nameof(Sidecar16K))]
    public void SetupSidecar16K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 16384));

    [GlobalSetup(Target = nameof(Sidecar64K))]
    public void SetupSidecar64K() => Setup(new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 65536));

    [GlobalSetup(Target = nameof(FullBlocks4K))]
    public void SetupFullBlocks4K() => Setup(new IntegrityVariant(IntegrityMode.FullBlocks, TablePlacement.InFile, 4096));

    [GlobalSetup(Target = nameof(FullBlocks64K))]
    public void SetupFullBlocks64K() => Setup(new IntegrityVariant(IntegrityMode.FullBlocks, TablePlacement.InFile, 65536));

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark(Baseline = true)]
    public WhiteListFlatFileList Library() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList FullXxh128() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList Unchecked() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList InFile4K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList InFile16K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList InFile64K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList TwoLevel4K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList Sidecar4K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList Sidecar16K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList Sidecar64K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList FullBlocks4K() => OpenAndFind();

    [Benchmark]
    public WhiteListFlatFileList FullBlocks64K() => OpenAndFind();

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(0, 0, IntegrityImages.ExtraBytes(data, VariantOf(MethodName(benchmarkCase))));

    internal static IntegrityVariant VariantOf(string method) => method switch
    {
        nameof(Library) => new IntegrityVariant(IntegrityMode.Library),
        nameof(FullXxh128) => new IntegrityVariant(IntegrityMode.FullXxh128),
        nameof(Unchecked) => new IntegrityVariant(IntegrityMode.Unchecked),
        nameof(InFile4K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 4096),
        nameof(InFile16K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 16384),
        nameof(InFile64K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.InFile, 65536),
        nameof(TwoLevel4K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.TwoLevel, 4096),
        nameof(Sidecar4K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 4096),
        nameof(Sidecar16K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 16384),
        nameof(Sidecar64K) => new IntegrityVariant(IntegrityMode.Lazy, TablePlacement.Sidecar, 65536),
        nameof(FullBlocks4K) => new IntegrityVariant(IntegrityMode.FullBlocks, TablePlacement.InFile, 4096),
        _ => new IntegrityVariant(IntegrityMode.FullBlocks, TablePlacement.InFile, 65536),
    };

    private void Setup(IntegrityVariant variant)
    {
        OpenData();
        _queries = QuerySet.Load(Data.QueriesPath);
        _variant = variant;
        using var store = variant.Open(Data);
        Verifier.CheckStore(store, _queries, variant.Name);
    }

    private WhiteListFlatFileList OpenAndFind()
    {
        var hits = _queries!.ActiveHits;
        using var store = _variant!.Open(Data);
        var list = store.Find(hits[_next++ % hits.Length]);
        Verifier.Expect(list == WhiteListFlatFileList.Active, "an active hit wasn't found");
        return list;
    }
}

/// <summary>
/// #505: what the block table adds to the import's single validating read. <c>Baseline</c> is #486's validator prototype (XXH128, the
/// order, the indexes, the masks; 1 MiB chunks, <see cref="DayValidators"/>); the others feed the same chunks to a
/// <see cref="BlockTableBuilder"/> too. Writing the table (a sidecar, or the format-2 file's tail) is one more write of at most 464 KB.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class IntegrityImportAlternatives : DataBenchmark
{
    [GlobalSetup]
    public void Setup() => OpenData();

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark(Baseline = true)]
    public Task<long> Baseline() => Validate(null);

    [Benchmark]
    public Task<long> Blocks4K() => Validate(BlockHash.XxHash3, 4096);

    [Benchmark]
    public Task<long> Blocks16K() => Validate(BlockHash.XxHash3, 16384);

    [Benchmark]
    public Task<long> Blocks64K() => Validate(BlockHash.XxHash3, 65536);

    [Benchmark]
    public Task<long> Blocks4KCrc32() => Validate(BlockHash.Crc32, 4096);

    [Benchmark]
    [RunsOn(Runs.Net)]
    public Task<long> Blocks4KCrc32C() => Validate(BlockHash.Crc32C, 4096);

    internal static BenchmarkVolume Volume(DataSet data)
        => new(DataSet.SizeOf(data.BinaryPath), data.Hashes, DataSet.SizeOf(data.BinaryPath));

    private async Task<long> Validate(BlockHash? hash, int blockSize = 0)
    {
        BlockTableBuilder? blocks = null;
        if (hash is { } kind)
        {
            if (!BlockHashes.IsSupported(kind))
                throw new NotSupportedException(kind + " isn't available on this runtime.");
            blocks = new BlockTableBuilder(kind, blockSize, DataSet.SizeOf(Data.BinaryPath) - BinaryDayFormat.HeaderLength);
        }

        var result = await DayValidators.RunAsync(Data.BinaryPath, DayChecksum.XxHash128, check: true, parallel: false, DayValidators.DefaultBuffer, blocks)
            .ConfigureAwait(false);
        Verifier.Expect(result.IsValid, "the validator rejected the data set's day file");
        return result.Active.Count + (blocks?.Finish().Length ?? 0);
    }
}
