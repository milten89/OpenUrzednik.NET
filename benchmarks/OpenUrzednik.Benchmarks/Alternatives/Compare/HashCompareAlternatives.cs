using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Alternatives.Compare;

/// <summary>
/// #464, step 4, in four categories, each with its own baseline:
/// <list type="bullet">
/// <item><c>Order</c>: the order of neighbours in the active list (they share about three leading bytes), ns per comparison.</item>
/// <item><c>OrderEqual</c>: the order of two equal hashes, the worst case (all 64 bytes).</item>
/// <item><c>Equality</c>: equality of two equal hashes, a lookup's last step.</item>
/// <item><c>SortCheck</c>: the sort check and prefix counts of the whole active list in memory (the decoder's and validator's work).</item>
/// </list>
/// The baselines are the struct's <see cref="WhiteListFlatFileHash.CompareTo"/> and <see cref="WhiteListFlatFileHash.Equals(WhiteListFlatFileHash)"/>
/// (eight big-endian <see cref="ulong"/> fields), and for the sort check the package's <c>SortedHashScanner</c>.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class HashCompareAlternatives : DataBenchmark
{
    private const int Pairs = 4096;

    private byte[] _bytes = [];
    private byte[] _copy = [];
    private WhiteListFlatFileHash[] _hashes = [];
    private WhiteListFlatFileHash[] _hashCopies = [];
    private byte[] _list = [];

    [GlobalSetup(Targets = [nameof(StructCompareTo), nameof(SequenceCompareTo), nameof(UlongCompare), nameof(VectorCompare),
        nameof(StructCompareToEqual), nameof(SequenceCompareToEqual), nameof(UlongCompareEqual), nameof(VectorCompareEqual),
        nameof(StructEquals), nameof(SequenceEqual), nameof(VectorEquals)])]
    public void SetupPairs()
    {
        OpenData();
        var day = DayFile.Open(Data.BinaryPath);
        using var file = new FileStream(day.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        _bytes = new byte[(Pairs + 1) * WhiteListFlatFileHash.Size];
        file.Position = day.ListOffset(WhiteListFlatFileList.Active) + (day.ActiveCount / 2 * WhiteListFlatFileHash.Size);
        DayFile.ReadExactly(file, _bytes, _bytes.Length);
        _copy = (byte[])_bytes.Clone();
        _hashes = new WhiteListFlatFileHash[Pairs + 1];
        _hashCopies = new WhiteListFlatFileHash[Pairs + 1];
        for (var i = 0; i <= Pairs; i++)
        {
            _hashes[i] = WhiteListFlatFileHash.FromBytes(Hash(_bytes, i));
            _hashCopies[i] = WhiteListFlatFileHash.FromBytes(Hash(_copy, i));
        }

        for (var i = 0; i < Pairs; i++)
        {
            var expected = _hashes[i].CompareTo(_hashes[i + 1]);
            Verifier.Expect(expected < 0, "the active list's neighbours aren't ascending");
            Verifier.Expect(Math.Sign(HashComparers.SequenceCompare(Hash(_bytes, i), Hash(_bytes, i + 1))) == -1
                && Math.Sign(HashComparers.UlongCompare(Hash(_bytes, i), Hash(_bytes, i + 1))) == -1
                && Math.Sign(HashComparers.VectorCompare(Hash(_bytes, i), Hash(_bytes, i + 1))) == -1
                && Math.Sign(HashComparers.VectorCompare(Hash(_bytes, i + 1), Hash(_bytes, i))) == 1, "a comparer gets the order of neighbours wrong");
            Verifier.Expect(HashComparers.UlongCompare(Hash(_bytes, i), Hash(_copy, i)) == 0 && HashComparers.VectorCompare(Hash(_bytes, i), Hash(_copy, i)) == 0
                && HashComparers.VectorEquals(Hash(_bytes, i), Hash(_copy, i)) && !HashComparers.VectorEquals(Hash(_bytes, i), Hash(_bytes, i + 1)),
                "a comparer gets equal hashes wrong");
        }
    }

    [GlobalSetup(Targets = [nameof(SortCheckScanner), nameof(SortCheckSequence), nameof(SortCheckUlong), nameof(SortCheckVector)])]
    public void SetupList()
    {
        OpenData();
        _list = DayFile.Open(Data.BinaryPath).ReadListBytes(WhiteListFlatFileList.Active);
        var expected = SortChecks.Scanner(_list);
        Verifier.Expect(expected.IsSorted, "the active list isn't sorted");
        Verifier.Expect(SortChecks.Sequence(_list).SameAs(expected) && SortChecks.Ulong(_list).SameAs(expected) && SortChecks.Vector(_list).SameAs(expected),
            "a sort check disagrees with the package's scanner");
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark(Baseline = true, OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Order")]
    public int StructCompareTo()
    {
        var sum = 0;
        var hashes = _hashes;
        for (var i = 0; i < Pairs; i++)
            sum += hashes[i].CompareTo(hashes[i + 1]);
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Order")]
    public int SequenceCompareTo()
    {
        var sum = 0;
        for (var i = 0; i < Pairs; i++)
            sum += HashComparers.SequenceCompare(Hash(_bytes, i), Hash(_bytes, i + 1));
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Order")]
    public int UlongCompare()
    {
        var sum = 0;
        for (var i = 0; i < Pairs; i++)
            sum += HashComparers.UlongCompare(Hash(_bytes, i), Hash(_bytes, i + 1));
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Order")]
    [RunsOn(Runs.Net | Runs.Vector256)]
    public int VectorCompare()
    {
        var sum = 0;
        for (var i = 0; i < Pairs; i++)
            sum += HashComparers.VectorCompare(Hash(_bytes, i), Hash(_bytes, i + 1));
        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("OrderEqual")]
    public int StructCompareToEqual()
    {
        var sum = 0;
        var hashes = _hashes;
        var copies = _hashCopies;
        for (var i = 0; i < Pairs; i++)
            sum += hashes[i].CompareTo(copies[i]);
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("OrderEqual")]
    public int SequenceCompareToEqual()
    {
        var sum = 0;
        for (var i = 0; i < Pairs; i++)
            sum += HashComparers.SequenceCompare(Hash(_bytes, i), Hash(_copy, i));
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("OrderEqual")]
    public int UlongCompareEqual()
    {
        var sum = 0;
        for (var i = 0; i < Pairs; i++)
            sum += HashComparers.UlongCompare(Hash(_bytes, i), Hash(_copy, i));
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("OrderEqual")]
    [RunsOn(Runs.Net | Runs.Vector256)]
    public int VectorCompareEqual()
    {
        var sum = 0;
        for (var i = 0; i < Pairs; i++)
            sum += HashComparers.VectorCompare(Hash(_bytes, i), Hash(_copy, i));
        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Equality")]
    public int StructEquals()
    {
        var equal = 0;
        var hashes = _hashes;
        var copies = _hashCopies;
        for (var i = 0; i < Pairs; i++)
            equal += hashes[i].Equals(copies[i]) ? 1 : 0;
        return equal;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Equality")]
    public int SequenceEqual()
    {
        var equal = 0;
        for (var i = 0; i < Pairs; i++)
            equal += HashComparers.SequenceEquals(Hash(_bytes, i), Hash(_copy, i)) ? 1 : 0;
        return equal;
    }

    [Benchmark(OperationsPerInvoke = Pairs)]
    [BenchmarkCategory("Equality")]
    [RunsOn(Runs.Net | Runs.Vector256)]
    public int VectorEquals()
    {
        var equal = 0;
        for (var i = 0; i < Pairs; i++)
            equal += HashComparers.VectorEquals(Hash(_bytes, i), Hash(_copy, i)) ? 1 : 0;
        return equal;
    }

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("SortCheck")]
    public long SortCheckScanner() => SortChecks.Scanner(_list).Count;

    [Benchmark]
    [BenchmarkCategory("SortCheck")]
    public long SortCheckSequence() => SortChecks.Sequence(_list).Count;

    [Benchmark]
    [BenchmarkCategory("SortCheck")]
    public long SortCheckUlong() => SortChecks.Ulong(_list).Count;

    [Benchmark]
    [BenchmarkCategory("SortCheck")]
    [RunsOn(Runs.Net | Runs.Vector256)]
    public long SortCheckVector() => SortChecks.Vector(_list).Count;

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => MethodName(benchmarkCase).StartsWith("SortCheck", StringComparison.Ordinal)
            ? new BenchmarkVolume(data.ActiveCount * WhiteListFlatFileHash.Size, data.ActiveCount, 0)
            : default;

    private static ReadOnlySpan<byte> Hash(byte[] bytes, int index) => bytes.AsSpan(index * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size);
}
