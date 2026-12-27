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
    // stores, archive format and retention policy, ADR-0027), or the library's own types implement them for apps to test with `is`
    // (the error codes). A new public interface is either marked or listed here.
    private static readonly Type[] Frozen =
    [
        typeof(IOpenUrzednikLogger), typeof(IOpenUrzednikTraceSource), typeof(IOpenUrzednikSpan), typeof(IOpenUrzednikSpanTiming),
        typeof(IOpenUrzednikMetrics), typeof(IOpenUrzednikMeasurement), typeof(IOpenUrzednikHistogramMeasurement),
        typeof(IWhiteListFlatFileStore), typeof(IWhiteListFlatFileArchiveStore), typeof(IWhiteListFlatFileArchiveFormat),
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
