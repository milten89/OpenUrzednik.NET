using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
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
