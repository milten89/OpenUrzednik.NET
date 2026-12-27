using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

namespace OpenUrzednik.Benchmarks.Alternatives.JsonDecode;

/// <summary>
/// #464, step 5, in two categories:
/// <list type="bullet">
/// <item><c>Decode</c>: the day's JSON to a binary day file, one decode per iteration. <c>Baseline</c> is the package's
/// <c>JsonDayDecoder</c> with its default buffer, 256 KiB since #463, and <c>JsonDayDecoder256K</c> the same decoder with the buffer set
/// explicitly. Since #483 the decoder reads the JSON with its own tokenizer, the package's form of the hand-written scanner
/// (<see cref="ScannerDayDecoder"/>, 256 KiB), which runs here with each hex decoder. Every output is checked against the data
/// set's <c>day.bin</c> after its iteration.</item>
/// <item><c>Hex</c>: one hash's 128 digits, ns per hash over 1,024 of the data set's hashes, by <see cref="HexDecoderKind"/>.</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class JsonDecodeAlternatives : DataBenchmark
{
    private const int HexCount = 1024;
    private const int ScannerBuffer = 256 * 1024;

    private readonly byte[] _destination = new byte[64];
    private byte[][] _texts = [];
    private string _output = "";
    private OpenUrzednikResult<BinaryDayInfo> _result;
    private byte[] _expectedChecksum = [];

    [GlobalSetup(Targets = [nameof(Baseline), nameof(JsonDayDecoder256K), nameof(ScannerLibraryHex), nameof(ScannerScalarHex), nameof(ScannerTableHex),
        nameof(ScannerSimdHex)])]
    public void SetupDecode()
    {
        OpenData();
        _expectedChecksum = Verifier.Sha256Of(Data.BinaryPath);
    }

    [GlobalSetup(Targets = [nameof(HexLibrary), nameof(HexScalar), nameof(HexTable), nameof(HexSimd)])]
    public void SetupHex()
    {
        var queries = QuerySet.Load(DataSet.OpenCurrent().QueriesPath);
        _texts = new byte[HexCount][];
        var bytes = new byte[64];
        for (var i = 0; i < HexCount; i++)
        {
            queries.ActiveHits[i % queries.ActiveHits.Length].CopyTo(bytes);
            _texts[i] = Hex.ToUtf8(bytes);
            foreach (HexDecoderKind kind in Enum.GetValues<HexDecoderKind>())
            {
                Verifier.Expect(HexDecoders.Decode(kind, _texts[i], _destination) && _destination.AsSpan().SequenceEqual(bytes), kind + " decodes a hash wrong");
            }
        }
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup(Targets = [nameof(Baseline), nameof(JsonDayDecoder256K), nameof(ScannerLibraryHex), nameof(ScannerScalarHex), nameof(ScannerTableHex),
        nameof(ScannerSimdHex)])]
    public void BeforeDecode() => _output = NextWorkFile(".bin");

    [IterationCleanup(Targets = [nameof(Baseline), nameof(JsonDayDecoder256K), nameof(ScannerLibraryHex), nameof(ScannerScalarHex), nameof(ScannerTableHex),
        nameof(ScannerSimdHex)])]
    public void AfterDecode()
    {
        Verifier.CheckDay(_result, Data, "the decoder");
        Verifier.Expect(Verifier.Sha256Of(_output).AsSpan().SequenceEqual(_expectedChecksum), "the decoder wrote other bytes than day.bin");
        PathUtil.DeleteQuietly(_output);
    }

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Decode")]
    public async Task Baseline()
    {
        using var json = OpenJson();
        _result = await JsonDayDecoder.DecodeAsync(json, _output, Data.Day, CancellationToken.None).ConfigureAwait(false);
    }

    [Benchmark]
    [BenchmarkCategory("Decode")]
    public async Task JsonDayDecoder256K()
    {
        using var json = OpenJson();
        _result = await JsonDayDecoder.DecodeAsync(json, _output, Data.Day, new DecoderSettings { BufferLength = ScannerBuffer }, CancellationToken.None)
            .ConfigureAwait(false);
    }

    [Benchmark]
    [BenchmarkCategory("Decode")]
    public Task ScannerLibraryHex() => Scan(HexDecoderKind.Library);

    [Benchmark]
    [BenchmarkCategory("Decode")]
    public Task ScannerScalarHex() => Scan(HexDecoderKind.Scalar);

    [Benchmark]
    [BenchmarkCategory("Decode")]
    public Task ScannerTableHex() => Scan(HexDecoderKind.Table);

    [Benchmark]
    [BenchmarkCategory("Decode")]
    [RunsOn(Runs.Net)]
    public Task ScannerSimdHex() => Scan(HexDecoderKind.Simd);

    [Benchmark(Baseline = true, OperationsPerInvoke = HexCount)]
    [BenchmarkCategory("Hex")]
    public bool HexLibrary() => DecodeAll(HexDecoderKind.Library);

    [Benchmark(OperationsPerInvoke = HexCount)]
    [BenchmarkCategory("Hex")]
    public bool HexScalar() => DecodeAll(HexDecoderKind.Scalar);

    [Benchmark(OperationsPerInvoke = HexCount)]
    [BenchmarkCategory("Hex")]
    public bool HexTable() => DecodeAll(HexDecoderKind.Table);

    [Benchmark(OperationsPerInvoke = HexCount)]
    [BenchmarkCategory("Hex")]
    [RunsOn(Runs.Net)]
    public bool HexSimd() => DecodeAll(HexDecoderKind.Simd);

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => MethodName(benchmarkCase).StartsWith("Hex", StringComparison.Ordinal) ? default : new BenchmarkVolume(DataSet.SizeOf(data.JsonPath), data.Hashes, 0);

    private FileStream OpenJson()
        => new(Data.JsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private async Task Scan(HexDecoderKind hex)
    {
        using var json = OpenJson();
        _result = await ScannerDayDecoder.DecodeAsync(json, _output, Data.Day, ScannerBuffer, hex, CancellationToken.None).ConfigureAwait(false);
    }

    private bool DecodeAll(HexDecoderKind kind)
    {
        var ok = true;
        for (var i = 0; i < HexCount; i++)
            ok &= HexDecoders.Decode(kind, _texts[i], _destination);
        return ok;
    }
}
