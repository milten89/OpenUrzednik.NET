using System.Globalization;
using System.Reflection;

using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Data;

namespace OpenUrzednik.Benchmarks.Columns;

/// <summary>What one operation of a benchmark case processes and what it keeps on disk, from the data set.</summary>
internal readonly struct BenchmarkVolume(long bytes, long hashes, long sizeOnDisk)
{
    /// <summary>Bytes read or written per operation (0: not a throughput benchmark).</summary>
    internal long Bytes { get; } = bytes;

    /// <summary>Hashes processed per operation (0: none).</summary>
    internal long Hashes { get; } = hashes;

    /// <summary>The size of the store or file the case is about (0: none).</summary>
    internal long SizeOnDisk { get; } = sizeOnDisk;
}

/// <summary>
/// The I/O columns of the summary: throughput (MB/s, millions of hashes/s) from the case's volume and BenchmarkDotNet's mean, and the
/// size on disk. A benchmark class gives its volume with a static <c>Volume(DataSet)</c> method (or <c>Volume(DataSet, BenchmarkCase)</c>, when the volume depends on the case); the host process reads
/// the same prepared data set the benchmarks ran on (<c>OUN_BENCH_DATA</c>, <c>OUN_BENCH_CACHE</c>).
/// </summary>
internal sealed class VolumeColumn(VolumeColumn.Kind kind) : IColumn
{
    private static readonly Lazy<DataSet?> Data = new(DataSet.TryOpenCurrent);

    internal enum Kind
    {
        Throughput,
        HashRate,
        Size,
    }

    public string Id => nameof(VolumeColumn) + "." + kind;

    public string ColumnName => kind switch
    {
        Kind.Throughput => "MB/s",
        Kind.HashRate => "Mhash/s",
        _ => "Size MB",
    };

    public bool AlwaysShow => true;

    public ColumnCategory Category => ColumnCategory.Custom;

    public int PriorityInCategory => (int)kind;

    public bool IsNumeric => true;

    public UnitType UnitType => UnitType.Dimensionless;

    public string Legend => kind switch
    {
        Kind.Throughput => "Megabytes (10^6 bytes) processed per second, from the data set's sizes and the mean",
        Kind.HashRate => "Millions of hashes processed per second, from the data set's counts and the mean",
        _ => "Size on disk (or in managed memory) of the store or file, in megabytes (10^6 bytes)",
    };

    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;

    public bool IsAvailable(Summary summary) => summary.BenchmarksCases.Any(benchmarkCase => Value(VolumeOf(benchmarkCase)) > 0);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) => GetValue(summary, benchmarkCase, SummaryStyle.Default);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
    {
        var volume = VolumeOf(benchmarkCase);
        if (Data.Value is null)
            return "?";
        if (kind == Kind.Size)
            return volume.SizeOnDisk > 0 ? (volume.SizeOnDisk / 1e6).ToString("N1", CultureInfo.InvariantCulture) : "-";

        var amount = Value(volume);
        var mean = summary[benchmarkCase]?.ResultStatistics?.Mean;
        if (amount <= 0 || mean is null or <= 0)
            return "-";

        // Per second: amount / (mean ns * 1e-9); in millions: / 1e6.
        var perSecond = amount / (mean.Value * 1e-9) / 1e6;
        return perSecond.ToString(perSecond >= 100 ? "N0" : "N2", CultureInfo.InvariantCulture);
    }

    public override string ToString() => ColumnName;

    private static BenchmarkVolume VolumeOf(BenchmarkCase benchmarkCase)
    {
        var data = Data.Value;
        if (data is null)
            return default;
        var type = benchmarkCase.Descriptor.Type;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var method = type.GetMethod("Volume", flags, null, [typeof(DataSet), typeof(BenchmarkCase)], null);
        if (method is not null)
            return (BenchmarkVolume)method.Invoke(null, [data, benchmarkCase])!;
        method = type.GetMethod("Volume", flags, null, [typeof(DataSet)], null);
        return method is null ? default : (BenchmarkVolume)method.Invoke(null, [data])!;
    }

    private long Value(BenchmarkVolume volume) => kind switch
    {
        Kind.Throughput => volume.Bytes,
        Kind.HashRate => volume.Hashes,
        _ => volume.SizeOnDisk,
    };
}

/// <summary>
/// The configuration every I/O benchmark class uses: the volume columns, the median and the 95th percentile next to the mean, and a
/// filter that drops the cases this machine can't run (Brotli on .NET Framework, anything that needs the <c>.7z</c> when the data set
/// has none, the write-stall modes the JSON decoder can't take), so a run without them still exits 0. It also drops
/// <c>WriteStallBenchmarks</c> unless <c>OUN_BENCH_STALLS=1</c> is set: the diagnosis writes hundreds of GB, so <c>--filter '*'</c>
/// leaves it out.
/// </summary>
/// <remarks>
/// The median is always shown (BenchmarkDotNet adds it on its own only to some tables): the cases that write the day file stalled for
/// seconds in some iterations in the run of 27.12.2026 (#546, #548), which moves the mean and leaves the median.
/// </remarks>
public sealed class FlatFileConfig : ManualConfig
{
    public FlatFileConfig()
    {
        AddColumn(new VolumeColumn(VolumeColumn.Kind.Throughput), new VolumeColumn(VolumeColumn.Kind.HashRate), new VolumeColumn(VolumeColumn.Kind.Size));
        AddColumn(StatisticColumn.Median, StatisticColumn.P95);
        AddFilter(new SimpleFilter(IsRunnable));
    }

    private static bool IsRunnable(BenchmarkCase benchmarkCase)
    {
        // The alternatives of #464 that need another runtime or other hardware.
        if (!Alternatives.RunsOnAttribute.IsRunnable(benchmarkCase))
            return false;

        var type = benchmarkCase.Descriptor.Type;
        if (type == typeof(ColdFormatBenchmarks))
        {
            var format = (ColdFormat)benchmarkCase.Parameters[nameof(ColdFormatBenchmarks.Format)];
            if (format == ColdFormat.Brotli && IsFramework(benchmarkCase))
                return false;
            return format != ColdFormat.SevenZip || HasArchive();
        }

        if (type == typeof(RepairBenchmarks))
            return (RepairFormat)benchmarkCase.Parameters[nameof(RepairBenchmarks.Format)] != RepairFormat.SevenZip || HasArchive();

        if (type == typeof(WriteStallBenchmarks))
        {
            return WriteStallBenchmarks.IsOptedIn() && WriteStallBenchmarks.IsRunnable((StallSource)benchmarkCase.Parameters[nameof(WriteStallBenchmarks.Source)],
                (StallMode)benchmarkCase.Parameters[nameof(WriteStallBenchmarks.Mode)]);
        }

        if (type == typeof(SevenZipBenchmarks) || type == typeof(SevenZipTuningBenchmarks) || type == typeof(PipelinedRefreshBenchmarks)
            || type == typeof(Comparison.PrepareComparisonBenchmarks))
            return HasArchive();
        if (type == typeof(ChecksumBenchmarks))
            return (ChecksumInput)benchmarkCase.Parameters[nameof(ChecksumBenchmarks.Input)] != ChecksumInput.Archive || HasArchive();
        return true;
    }

    // A data set that isn't prepared keeps every case: their global setup says so.
    private static bool HasArchive() => DataSet.TryOpenCurrent()?.HasArchive ?? true;

    // The job's runtime, or the host's when the job names none (the host builds for net472 or .NET only).
    private static bool IsFramework(BenchmarkCase benchmarkCase)
    {
        var runtime = benchmarkCase.Job.Environment.Runtime;
        if (runtime is not null)
            return runtime is ClrRuntime;
#if NET
        return false;
#else
        return true;
#endif
    }
}
