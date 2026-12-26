using System.Globalization;

using FsCheck;
using FsCheck.Fluent;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The setup of the package's FsCheck properties (testing.md). CI runs a property with a fixed seed and <see cref="FixedCases"/> cases, so
/// every run checks the same inputs. The weekly job (<c>mutation.yml</c>) sets <see cref="CasesVariable"/>: that many cases from a random
/// seed. <see cref="ReplayVariable"/> replays a failure: the "seed,gamma,size" of FsCheck's "Replay directly at failing step" line (a seed
/// and gamma alone don't: each case's size depends on the case count).
/// </summary>
internal static class PropertyChecks
{
    private const string CasesVariable = "OPEN_URZEDNIK_PROPERTY_CASES";
    private const string ReplayVariable = "OPEN_URZEDNIK_PROPERTY_REPLAY";
    private const int FixedCases = 30;
    private const ulong FixedSeed = 500;
    private const ulong FixedGamma = 0x9E3779B97F4A7C15;

    // Stryker.NET's Microsoft Testing Platform runner sets this variable for every test host it starts (5.2.0,
    // Stryker.TestRunner.MicrosoftTestPlatform/MicrosoftTestingPlatformRunner.cs, BuildEnvironmentVariables). The mutation shards rerun
    // each test that covers a mutant for that mutant (ADR-0028), so a property stays out of them: the fixed tests kill the mutants.
    private const string StrykerMutantFileVariable = "STRYKER_MUTANT_FILE";

    /// <summary>Skips the running test under Stryker.NET: the fixed tests kill the mutants, a property would only rerun for each of them.</summary>
    internal static void SkipUnderStryker()
        => Assert.SkipWhen(Environment.GetEnvironmentVariable(StrykerMutantFileVariable) is not null,
            "Under Stryker.NET: the fixed tests kill the mutants, the property would only rerun for each of them.");

    /// <summary>The configuration of a property: the fixed seed and cases, the weekly job's random seed and cases, or a replay.</summary>
    internal static Config CreateConfig()
    {
        var config = Config.QuickThrowOnFailure.WithQuietOnSuccess(true);
        var cases = Environment.GetEnvironmentVariable(CasesVariable);
        var replay = Environment.GetEnvironmentVariable(ReplayVariable);
        config = config.WithMaxTest(string.IsNullOrEmpty(cases) ? FixedCases : int.Parse(cases, CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(replay))
        {
            var parts = replay.Split(',').Select(part => ulong.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray();
            if (parts.Length != 3)
                throw new InvalidOperationException(ReplayVariable + " takes the seed, gamma and size of FsCheck's \"Replay directly at failing step\" line.");
            return config.WithReplay(parts[0], parts[1], checked((int)parts[2]));
        }

        return string.IsNullOrEmpty(cases) ? config.WithReplay(FixedSeed, FixedGamma) : config.WithNoReplay();
    }
}
