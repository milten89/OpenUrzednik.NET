using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Columns;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// <c>WhiteListFlatFileHash</c>: the calls a binary search makes on every lookup, in ns per call over 1,024 of the data set's
/// hashes: <c>Equals</c> and <c>CompareTo</c> of equal hashes (all eight words compared, the worst case) and of neighbours in the
/// sorted list, the 16-bit prefix (through <c>CopyTo</c>, as a store gets it), <c>FromBytes</c> and <c>CopyTo</c>. None allocates.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class HashStructBenchmarks
{
    private const int Count = 1024;

    private readonly byte[] _bytes = new byte[Count * WhiteListFlatFileHash.Size];
    private WhiteListFlatFileHash[] _hashes = [];
    private WhiteListFlatFileHash[] _copies = [];

    [GlobalSetup]
    public void Setup()
    {
        var data = DataSet.OpenCurrent();
        var day = DayFile.Open(data.BinaryPath);
        using var reader = day.OpenReader(WhiteListFlatFileList.Active);
        _hashes = new WhiteListFlatFileHash[Count + 1];
        var read = reader.ReadAsync(_hashes).AsTask().GetAwaiter().GetResult();
        Verifier.Expect(read == _hashes.Length, "the data set has too few hashes");
        _copies = (WhiteListFlatFileHash[])_hashes.Clone();
        for (var i = 0; i < Count; i++)
        {
            _hashes[i].CopyTo(_bytes.AsSpan(i * WhiteListFlatFileHash.Size));
            Verifier.Expect(_hashes[i].CompareTo(_hashes[i + 1]) < 0 && _hashes[i].Equals(_copies[i]), "CompareTo or Equals disagrees with the file");
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int EqualsSame()
    {
        var equal = 0;
        for (var i = 0; i < Count; i++)
        {
            if (_hashes[i].Equals(_copies[i]))
                equal++;
        }

        return equal;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int CompareToSame()
    {
        var sum = 0;
        for (var i = 0; i < Count; i++)
            sum += _hashes[i].CompareTo(_copies[i]);
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int CompareToNeighbour()
    {
        var sum = 0;
        for (var i = 0; i < Count; i++)
            sum += _hashes[i].CompareTo(_hashes[i + 1]);
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int Prefix()
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        var sum = 0;
        for (var i = 0; i < Count; i++)
        {
            _hashes[i].CopyTo(bytes);
            sum += HashStores.Prefix(bytes);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public WhiteListFlatFileHash FromBytes()
    {
        var last = default(WhiteListFlatFileHash);
        for (var i = 0; i < Count; i++)
            last = WhiteListFlatFileHash.FromBytes(_bytes.AsSpan(i * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size));
        return last;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public byte CopyTo()
    {
        for (var i = 0; i < Count; i++)
            _hashes[i].CopyTo(_bytes.AsSpan(i * WhiteListFlatFileHash.Size));
        return _bytes[0];
    }
}
