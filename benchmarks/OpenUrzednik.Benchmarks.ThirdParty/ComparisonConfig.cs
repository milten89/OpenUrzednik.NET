using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;

namespace OpenUrzednik.Benchmarks.ThirdParty;

/// <summary>The 95th percentile next to the mean, as the package's side shows it (<c>FlatFileConfig</c>).</summary>
public sealed class ComparisonConfig : ManualConfig
{
    public ComparisonConfig() => AddColumn(StatisticColumn.P95);
}
