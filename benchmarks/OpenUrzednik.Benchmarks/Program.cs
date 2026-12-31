using OpenUrzednik.Benchmarks.Comparison;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Prepare;
using OpenUrzednik.Benchmarks.Scenarios;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks;

/// <summary>
/// The benchmarks of the flat file's storage and lookup (#362). One executable, six commands (benchmarks/README.md):
/// <c>prepare</c>, <c>verify</c>, <c>pairs</c> and <c>memory</c> (#465), <c>run</c> (the default: BenchmarkDotNet) and <c>scenario</c>.
/// </summary>
internal static class Program
{
    private const string Usage = """
        Usage (from benchmarks/: dotnet run -c Release --project OpenUrzednik.Benchmarks -f <tfm> -- <command>):
          prepare --synthetic [--seed N] [--scale 1.0]       build the synthetic day in the cache folder
          prepare --real [--date yyyy-MM-dd] [--refresh]     download the ministry's day and build it (default: today in Warsaw)
          verify [--alternatives]                            check every store and component (or only the prototypes of #464 and #505) against the known answers
          pairs [--candidates <file>]                        pick the library comparison's check pairs from the day (#465; OUN_BENCH_CHECK_PAIRS)
          memory [--profile all|memory|balanced|speed] [--out <file>]   the comparison's peak working set and store size (#465)
          run [BenchmarkDotNet arguments]                    run benchmarks: --filter *Lookup* --job short --runtimes net10.0 net472
          scenario end-to-end|readers|cold|profiles|checks|all   what BenchmarkDotNet can't measure (see benchmarks/README.md)
        Every command takes --cache <dir> (or OUN_BENCH_CACHE) and --data synthetic|real (or OUN_BENCH_DATA).
        """;

    private static readonly string[] Flags = ["--synthetic", "--real", "--refresh", "--drop-caches", "--prefault", "--uncached", "--alternatives"];

    private static async Task<int> Main(string[] args)
    {
        try
        {
            var command = args.Length == 0 ? "help" : args[0];
            switch (command)
            {
                case "prepare":
                    return await PrepareCommand.RunAsync(Options(args)).ConfigureAwait(false);
                case "verify":
                    return await Verifier.RunAsync(Options(args)).ConfigureAwait(false);
                case "scenario":
                    return await ScenarioCommand.RunAsync(Options(args)).ConfigureAwait(false);
                case ScenarioCommand.ReaderCommand:
                    return ReaderProcess.Run(Options(args));
                case Alternatives.Profiles.ProfilesScenario.ChildCommand:
                    return await Alternatives.Profiles.ProfilesScenario.RunChildAsync(Options(args)).ConfigureAwait(false);
                case Alternatives.Checks.ChecksScenario.ChildCommand:
                    return Alternatives.Checks.ChecksScenario.RunChild(Options(args));
                case "help":
                case "--help":
                case "-h":
                    Console.WriteLine(Usage);
                    return 0;
                case "pairs":
                    return await PairsCommand.RunAsync(Options(args)).ConfigureAwait(false);
                case ComparisonMemory.Command:
                    return Memory(Options(args));
                case ComparisonMemory.ChildCommand:
                    return ComparisonMemory.RunChild(Options(args).Positional, PackageSide.PrepareInto, PackageSide.CheckIn);
                case "run":
                    return RunBenchmarks(args.Skip(1).ToArray());
                default:
                    // BenchmarkDotNet's own arguments without the command, and its child processes' (--anonymousPipes ...).
                    return RunBenchmarks(args);
            }
        }
        catch (UsageException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            await Console.Error.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }
        catch (InvalidOperationException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 1;
        }
    }

    // BenchmarkDotNet's run. Here, not in BenchmarkRunner, which OpenUrzednik.Benchmarks.ThirdParty shares without the write-stall
    // benchmark: one folder of write-stall logs per run command, which BenchmarkDotNet's child processes inherit (#548).
    private static int RunBenchmarks(string[] args)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Benchmarks.WriteStallBenchmarks.RunVariable)))
        {
            Environment.SetEnvironmentVariable(Benchmarks.WriteStallBenchmarks.RunVariable,
                "run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        }

        return BenchmarkRunner.Run(BenchmarkRunner.ApplyDataOptions(args));
    }

    // memory [--profile all|memory|balanced|speed] [--out <file>]: the comparison's memory and disk table for the package's profiles.
    private static int Memory(CommandOptions options)
    {
        var profile = options.Get("--profile", "all");
        var outPath = options.Get("--out");
        options.ThrowIfUnknown();
        var variants = PackageSide.Profiles.Select(static p => p.ToString())
            .Where(name => profile == "all" || string.Equals(name, profile, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variants.Length == 0)
            throw new UsageException($"--profile is all, memory, balanced or speed, not '{profile}'.");
        return ComparisonMemory.Run("OpenUrzednik.MF.WhiteList.FlatFile", variants, outPath);
    }

    private static CommandOptions Options(string[] args)
    {
        var options = CommandOptions.Parse(args.Skip(1).ToArray(), Flags);
        DataSet.ApplyOptions(options);
        return options;
    }
}
