using System.Reflection;
using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0025 and .claude/rules/testing.md: a client method that takes a personal identifier has a test that proves it doesn't leak. A
// client is a public class of the packages named *Client or *Verifier (the flat file's local checks, ADR-0027; static extension classes
// aren't: they only forward to one); a method takes an identifier when a parameter is named nip, regon, krs, pesel or bankAccount
// (with s, Number or Numbers). Each such method name
// needs a test in the unit-test class <Client>Test whose name starts with <Method>_ and whose body calls ShouldNotLeak (TestCommon).
// Overloads share their name's tests: without a compilation a call can't be matched to an overload reliably (GetVatStatusByNipAsync(nip,
// token) and (nip, date) take two arguments each), and test names don't carry an <Overload> part for every overload.
public class LeakTestsTest
{
    private static readonly Regex IdentifierParameter = new("^(nip|regon|krs|pesel|bankAccount)(s|Number|Numbers)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsClientOrVerifier(Type type)
        => IsPublicInstanceClass(type) && (type.Name.EndsWith("Client", StringComparison.Ordinal) || type.Name.EndsWith("Verifier", StringComparison.Ordinal));

    private static bool IsPublicInstanceClass(Type type) => type.IsPublic && type.IsClass && !(type.IsAbstract && type.IsSealed);

    [Fact]
    public void IdentifierMethod_Always_HasALeakTest()
    {
        // Arrange
        var methods = SrcAssemblies.All.SelectMany(assembly => assembly.GetTypes())
            .Where(IsClientOrVerifier)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.GetParameters().Any(parameter => parameter.Name is { } name && IdentifierParameter.IsMatch(name)))
                .Select(method => (client: type.Name, method: method.Name)))
            .Distinct()
            .ToList();

        // Act
        var violations = methods
            .Where(found => !TestSources.Methods.Any(test => test.Kind == TestKind.Unit && test.ClassName == found.client + "Test"
                && test.Name.StartsWith(found.method + "_", StringComparison.Ordinal) && CallsShouldNotLeak(test)))
            .Select(found => $"{found.client}.{found.method}: no {found.client}Test.{found.method}_… test that calls ShouldNotLeak")
            .ToList();

        // Assert
        methods.ShouldNotBeEmpty("no client method that takes a personal identifier found: the detection broke");
        violations.ShouldBeEmpty("prove the method doesn't leak the identifier: result.ShouldNotLeak(telemetry, identifier) with a RecordingTelemetry");
    }

    private static bool CallsShouldNotLeak(TestMethod test)
        => test.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation => invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText == "ShouldNotLeak",
            SimpleNameSyntax name => name.Identifier.ValueText == "ShouldNotLeak",
            _ => false,
        });
}
