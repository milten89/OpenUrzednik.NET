using System.Globalization;

using FsCheck;
using FsCheck.Fluent;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The FsCheck settings of the property tests (#500, #477, testing.md). CI and local runs use a fixed seed and the test's own number of
/// cases, so every run checks the same inputs. The weekly job (mutation.yml) sets <see cref="CasesVariable"/>: that many cases from a
/// random seed. <see cref="ReplayVariable"/> replays a failure: the "seed,gamma,size" of FsCheck's "Replay directly at failing step"
/// line (a seed and gamma alone don't: each case's size depends on the case count).
/// </summary>
internal static class PropertyChecks
{
    internal const string CasesVariable = "OPEN_URZEDNIK_PROPERTY_CASES";
    internal const string ReplayVariable = "OPEN_URZEDNIK_PROPERTY_REPLAY";

    // Stryker.NET's Microsoft Testing Platform runner sets this variable for every test host it starts (5.2.0,
    // Stryker.TestRunner.MicrosoftTestPlatform/MicrosoftTestingPlatformRunner.cs, BuildEnvironmentVariables). The mutation shards rerun
    // each test that covers a mutant for that mutant (ADR-0028), so the properties stay out of them: the fixed tests kill the mutants.
    private const string StrykerMutantFileVariable = "STRYKER_MUTANT_FILE";

    private const ulong FixedGamma = 0x9E3779B97F4A7C15;

    /// <summary>The reason a property is skipped under Stryker.NET.</summary>
    internal const string SkippedUnderStryker = "Under Stryker.NET: the fixed tests kill the mutants, the property would only rerun for each of them.";

    /// <summary>The reason an exhaustive comparison (every truncation, every changed byte, every pass size) is skipped under Stryker.NET.</summary>
    internal const string ExhaustiveSkippedUnderStryker =
        "Under Stryker.NET: the fixed cases kill the mutants, the exhaustive comparison would only rerun for each of them (ADR-0028's time budget).";

    /// <summary>Whether Stryker.NET runs the tests.</summary>
    internal static bool UnderStryker => Environment.GetEnvironmentVariable(StrykerMutantFileVariable) is not null;

    /// <summary>The settings: <paramref name="fixedCases"/> cases from <paramref name="fixedSeed"/>, unless the variables say otherwise.</summary>
    internal static Config Create(int fixedCases, ulong fixedSeed)
    {
        var config = Config.QuickThrowOnFailure.WithQuietOnSuccess(true);
        var cases = Environment.GetEnvironmentVariable(CasesVariable);
        var replay = Environment.GetEnvironmentVariable(ReplayVariable);
        config = config.WithMaxTest(string.IsNullOrEmpty(cases) ? fixedCases : int.Parse(cases, CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(replay))
        {
            var parts = replay.Split(',').Select(part => ulong.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray();
            if (parts.Length != 3)
                throw new InvalidOperationException(ReplayVariable + " takes the seed, gamma and size of FsCheck's \"Replay directly at failing step\" line.");
            return config.WithReplay(parts[0], parts[1], checked((int)parts[2]));
        }

        return string.IsNullOrEmpty(cases) ? config.WithReplay(fixedSeed, FixedGamma) : config.WithNoReplay();
    }
}
