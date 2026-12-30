using OpenUrzednik.Benchmarks.Comparison;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.ThirdParty;

/// <summary>
/// The other side of the library comparison (#465): PolishOpenData.BialaLista.Offline on the data set's day. <c>run</c> (the default) is
/// BenchmarkDotNet's switcher, as in <c>OpenUrzednik.Benchmarks</c> (<c>--cache</c>, <c>--data</c> and BenchmarkDotNet's own arguments;
/// the results go to <c>artifacts/benchmarks</c> too); <c>memory [--out file]</c> measures the peak working set and the index's size
/// (<see cref="ComparisonMemory"/>). The data set and its <c>comparison.txt</c> come from that project's <c>prepare</c> and <c>pairs</c>
/// (benchmarks/README.md).
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            switch (args.Length == 0 ? "" : args[0])
            {
                case ComparisonMemory.Command:
                    var options = Options(args);
                    var outPath = options.Get("--out");
                    options.ThrowIfUnknown();
                    return ComparisonMemory.Run(OfflineLibrary.Name, ["Default"], outPath);
                case ComparisonMemory.ChildCommand:
                    return ComparisonMemory.RunChild(Options(args).Positional,
                        static (_, folder, payload, data) => OfflineLibrary.PrepareInto(folder, payload, data),
                        static (_, folder, data) => OfflineLibrary.CheckIn(folder, data));
                case "run":
                    return BenchmarkRunner.Run(BenchmarkRunner.ApplyDataOptions(args.Skip(1).ToArray()));
                default:
                    return BenchmarkRunner.Run(BenchmarkRunner.ApplyDataOptions(args));
            }
        }
        catch (UsageException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static CommandOptions Options(string[] args)
    {
        var options = CommandOptions.Parse(args.Skip(1).ToArray());
        DataSet.ApplyOptions(options);
        return options;
    }
}
