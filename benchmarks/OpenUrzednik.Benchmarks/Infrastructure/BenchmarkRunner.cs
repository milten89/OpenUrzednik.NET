using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains;
using BenchmarkDotNet.Toolchains.CsProj;
using BenchmarkDotNet.Toolchains.DotNetCli;

using OpenUrzednik.Benchmarks.Data;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// <c>run [BenchmarkDotNet arguments]</c>: BenchmarkDotNet's switcher over every benchmark class (<c>--filter</c>, <c>--job</c>,
/// <c>--runtimes</c>, <c>--exporters</c>, …), with the artifacts in <c>artifacts/benchmarks</c> of the repository.
/// </summary>
/// <remarks>
/// BenchmarkDotNet 0.15.8, the latest stable version, doesn't know .NET 11 (its runtime list ends with net10.0, and a new moniker
/// fails its SDK check). So a <c>--runtimes</c> value of .NET 11 or later is taken out of the arguments and added as a job of its own:
/// the CLI toolchain built for that target framework, and a runtime that BenchmarkDotNet treats as .NET 10 for its own checks while
/// building and running the given target. Remove this once a stable BenchmarkDotNet lists net11.0 (0.16 previews do). That job takes
/// the <c>--job</c> preset only: <c>run</c> refuses the other job options (<c>--iterationCount</c>, <c>--envVars</c>, …) together with
/// such a runtime, and with only .NET 11 or later in <c>--runtimes</c> it drops <c>--job</c> so no job for the host is added.
/// </remarks>
internal static class BenchmarkRunner
{
    private static readonly Regex NewNet = new(@"^net(?<version>1[1-9]|[2-9]\d)\.0$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // BenchmarkDotNet options that shape a job. The job added for .NET 11 or later takes only the --job preset, so these are refused
    // when such a runtime is requested (they would silently apply to the other runtimes' jobs only).
    private static readonly HashSet<string> JobOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "-i", "--iterationCount", "-w", "--warmupCount", "-l", "--launchCount", "--invocationCount", "--unrollFactor", "--iterationTime",
        "--minIterationCount", "--maxIterationCount", "--minWarmupIterationCount", "--maxWarmupIterationCount", "--outliers", "--envVars",
        "--affinity", "--platform", "--strategy", "--runOncePerIteration", "--noForcedGCs", "--noOverheadRemoval", "--memoryRandomization",
        "--toolchain", "--cli", "--coreRun", "--clrVersion", "--monoPath", "--buildTimeout", "--arguments", "--packages",
    };

    internal static int Run(string[] args)
    {
        var (arguments, newRuntimes, job) = Translate(args);
        if (newRuntimes.Count != 0 && args.FirstOrDefault(arg => JobOptions.Contains(arg)) is { } refused)
        {
            Console.Error.WriteLine($"error: {refused} can't be combined with a .NET 11 or later runtime: the job for it takes only the --job preset "
                + "(dry, short, medium, long, verylong). Run the other runtimes and the .NET 11 runtime in separate commands, or drop the option.");
            return 2;
        }

        // One folder of write-stall logs per run command, which BenchmarkDotNet's child processes inherit (#548).
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Benchmarks.WriteStallBenchmarks.RunVariable)))
            Environment.SetEnvironmentVariable(Benchmarks.WriteStallBenchmarks.RunVariable, "run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));

        IConfig config = DefaultConfig.Instance.WithArtifactsPath(DefaultArtifactsPath());
        foreach (var moniker in newRuntimes)
            config = config.AddJob(NewRuntimeJob(job, moniker));

        var data = DataSet.TryOpenCurrent();
        Console.WriteLine("Data set: " + (data?.Describe() ?? DataSet.CurrentName + " (not prepared: run prepare first)"));

        // A killed run's library stores, and the work folders runs before #465 named after BenchmarkDotNet's generated classes.
        data?.DeleteLeftoverWorkFolders(DataSet.LibraryStoreFolderPrefix, "Runnable_");
        var summaries = BenchmarkSwitcher.FromAssembly(typeof(BenchmarkRunner).Assembly).Run(arguments, config);
        return summaries.Any(summary => summary.HasCriticalValidationErrors || summary.Reports.Any(report => !report.Success)) ? 1 : 0;
    }

    /// <summary>
    /// Applies <c>--cache</c> and <c>--data</c> to the environment, so BenchmarkDotNet's child processes inherit them, and returns the rest
    /// for BenchmarkDotNet.
    /// </summary>
    internal static string[] ApplyDataOptions(string[] args)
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

    /// <summary>
    /// Splits the arguments: .NET 11 or later out of <c>--runtimes</c> (a <c>--runtimes</c> left empty goes too), and the
    /// <c>--job</c> preset kept for the jobs added for them.
    /// </summary>
    internal static (string[] Arguments, List<string> NewRuntimes, string Job) Translate(string[] args)
    {
        var arguments = new List<string>();
        var newRuntimes = new List<string>();
        var job = "DEFAULT";
        var index = 0;
        while (index < args.Length)
        {
            var arg = args[index++];
            if (IsJobOption(arg) && index < args.Length)
                job = args[index].ToUpperInvariant();
            if (arg is not ("--runtimes" or "-r"))
            {
                arguments.Add(arg);
                continue;
            }

            var known = TakeRuntimes(args, ref index, newRuntimes);
            if (known.Count != 0)
            {
                arguments.Add(arg);
                arguments.AddRange(known);
            }
        }

        // Only .NET 11 or later requested: --job would also add a job for the host, so it goes (the added job carries the preset).
        if (newRuntimes.Count != 0 && !arguments.Contains("--runtimes") && !arguments.Contains("-r"))
            RemoveJobOptions(arguments);

        return (arguments.ToArray(), newRuntimes, job);
    }

    private static bool IsJobOption(string arg) => arg is "--job" or "-j";

    // The values after --runtimes: .NET 11 or later goes to newRuntimes (as net<N>.0), the rest comes back for BenchmarkDotNet.
    private static List<string> TakeRuntimes(string[] args, ref int index, List<string> newRuntimes)
    {
        var known = new List<string>();
        while (index < args.Length && !(args[index].Length != 0 && args[index][0] == '-'))
        {
            var value = args[index++];
            if (NewNet.Match(value) is { Success: true } match)
                newRuntimes.Add("net" + match.Groups["version"].Value + ".0");
            else
                known.Add(value);
        }

        return known;
    }

    private static void RemoveJobOptions(List<string> arguments)
    {
        var i = 0;
        while (i < arguments.Count)
        {
            if (IsJobOption(arguments[i]) && i + 1 < arguments.Count)
                arguments.RemoveRange(i, 2);
            else
                i++;
        }
    }

    private static Job NewRuntimeJob(string preset, string moniker)
    {
        var version = moniker.Substring(3);
        var name = ".NET " + version;
        var baseJob = preset switch
        {
            "DRY" => Job.Dry,
            "SHORT" or "SHORTRUN" => Job.ShortRun,
            "MEDIUM" or "MEDIUMRUN" => Job.MediumRun,
            "LONG" or "LONGRUN" => Job.LongRun,
            "VERYLONG" or "VERYLONGRUN" => Job.VeryLongRun,
            _ => Job.Default,
        };
#pragma warning disable MA0191 // BenchmarkDotNet reads a null path as "use the default" but its constructors aren't annotated that way; this is the same call its own toolchains make.
        var toolchain = new Toolchain(name, new CsProjGenerator(moniker, null!, null!, null!, true), new DotNetCliBuilder(moniker, null, false), new DotNetCliExecutor(null!));
#pragma warning restore MA0191
        return baseJob.WithRuntime(NewCoreRuntime(moniker, name)).WithToolchain(toolchain).WithId(".NET" + version);
    }

    // CoreRuntime's constructor isn't public; RuntimeMoniker.Net10_0 only satisfies BenchmarkDotNet's own version checks.
    private static CoreRuntime NewCoreRuntime(string moniker, string name)
        => Activator.CreateInstance(typeof(CoreRuntime), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [RuntimeMoniker.Net10_0, moniker, name], CultureInfo.InvariantCulture) as CoreRuntime
            ?? throw new InvalidOperationException("BenchmarkDotNet's CoreRuntime constructor changed.");

    private static string DefaultArtifactsPath()
    {
        var root = PathUtil.FindRepositoryRoot(AppContext.BaseDirectory) ?? PathUtil.FindRepositoryRoot(Directory.GetCurrentDirectory());
        return root is null ? Path.GetFullPath("BenchmarkDotNet.Artifacts") : Path.Join(root, "artifacts", "benchmarks");
    }
}
