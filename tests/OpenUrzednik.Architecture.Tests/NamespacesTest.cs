using ArchUnitNET.Fluent;

using Shouldly;

using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0026: no public .Extensions, .Options or .Models namespaces in Core or the providers. Package names (OpenUrzednik.Extensions.Logging)
// and the namespace DI extension methods conventionally use (Microsoft.Extensions.DependencyInjection) are exempt.
public class NamespacesTest
{
    [Fact]
    public void PublicType_Always_HasNoMemberKindNamespaceSegment()
    {
        // Arrange
        // PublicSurface's types, not ArchUnitNET's ArePublic(), which counts a public nested type of an internal type as public.
        IArchRule rule = Types().That().Are(PublicSurface.Types())
            .And().DoNotResideInNamespace("OpenUrzednik.Extensions.Logging")
            .And().DoNotResideInNamespace("Microsoft.Extensions.DependencyInjection")
            .Should().NotResideInNamespaceMatching(@"\.(Extensions|Options|Models)(\.|$)")
            .Because("ADR-0026: no public .Extensions, .Options or .Models namespaces");

        // Act & Assert
        rule.ShouldHold();
    }

    // ADR-0026: every public type of a provider package lives in the provider's root namespace (the assembly name).
    // Providers are the packages that aren't Core, a telemetry or transport package or an integration package.
    private static readonly string[] NonProviderAssemblies =
    [
        "OpenUrzednik.Core",
        "OpenUrzednik.Diagnostics",
        "OpenUrzednik.Extensions.Logging",
        "OpenUrzednik.Transport.Http",
    ];

    // The integration packages of a provider (ADR-0027: the hosting package is one, as the DI package is), by the suffix of their name.
    private static readonly string[] IntegrationSuffixes = [".DependencyInjection", ".Hosting"];

    [Fact]
    public void PublicType_OfAProvider_ResidesInTheRootNamespace()
    {
        // Arrange
        var providers = SrcAssemblies.All
            .Select(assembly => assembly.GetName().Name!)
            .Where(name => !NonProviderAssemblies.Contains(name) && IntegrationProvider(name) is null)
            .ToList();

        // Act
        var misplaced = PublicSurface.Types()
            .Where(type => providers.Contains(type.Assembly.GetName().Name!))
            .Where(type => type.Namespace != type.Assembly.GetName().Name)
            .Select(type => type.FullName!)
            .ToList();

        // Assert
        providers.ShouldNotBeEmpty("a provider package is expected");
        misplaced.ShouldBeEmpty("ADR-0026: a provider's public types reside in its root namespace");
    }

    [Fact]
    public void PublicType_OfAnIntegrationPackage_ResidesInTheDependencyInjectionOrItsProvidersNamespace()
    {
        // Arrange
        var integrations = SrcAssemblies.All
            .Select(assembly => assembly.GetName().Name!)
            .Where(name => IntegrationProvider(name) is not null)
            .ToList();

        // Act
        var misplaced = PublicSurface.Types()
            .Where(type => integrations.Contains(type.Assembly.GetName().Name!))
            .Where(type => type.Namespace != "Microsoft.Extensions.DependencyInjection"
                           && type.Namespace != IntegrationProvider(type.Assembly.GetName().Name!))
            .Select(type => type.FullName!)
            .ToList();

        // Assert
        integrations.ShouldNotBeEmpty("an integration package is expected");
        misplaced.ShouldBeEmpty("ADR-0026/ADR-0027: an integration package's public types reside in Microsoft.Extensions.DependencyInjection (its "
                                + "registration methods) or its provider's root namespace (e.g. its options)");
    }

    // The provider's name of an integration package (its name without the suffix), or null for any other package.
    private static string? IntegrationProvider(string assemblyName)
    {
        foreach (var suffix in IntegrationSuffixes)
        {
            if (assemblyName.EndsWith(suffix, StringComparison.Ordinal))
                return assemblyName.Substring(0, assemblyName.Length - suffix.Length);
        }

        return null;
    }
}
