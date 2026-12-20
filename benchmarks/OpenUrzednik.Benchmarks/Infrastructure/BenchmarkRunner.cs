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
    private static readonly Regex NewNet = new(@"^net(1[1-9]|[2-9]\d)\.0$", RegexOptions.CultureInvariant);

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

        IConfig config = DefaultConfig.Instance.WithArtifactsPath(DefaultArtifactsPath());
        foreach (var moniker in newRuntimes)
            config = config.AddJob(NewRuntimeJob(job, moniker));

        Console.WriteLine("Data set: " + (DataSet.TryOpenCurrent()?.Describe() ?? DataSet.CurrentName + " (not prepared: run prepare first)"));
        var summaries = BenchmarkSwitcher.FromAssembly(typeof(BenchmarkRunner).Assembly).Run(arguments, config);
        return summaries.Any(summary => summary.HasCriticalValidationErrors || summary.Reports.Any(report => !report.Success)) ? 1 : 0;
    }

    /// <summary>
    /// Splits the arguments: .NET 11 or later out of <c>--runtimes</c> (a <c>--runtimes</c> left empty goes too), and the
    /// <c>--job</c> preset kept for the jobs added for them.
    /// </summary>
    internal static (string[] Arguments, List<string> NewRuntimes, string Job) Translate(string[] args)
    {
        var arguments = new List<string>();
        var newRuntimes = new List<string>();
        var job = "default";
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if ((arg == "--job" || arg == "-j") && i + 1 < args.Length)
                job = args[i + 1].ToLowerInvariant();
            if (arg != "--runtimes" && arg != "-r")
            {
                arguments.Add(arg);
                continue;
            }

            var known = new List<string>();
            while (i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
            {
                var value = args[++i];
                if (NewNet.IsMatch(value.ToLowerInvariant()))
                    newRuntimes.Add(value.ToLowerInvariant());
                else
                    known.Add(value);
            }

            if (known.Count != 0)
            {
                arguments.Add(arg);
                arguments.AddRange(known);
            }
        }

        // Only .NET 11 or later requested: --job would also add a job for the host, so it goes (the added job carries the preset).
        if (newRuntimes.Count != 0 && !arguments.Contains("--runtimes") && !arguments.Contains("-r"))
        {
            for (var i = 0; i < arguments.Count; i++)
            {
                if ((arguments[i] == "--job" || arguments[i] == "-j") && i + 1 < arguments.Count)
                {
                    arguments.RemoveRange(i, 2);
                    i--;
                }
            }
        }

        return (arguments.ToArray(), newRuntimes, job);
    }

    private static Job NewRuntimeJob(string preset, string moniker)
    {
        var version = moniker.Substring(3);
        var name = ".NET " + version;
        var baseJob = preset switch
        {
            "dry" => Job.Dry,
            "short" or "shortrun" => Job.ShortRun,
            "medium" or "mediumrun" => Job.MediumRun,
            "long" or "longrun" => Job.LongRun,
            "verylong" or "verylongrun" => Job.VeryLongRun,
            _ => Job.Default,
        };
        var toolchain = new Toolchain(name, new CsProjGenerator(moniker, null!, null!, null!, true), new DotNetCliBuilder(moniker, null!, false), new DotNetCliExecutor(null!));
        return baseJob.WithRuntime(NewCoreRuntime(moniker, name)).WithToolchain(toolchain).WithId(name.Replace(" ", ""));
    }

    // CoreRuntime's constructor isn't public; RuntimeMoniker.Net10_0 only satisfies BenchmarkDotNet's own version checks.
    private static CoreRuntime NewCoreRuntime(string moniker, string name)
        => (CoreRuntime)Activator.CreateInstance(typeof(CoreRuntime), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [RuntimeMoniker.Net10_0, moniker, name], CultureInfo.InvariantCulture)!;

    private static string DefaultArtifactsPath()
    {
        var root = PathUtil.FindRepositoryRoot(AppContext.BaseDirectory) ?? PathUtil.FindRepositoryRoot(Directory.GetCurrentDirectory());
        return root is null ? Path.GetFullPath("BenchmarkDotNet.Artifacts") : PathUtil.Join(root, "artifacts", "benchmarks");
    }
}
