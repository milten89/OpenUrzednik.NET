using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Prepare;
using OpenUrzednik.Benchmarks.Scenarios;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks;

/// <summary>
/// The benchmarks of the flat file's storage and lookup (#362). One executable, four commands (benchmarks/README.md):
/// <c>prepare</c>, <c>verify</c>, <c>run</c> (the default: BenchmarkDotNet) and <c>scenario</c>.
/// </summary>
internal static class Program
{
    private const string Usage = """
        Usage (from benchmarks/: dotnet run -c Release --project OpenUrzednik.Benchmarks -f <tfm> -- <command>):
          prepare --synthetic [--seed N] [--scale 1.0]       build the synthetic day in the cache folder
          prepare --real [--date yyyy-MM-dd] [--refresh]     download the ministry's day and build it (default: today in Warsaw)
          verify [--alternatives|--integrity]                check every store and component (or only #464's or #505's prototypes) against the known answers
          run [BenchmarkDotNet arguments]                    run benchmarks: --filter *Lookup* --job short --runtimes net10.0 net472
          scenario end-to-end|readers|cold|profiles|checks|integrity|all   what BenchmarkDotNet can't measure (see benchmarks/README.md)
        Every command takes --cache <dir> (or OUN_BENCH_CACHE) and --data synthetic|real (or OUN_BENCH_DATA).
        """;

    private static readonly string[] Flags = ["--synthetic", "--real", "--refresh", "--drop-caches", "--prefault", "--uncached", "--alternatives", "--integrity", "--cold", "--damaged"];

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
                case Alternatives.Integrity.IntegrityScenario.ChildCommand:
                    return Alternatives.Integrity.IntegrityScenario.RunChild(Options(args));
                case "help":
                case "--help":
                case "-h":
                    Console.WriteLine(Usage);
                    return 0;
                case "run":
                    return BenchmarkRunner.Run(BenchmarkArguments(args.Skip(1).ToArray()));
                default:
                    // BenchmarkDotNet's own arguments without the command, and its child processes' (--anonymousPipes ...).
                    return BenchmarkRunner.Run(BenchmarkArguments(args));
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

    private static CommandOptions Options(string[] args)
    {
        var options = CommandOptions.Parse(args.Skip(1).ToArray(), Flags);
        DataSet.ApplyOptions(options);
        return options;
    }

    // --cache and --data apply to the environment, so BenchmarkDotNet's child processes inherit them; the rest goes to BenchmarkDotNet.
    private static string[] BenchmarkArguments(string[] args)
    {
        var rest = new List<string>();
        var index = 0;
        while (index < args.Length)
        {
            if ((args[index] == "--cache" || args[index] == "--data") && index + 1 < args.Length)
            {
                DataSet.ApplyOptions(CommandOptions.Parse([args[index], args[index + 1]]));
                index += 2;
                continue;
            }

            rest.Add(args[index++]);
        }

        return rest.ToArray();
    }
}
