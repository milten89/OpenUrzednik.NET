using System.Security.Cryptography;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>What the SHA-512 runs over.</summary>
public enum ChecksumInput
{
    /// <summary>The JSON, as the package checks it against the archive's <c>.sha512sum</c> entry.</summary>
    Json,

    /// <summary>The <c>.7z</c> itself, for a cold cache that would keep a checksum of the archive.</summary>
    Archive,
}

/// <summary>
/// The archive checksum: SHA-512 (<c>IncrementalHash</c>, as the package) over a file read in 80 KiB blocks, checked against the
/// <c>.sha512sum</c> entry for the JSON.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class ChecksumBenchmarks : DataBenchmark
{
    private readonly byte[] _buffer = new byte[81_920];
    private readonly byte[] _expected = new byte[64];

    [Params(ChecksumInput.Json, ChecksumInput.Archive)]
    public ChecksumInput Input { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (Input == ChecksumInput.Archive && !Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");
        Verifier.Expect(Sha512Sum.TryParse(File.ReadAllBytes(Data.ChecksumPath), _expected), "the .sha512sum entry holds no checksum");
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark]
    public byte[] Sha512()
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var file = new FileStream(Input == ChecksumInput.Json ? Data.JsonPath : Data.ArchivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1,
            FileOptions.SequentialScan);
        int read;
        while ((read = file.Read(_buffer, 0, _buffer.Length)) != 0)
            sha.AppendData(_buffer, 0, read);
        var hash = sha.GetHashAndReset();
        if (Input == ChecksumInput.Json)
            Verifier.Expect(hash.AsSpan().SequenceEqual(_expected), "the JSON doesn't match its .sha512sum");
        return hash;
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var size = DataSet.SizeOf(Parameter<ChecksumInput>(benchmarkCase, nameof(Input)) == ChecksumInput.Json ? data.JsonPath : data.ArchivePath);
        return new BenchmarkVolume(Math.Max(0, size), 0, Math.Max(0, size));
    }
}
