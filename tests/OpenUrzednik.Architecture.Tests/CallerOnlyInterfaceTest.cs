using System.Text.RegularExpressions;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0029: a public interface is either caller-only, marked [CallerOnlyInterface] (a minor version may add members to it, and
// package_guard.py accepts its CP0006 suppressions), or frozen. Every client interface is caller-only. The attribute is internal
// shared source compiled into each package (src/Compatibility), so it is found by its full name.
public class CallerOnlyInterfaceTest
{
    private const string AttributeName = "OpenUrzednik.CallerOnlyInterfaceAttribute";

    // The public interfaces that are frozen: the library calls them and apps implement them (telemetry, ADR-0025; the flat-file
    // stores, the hot store's two optional interfaces, archive format and retention policy, ADR-0027), or the library's own types
    // implement them for apps to test with `is` (the error codes). A new public interface is either marked or listed here.
    private static readonly Type[] Frozen =
    [
        typeof(IOpenUrzednikLogger), typeof(IOpenUrzednikTraceSource), typeof(IOpenUrzednikSpan), typeof(IOpenUrzednikSpanTiming),
        typeof(IOpenUrzednikMetrics), typeof(IOpenUrzednikMeasurement), typeof(IOpenUrzednikHistogramMeasurement),
        typeof(IWhiteListFlatFileStore), typeof(IWhiteListFlatFileArchiveStore), typeof(IWhiteListFlatFileArchiveFormat),
        typeof(IWhiteListFlatFileDamageSource), typeof(IWhiteListFlatFileReplaceableStore),
        typeof(IWhiteListFlatFileRetentionPolicy), typeof(IWhiteListErrorCode), typeof(IOpenUrzednikHttpStatusCode),
    ];

    [Fact]
    public void PublicInterface_Always_IsEitherCallerOnlyOrFrozen()
    {
        // Arrange
        var interfaces = PublicSurface.Types().Where(type => type.IsInterface);

        // Act
        var offenders = Offenders(interfaces, Frozen);

        // Assert
        offenders.ShouldBeEmpty("ADR-0029: mark a caller-only interface [CallerOnlyInterface], list a frozen one in Frozen, never both");
    }

    [Fact]
    public void ClientInterface_Always_IsCallerOnly()
    {
        // Act
        var unmarked = PublicSurface.Types()
            .Where(type => type.IsInterface && type.Name.StartsWith('I') && type.Name.EndsWith("Client", StringComparison.Ordinal))
            .Where(type => !IsMarked(type))
            .Select(type => type.FullName)
            .ToList();

        // Assert
        unmarked.ShouldBeEmpty("ADR-0029: a client interface is caller-only and carries [CallerOnlyInterface]");
    }

    [Fact]
    public void Frozen_Always_ListsOnlyPublicInterfacesOfThePackages()
    {
        // Act
        var stale = Frozen
            .Where(type => !type.IsInterface || !type.IsPublic || !SrcAssemblies.All.Contains(type.Assembly))
            .Select(type => type.FullName)
            .ToList();

        // Assert
        stale.ShouldBeEmpty("a listed interface was removed, moved or made internal: update the list");
    }

    // ADR-0029 names the caller-only interfaces that aren't client interfaces in the bullet that defines the term; the list drifts
    // when an interface gains the mark (#556: the flat file's refresher) and the ADR isn't corrected.
    [Fact]
    public void AdrList_Always_MatchesTheMarkedInterfaces()
    {
        // Arrange
        var interfaces = PublicSurface.Types().Where(type => type.IsInterface).ToList();
        var marked = interfaces.Where(IsMarked).Select(type => type.Name).ToList();
        var named = AdrNames(RepositoryFiles.Read("docs/adr/0029-compatibility-policy-with-marked-caller-only-interfaces.md"));

        // Act
        var violations = AdrMismatches(marked, named, interfaces.Select(type => type.Name).ToList());

        // Assert
        named.ShouldNotBeEmpty("no interface name found in ADR-0029's caller-only bullet: the detection broke");
        violations.ShouldBeEmpty("ADR-0029's bullet \"A caller-only interface is one that ...\" names the caller-only interfaces that aren't `I...Client`: "
            + "correct the ADR (a dated line under `Corrections before release`) or fix the [CallerOnlyInterface] mark");
    }

    [Fact]
    public void AdrMismatches_Always_FlagAMarkedInterfaceTheAdrOmitsAndANamedOneWithoutTheMark()
    {
        // Act
        var violations = AdrMismatches(
            ["IFooClient", "IVerifier", "IRefresher"],
            ["IFooClient", "IVerifier", "IStore", "IGone"],
            ["IFooClient", "IVerifier", "IRefresher", "IStore"]);

        // Assert
        violations.ShouldBe(
        [
            "IRefresher: marked [CallerOnlyInterface], but ADR-0029 doesn't name it",
            "IStore: named in ADR-0029 as caller-only, but not marked [CallerOnlyInterface]",
            "IGone: named in ADR-0029 as caller-only, but not a public interface of the packages",
        ]);
    }

    private static List<string> AdrNames(string adr)
    {
        var bullet = adr.Split('\n').First(line => line.StartsWith("* A caller-only interface is one that", StringComparison.Ordinal));
        var definition = bullet.Substring(0, bullet.IndexOf(" It carries", StringComparison.Ordinal));
        return Regex.Matches(definition, @"`(?<name>I[A-Za-z0-9]+)`", RegexOptions.CultureInvariant, RegexTimeouts.Default)
            .Cast<Match>()
            .Select(match => match.Groups["name"].Value)
            .ToList();
    }

    private static List<string> AdrMismatches(IReadOnlyCollection<string> marked, IReadOnlyCollection<string> named, IReadOnlyCollection<string> existing)
    {
        var violations = marked
            .Where(name => !name.EndsWith("Client", StringComparison.Ordinal) && !named.Contains(name))
            .Select(name => name + ": marked [CallerOnlyInterface], but ADR-0029 doesn't name it")
            .ToList();
        violations.AddRange(named
            .Where(name => existing.Contains(name) && !marked.Contains(name))
            .Select(name => name + ": named in ADR-0029 as caller-only, but not marked [CallerOnlyInterface]"));
        violations.AddRange(named
            .Where(name => !existing.Contains(name))
            .Select(name => name + ": named in ADR-0029 as caller-only, but not a public interface of the packages"));
        return violations;
    }

    [Fact]
    public void Offenders_Always_FlagAFrozenInterfaceWithTheMarkAndAnInterfaceWithNeither()
    {
        // Arrange
        Type[] interfaces = [typeof(IMarkedClient), typeof(IStoreLike), typeof(IMarkedStoreLike), typeof(IUndecided)];

        // Act
        var offenders = Offenders(interfaces, [typeof(IStoreLike), typeof(IMarkedStoreLike)]);

        // Assert
        offenders.ShouldBe(
        [
            typeof(IMarkedStoreLike).FullName + ": frozen, but marked [CallerOnlyInterface]",
            typeof(IUndecided).FullName + ": neither marked [CallerOnlyInterface] nor listed as frozen",
        ]);
    }

    private static List<string> Offenders(IEnumerable<Type> interfaces, IReadOnlyCollection<Type> frozen)
        => interfaces
            .Select(type => (type, marked: IsMarked(type), listed: frozen.Contains(type)))
            .Where(entry => entry.marked == entry.listed)
            .Select(entry => entry.type.FullName + (entry.marked
                ? ": frozen, but marked [CallerOnlyInterface]"
                : ": neither marked [CallerOnlyInterface] nor listed as frozen"))
            .ToList();

    private static bool IsMarked(Type type) => type.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == AttributeName);

    [CallerOnlyInterface]
    internal interface IMarkedClient;

    internal interface IStoreLike;

    [CallerOnlyInterface]
    internal interface IMarkedStoreLike;

    internal interface IUndecided;
}
