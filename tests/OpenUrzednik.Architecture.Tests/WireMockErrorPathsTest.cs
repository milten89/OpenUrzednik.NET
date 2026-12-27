using System.Text.RegularExpressions;

using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.MF.WhiteList.FlatFile;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0031's Confirmation and .claude/rules/testing.md: every client has a WireMock test of each error path. A client is a public class
// of the packages named *Client; its WireMock tests are the tests of the class <Client>WireMockTest in
// tests/OpenUrzednik.IntegrationTests/**/WireMock/ (all its partial files), found by the integration-test naming standard
// <Method>[_<Overload>]_<Response>_<Result>: the <Response> part names the path. Whether a 400 test checks the server's message stays
// with the reviewer.
public class WireMockErrorPathsTest
{
    // The error paths, by the <Response> parts that test them.
    private static readonly (string Path, Func<IReadOnlyCollection<string>, bool> IsTested)[] ErrorPaths =
    [
        ("400 (Returns400…)", responses => responses.Any(r => r.StartsWith("Returns400", StringComparison.Ordinal))),
        ("401 and 403 (Returns401Or403, or Returns401… and Returns403…)", responses => responses.Contains("Returns401Or403")
            || (responses.Any(r => r.StartsWith("Returns401", StringComparison.Ordinal)) && responses.Any(r => r.StartsWith("Returns403", StringComparison.Ordinal)))),
        ("404 (Returns404…)", responses => responses.Any(r => r.StartsWith("Returns404", StringComparison.Ordinal))),
        ("429 with Retry-After (Returns429WithRetryAfter…)", responses => responses.Any(r => r.StartsWith("Returns429WithRetryAfter", StringComparison.Ordinal))),
        ("5xx (Returns5xx or Returns5<nn>…)", responses => responses.Any(r => Regex.IsMatch(r, @"^Returns5(xx|\d\d)"))),
        ("malformed JSON (Returns200WithMalformedJson)", responses => responses.Contains("Returns200WithMalformedJson")),
        ("a timeout (Timeout)", responses => responses.Contains("Timeout")),
        ("a connection failure (ConnectionFails)", responses => responses.Contains("ConnectionFails")),
    ];

    // Clients with no empty answer to test: none of their endpoints returns an array, so no 200 can mean "no data". Add one only for
    // such a client, with the reason.
    private static readonly Dictionary<Type, string> NoEmptyAnswer = new()
    {
        [typeof(WhiteListFlatFileDownloadClient)] = "one archive per answer (ADR-0027)",
        [typeof(WhiteListStatusClient)] = "one object per answer (ADR-0023)",
    };

    private static readonly Lazy<IReadOnlyList<Type>> Clients = new(() => SrcAssemblies.All.SelectMany(assembly => assembly.GetTypes())
        .Where(type => type.IsPublic && type.IsClass && !type.IsAbstract && type.Name.EndsWith("Client", StringComparison.Ordinal))
        .ToList());

    [Fact]
    public void Client_Always_HasAWireMockTestOfEveryErrorPath()
    {
        // Arrange
        var clients = Clients.Value;

        // Act
        var violations = clients.SelectMany(client =>
            {
                var tests = WireMockTests(client);
                if (tests.Count == 0)
                    return [$"{client.Name}: no {client.Name}WireMockTest under {TestSources.IntegrationTestsFolder}**/WireMock/"];
                var responses = tests.Select(Response).OfType<string>().ToHashSet(StringComparer.Ordinal);
                return ErrorPaths.Where(path => !path.IsTested(responses)).Select(path => $"{client.Name}: no WireMock test of {path.Path}");
            })
            .ToList();

        // Assert
        clients.ShouldNotBeEmpty("no public *Client class found: the detection broke");
        violations.ShouldBeEmpty("add the WireMock test of each error path to <Client>WireMockTest, named <Method>[_<Overload>]_<Response>_<Result>");
    }

    [Fact]
    public void Client_WithArrayAnswers_HasAWireMockEmptyAnswerTest()
    {
        // Arrange
        var clients = Clients.Value.Where(client => !NoEmptyAnswer.ContainsKey(client)).ToList();

        // Act
        var violations = clients
            .Where(client => !WireMockTests(client).Any(test => Response(test) is { } response
                && Regex.IsMatch(response, "^Returns200With(Empty|No)") && test.Name.Split('_').Last().StartsWith("ReturnsNotFound", StringComparison.Ordinal)))
            .Select(client => $"{client.Name}: no <Method>_Returns200WithEmpty…_ReturnsNotFound… (or Returns200WithNo…) test in {client.Name}WireMockTest")
            .ToList();

        // Assert
        clients.ShouldNotBeEmpty("no public *Client class found: the detection broke");
        violations.ShouldBeEmpty("an empty answer (a 200 with an empty array) is a NotFoundError: test it with WireMock, or add the client to NoEmptyAnswer with the reason");
    }

    [Fact]
    public void EmptyAnswerExemption_Always_NamesAClient()
    {
        // Act
        var stale = NoEmptyAnswer.Keys.Where(type => !Clients.Value.Contains(type)).Select(type => type.FullName).ToList();

        // Assert
        stale.ShouldBeEmpty("remove the type from NoEmptyAnswer: it isn't a public *Client class of the packages");
    }

    private static List<TestMethod> WireMockTests(Type client)
        => TestSources.Methods.Where(test => test.Source.IsWireMock && test.ClassName == client.Name + "WireMockTest").ToList();

    // The <Response> part: the second-to-last part of the name.
    private static string? Response(TestMethod test)
    {
        var parts = test.Name.Split('_');
        return parts.Length >= 3 ? parts[parts.Length - 2] : null;
    }
}
