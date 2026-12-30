using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.ThirdParty;

/// <summary>
/// The other side of the library comparison (#465): PolishOpenData.BialaLista.Offline on the data set's day, through BenchmarkDotNet's
/// switcher, as <c>run</c> of <c>OpenUrzednik.Benchmarks</c> (<c>--cache</c>, <c>--data</c> and BenchmarkDotNet's own arguments; the
/// results go to <c>artifacts/benchmarks</c> too). The data set and its <c>comparison.txt</c> come from that project's <c>prepare</c> and
/// <c>pairs</c> (benchmarks/README.md).
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            var arguments = args.Length != 0 && args[0] == "run" ? args.Skip(1).ToArray() : args;
            return BenchmarkRunner.Run(BenchmarkRunner.ApplyDataOptions(arguments));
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
}
