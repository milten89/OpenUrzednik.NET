using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// The base of the benchmark classes: the prepared data set (<c>OUN_BENCH_DATA</c>, <c>OUN_BENCH_CACHE</c>) and a work folder of the
/// class next to it, emptied at the start and the end.
/// </summary>
public abstract class DataBenchmark
{
    private DataSet? _data;
    private string? _work;
    private int _sequence;

    private protected DataSet Data => _data ?? throw new InvalidOperationException("The global setup didn't open the data set.");

    private protected string Work => _work ?? throw new InvalidOperationException("The global setup didn't open the data set.");

    /// <summary>A parameter of a case, for the static <c>Volume</c> methods the summary's columns call.</summary>
    private protected static T Parameter<T>(BenchmarkCase benchmarkCase, string name) => (T)benchmarkCase.Parameters[name];

    private protected static string MethodName(BenchmarkCase benchmarkCase) => benchmarkCase.Descriptor.WorkloadMethod.Name;

    /// <summary>Opens the data set and the class's work folder.</summary>
    private protected void OpenData()
    {
        _data = DataSet.OpenCurrent();
        _work = _data.PrepareWorkDirectory(ClassName());
    }

    private protected void CloseData()
    {
        if (_work is not null)
            PathUtil.EmptyDirectory(_work);
    }

    /// <summary>Deletes the folders an earlier run left in the class's work folder (one stopped in the middle of an iteration).</summary>
    private protected void DeleteWorkFolders()
    {
        foreach (var directory in Directory.GetDirectories(Work))
            Directory.Delete(directory, recursive: true);
    }

    /// <summary>
    /// The benchmark class's name. BenchmarkDotNet runs a generated class (<c>Runnable_N</c>, in its own assembly) that derives from
    /// it, so the work folder would otherwise get a new name per case and an interrupted run would strand its files there (#548).
    /// </summary>
    private protected string ClassName()
    {
        var type = GetType();
        while (type.Assembly != typeof(DataBenchmark).Assembly && type.BaseType is { } baseType)
            type = baseType;
        return type.Name;
    }

    /// <summary>A file name in the work folder not used yet in this process.</summary>
    private protected string NextWorkFile(string extension) => Path.Join(Work, "f" + (++_sequence).ToString(System.Globalization.CultureInfo.InvariantCulture) + extension);
}
