using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Columns;

using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// Hex decoding of a hash's 128 digits, in ns per hash over 1,024 of the data set's hashes: <c>Library</c> is what the package's
/// decoder calls on this runtime (<c>HexDigits.TryDecode</c>: the BCL's UTF-8 <c>Convert.FromHexString</c> on .NET 10 and later, the table
/// decoder on .NET Framework), <c>Scalar</c> .NET's scalar loop as the package's polyfill had it before #482, on every runtime. Compare them across runtimes (<c>--runtimes</c>).
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class HexBenchmarks
{
    private const int Count = 1024;

    private readonly byte[] _destination = new byte[64];
    private byte[][] _texts = [];

    [GlobalSetup]
    public void Setup()
    {
        var queries = QuerySet.Load(DataSet.OpenCurrent().QueriesPath);
        _texts = new byte[Count][];
        var bytes = new byte[64];
        for (var i = 0; i < Count; i++)
        {
            queries.ActiveHits[i % queries.ActiveHits.Length].CopyTo(bytes);
            _texts[i] = Hex.ToUtf8(bytes);
            Verifier.Expect(Hex.Library(_texts[i], _destination) && _destination.AsSpan().SequenceEqual(bytes), "the library's decoder is wrong");
            Verifier.Expect(Hex.Scalar(_texts[i], _destination) && _destination.AsSpan().SequenceEqual(bytes), "the scalar decoder is wrong");
        }
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Count)]
    public bool Library()
    {
        var ok = true;
        for (var i = 0; i < Count; i++)
            ok &= Hex.Library(_texts[i], _destination);
        return ok;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public bool Scalar()
    {
        var ok = true;
        for (var i = 0; i < Count; i++)
            ok &= Hex.Scalar(_texts[i], _destination);
        return ok;
    }
}
