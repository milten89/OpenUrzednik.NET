using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

// .claude/rules/testing.md: a test's name follows the standard of its kind of test, a unit-test file holds the tests of one method or
// of one concern that spans methods, and Faker data is seeded and created inside the test that uses it (no shared Faker field or
// property). Checked on tests/ as syntax, with no compilation; a file with #if is read once per build (SourceBuilds), so tests in every
// branch are checked. The kind comes from the project folder:
// - Rule tests (this project): <Subject>_<Scope>_<Expectation>, exactly three parts; the scope is Always when there's no condition.
// - Integration tests (tests/OpenUrzednik.IntegrationTests: WireMock and real API): <Method>[_<Overload>]_<Response>_<Result>,
//   three or four parts; their files group the tests by scenario.
// - Unit tests (every other test project): <Method>[_<Overload>]_<Condition>_<Result>, three or four parts. A file <Class>.<Part>.cs
//   holds only tests whose name starts with <Part>_ (or <Part>Async_), unless <Part> is one of CrossMethodConcerns.
// A test is a method with [Fact], [Theory], [ManualFact] or [ManualTheory]; a name part is letters and digits, the first starting
// with an upper-case letter.
// Also: a Faker<T> subclass is seeded or linked to a seeded faker where it's created, every test marks its Act and Assert sections,
// and the integration tests outside WireMock/ (the real API) are explicit while those under it run in CI, a WireMock test that holds a
// response (new HeldResponse(…) in its body) or whose <Response> part contains Cancel, Timeout or TimesOut creates a HeldResponse,
// awaits the call through HeldResponse.WithoutTheResponse(…) and awaits ReceivedAsync() before every Advance, Cancel and CancelAsync
// (and at all if it names a cancellation) (#475, #613), no integration test source delays a WireMock response on the real clock
// (WithDelay, WithRandomDelay, AddGlobalProcessingDelay, GlobalProcessingDelay, TimeProvider.System in a WithCallback callback: #613),
// and only TestCommon's ThreadAllocations reads GC.GetAllocatedBytesForCurrentThread (#572: one measured call can read bytes a background GC adds).
public class TestConventionsTest
{
    // The one file that may read the thread's allocation count: ThreadAllocations.Measure, the fewest bytes of several calls.
    private const string ThreadAllocationsFile = "tests/OpenUrzednik.TestCommon/ThreadAllocations.cs";

    // File parts of unit-test classes that name a concern spanning several methods, not a method. Add one only for such a concern.
    private static readonly HashSet<string> CrossMethodConcerns = new(StringComparer.Ordinal)
    {
        "ctor",
        "BodyLimit",
        "Derived",
        "DisplayPathLogging",
        "Hosts",
        "Metadata",
        "Metrics",
        "NetworkBody",
        "NotFound",
        "ResilienceHandlerOnNetFramework",
        "SynchronizationContext",
        "Telemetry",
    };

    private static readonly Regex NamePart = new("^[A-Za-z0-9]+$", RegexOptions.CultureInvariant);

    // A section comment: // Arrange, // Act, // Assert, or // Act & Assert (// Act && Assert) for both; text may follow ("// Arrange: …").
    private static readonly Regex SectionComment = new(@"^//\s*(?<section>Act\s*&&?\s*Assert|Arrange|Act|Assert)\b", RegexOptions.CultureInvariant);

    [Fact]
    public void RuleTest_Always_HasThreeNameParts()
    {
        // Arrange
        var tests = TestSources.Methods.Where(test => test.Kind == TestKind.Rule).ToList();

        // Act
        var violations = tests.Where(test => !HasParts(test.Name, 3, 3)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no rule test found: the detection broke");
        violations.ShouldBeEmpty("name a rule test <Subject>_<Scope>_<Expectation>, with Always as the scope when there's no condition");
    }

    [Fact]
    public void IntegrationTest_Always_HasThreeOrFourNameParts()
    {
        // Arrange
        var tests = TestSources.Methods.Where(test => test.Kind == TestKind.Integration).ToList();

        // Act
        var violations = tests.Where(test => !HasParts(test.Name, 3, 4)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no integration test found: the detection broke");
        violations.ShouldBeEmpty("name an integration test <Method>[_<Overload>]_<Response>_<Result>");
    }

    [Fact]
    public void UnitTest_Always_HasThreeOrFourNameParts()
    {
        // Arrange
        var tests = TestSources.Methods.Where(test => test.Kind == TestKind.Unit).ToList();

        // Act
        var violations = tests.Where(test => !HasParts(test.Name, 3, 4)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no unit test found: the detection broke");
        violations.ShouldBeEmpty("name a unit test <Method>[_<Overload>]_<Condition>_<Result>");
    }

    [Fact]
    public void UnitTest_InAMethodFile_StartsWithTheMethodName()
    {
        // Arrange
        var tests = TestSources.Methods.Where(test => test.Kind == TestKind.Unit && test.FilePart is not null && !CrossMethodConcerns.Contains(test.FilePart)).ToList();

        // Act
        var violations = tests
            .Where(test => !test.Name.StartsWith(test.FilePart + "_", StringComparison.Ordinal)
                && !test.Name.StartsWith(test.FilePart + "Async_", StringComparison.Ordinal))
            .Select(test => test.Describe())
            .ToList();

        // Assert
        tests.ShouldNotBeEmpty("no unit test in a <Class>.<Method>.cs file found: the detection broke");
        violations.ShouldBeEmpty("a <Class>.<Method>.cs file holds the tests of that method: move the test to its method's file, or rename it");
    }

    [Fact]
    public void CrossMethodConcern_Always_NamesAnExistingFile()
    {
        // Arrange
        var parts = TestSources.All.Select(source => source.FilePart).OfType<string>().ToHashSet(StringComparer.Ordinal);

        // Act
        var stale = CrossMethodConcerns.Where(concern => !parts.Contains(concern)).ToList();

        // Assert
        stale.ShouldBeEmpty("remove the concern from CrossMethodConcerns: no test file uses it any more");
    }

    [Fact]
    public void FakerCreation_Always_UsesAConstantSeed()
    {
        // Arrange
        var creations = TestSources.All
            .SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes()).OfType<BaseObjectCreationExpressionSyntax>().Where(IsFaker).Select(node => (source, node)))
            .ToList();

        // Act
        var violations = creations
            .Where(creation => !IsSeeded(creation.node))
            .Select(creation => Invariant($"{creation.source.Path}:{creation.node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"))
            .Distinct()
            .ToList();

        // Assert
        creations.ShouldNotBeEmpty("no Faker creation found: the detection broke");
        violations.ShouldBeEmpty("seed the Faker where it's created: new Faker().WithConstantSeed() (TestCommon)");
    }

    [Fact]
    public void Faker_Always_BelongsToOneTest()
    {
        // Arrange: Faker fields and properties, and Faker creations outside a method, local function or lambda body.
        var members = TestSources.All.SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes())
            .Where(node => node is FieldDeclarationSyntax field ? IsFakerType(field.Declaration.Type)
                : node is PropertyDeclarationSyntax property && IsFakerType(property.Type))
            .Select(node => (source, node)));
        var creations = TestSources.All.SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes())
            .Where(node => node is BaseObjectCreationExpressionSyntax creation && IsFaker(creation) && !creation.Ancestors().Any(IsBody))
            .Select(node => (source, node)));

        // Act
        var violations = members.Concat(creations)
            .Select(found => Invariant($"{found.source.Path}:{found.node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"))
            .Distinct()
            .ToList();

        // Assert
        violations.ShouldBeEmpty("create the Faker inside the test (var faker = new Faker().WithConstantSeed();), never in a shared field or property");
    }

    [Fact]
    public void FakerSubclassCreation_Always_IsSeededOrLinked()
    {
        // Arrange: the classes that derive from Faker<T>, and every creation of one.
        var subclasses = TestSources.All
            .SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes()).OfType<ClassDeclarationSyntax>())
            .Where(type => type.BaseList?.Types.Any(baseType => baseType.Type is GenericNameSyntax { Identifier.ValueText: "Faker" }
                or QualifiedNameSyntax { Right: GenericNameSyntax { Identifier.ValueText: "Faker" } }) == true)
            .Select(type => type.Identifier.ValueText)
            .ToHashSet(StringComparer.Ordinal);
        var creations = TestSources.All
            .SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes()).OfType<BaseObjectCreationExpressionSyntax>()
                .Where(node => CreatedTypeName(node) is { } name && subclasses.Contains(name))
                .Select(node => (source, node)))
            .ToList();

        // Act
        var violations = creations
            .Where(creation => !IsSeeded(creation.node) && !IsLinkedMember(creation.node))
            .Select(creation => Invariant($"{creation.source.Path}:{creation.node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"))
            .Distinct()
            .ToList();

        // Assert
        subclasses.ShouldNotBeEmpty("no Faker<T> subclass found: the detection broke");
        creations.ShouldNotBeEmpty("no creation of a Faker<T> subclass found: the detection broke");
        violations.ShouldBeEmpty("seed a Faker<T> subclass where it's created (new …Faker().WithConstantSeed()), or link it to a seeded faker (.LinkRandomizerTo(faker))");
    }

    [Fact]
    public void Test_Always_HasActAndAssertSections()
    {
        // Arrange
        var tests = TestSources.Methods;

        // Act
        var violations = tests.Where(test => !HasActAndAssert(test.Declaration)).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no test found: the detection broke");
        violations.ShouldBeEmpty("mark the sections with // Act and // Assert comments, or // Act & Assert where one statement does both (// Arrange is optional)");
    }

    [Fact]
    public void AllocationCount_Always_ReadThroughThreadAllocations()
    {
        // Arrange
        var reads = TestSources.All
            .SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes()).OfType<InvocationExpressionSyntax>()
                .Where(IsAllocationCountRead).Select(node => (source, node)))
            .ToList();

        // Act
        var violations = reads
            .Where(read => read.source.Path != ThreadAllocationsFile)
            .Select(read => Invariant($"{read.source.Path}:{read.node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"))
            .Distinct()
            .ToList();

        // Assert
        reads.ShouldContain(read => read.source.Path == ThreadAllocationsFile, "ThreadAllocations reads no allocation count: the detection broke");
        violations.ShouldBeEmpty("measure with ThreadAllocations.Measure (TestCommon): one measured call can read bytes a background GC adds (#572)");
    }

    [Fact]
    public void RealApiTest_Always_IsExplicit()
    {
        // Arrange
        var tests = TestSources.Methods.Where(test => test.Kind == TestKind.Integration && !test.Source.IsWireMock).ToList();

        // Act
        var violations = tests.Where(test => test.Attributes.Any(name => name is "Fact" or "Theory")).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no test against the real API found: the detection broke");
        violations.ShouldBeEmpty("a test against the real API is explicit: [ManualFact] or [ManualTheory], so it never runs in default CI (or move it under WireMock/)");
    }

    [Fact]
    public void WireMockTimeoutOrCancelTest_Always_HoldsTheResponseUntilTheCallEnds()
    {
        // Arrange: the WireMock tests that hold a response, or whose <Response> part names a timeout or a cancellation.
        var tests = TestSources.Methods.Where(test => test.Source.IsWireMock && (HoldsResponse(test.Declaration) || IsTimeoutOrCancel(test.Name))).ToList();

        // Act
        var violations = tests
            .Where(test => !HoldsResponse(test.Declaration) || !Calls(test.Declaration, "WithoutTheResponse") || ActsBeforeTheServerHasTheRequest(test))
            .Select(test => test.Describe())
            .ToList();

        // Assert
        tests.ShouldNotBeEmpty("no WireMock timeout or cancel test found: the detection broke");
        violations.ShouldBeEmpty("hold the response (using var response = new HeldResponse(_server, path)), await response.ReceivedAsync() before you "
            + "advance a clock or cancel (and in every cancel test, so a token cancelled before the request can't pass it), and await the call through "
            + "HeldResponse.WithoutTheResponse(call): the test then fails for a client that waits for the response (#475), and the only real-clock bound is "
            + "HeldResponse's 30 s hang guard, which a passing test never reaches (#613)");
    }

    [Fact]
    public void IntegrationTestSource_Always_DelaysNoWireMockResponseOnTheRealClock()
    {
        // Arrange
        var sources = TestSources.All.Where(source => source.Kind == TestKind.Integration).ToList();

        // Act
        var violations = sources
            .SelectMany(source => source.Roots.SelectMany(root => RealClockResponseDelays(root))
                .Select(node => Invariant($"{source.Path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}")))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Assert
        sources.ShouldNotBeEmpty("no integration test source found: the detection broke");
        violations.ShouldBeEmpty("hold the response with HeldResponse instead: WireMock's delays (WithDelay, WithRandomDelay, AddGlobalProcessingDelay, "
            + "GlobalProcessingDelay) and the real clock in a response callback run on the real clock, so a test that relies on them can fail on a slow runner (#613)");
    }

    [Fact]
    public void WireMockTest_Always_RunsInCi()
    {
        // Arrange
        var tests = TestSources.Methods.Where(test => test.Source.IsWireMock).ToList();

        // Act
        var violations = tests.Where(test => test.Attributes.Any(name => name is "ManualFact" or "ManualTheory")).Select(test => test.Describe()).ToList();

        // Assert
        tests.ShouldNotBeEmpty("no WireMock test found: the detection broke");
        violations.ShouldBeEmpty("a WireMock test runs in CI: [Fact] or [Theory]; a test against the real API goes outside WireMock/");
    }

    // The body creates a HeldResponse (new HeldResponse(…)), the response the server holds back until the test ends.
    private static bool HoldsResponse(MethodDeclarationSyntax method) => method.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
        .Any(creation => creation.Type is IdentifierNameSyntax { Identifier.ValueText: "HeldResponse" });

    // The <Response> part (the second-to-last part of the name) of a test.
    private static string ResponsePart(string name)
    {
        var parts = name.Split('_');
        return parts.Length < 3 ? string.Empty : parts[parts.Length - 2];
    }

    // The <Response> part names a cancellation (CancelledBeforeTimeout, Canceled…, TokenCancelled, Cancellation…).
    private static bool IsCancel(string name) => ResponsePart(name).Contains("Cancel", StringComparison.Ordinal);

    // The <Response> part names a cancellation, or a timeout (Timeout, StandardHandlerTimesOut).
    private static bool IsTimeoutOrCancel(string name) => IsCancel(name)
        || ResponsePart(name).Contains("Timeout", StringComparison.Ordinal) || ResponsePart(name).Contains("TimesOut", StringComparison.Ordinal);

    // The test acts (clock.Advance(…), cts.Cancel(), cts.CancelAsync()) before its first response.ReceivedAsync(), or doesn't await
    // ReceivedAsync at all while it acts or names a cancellation: the client may then give up before it sends the request (a token cancelled
    // before the call) instead of while it waits for the response.
    private static bool ActsBeforeTheServerHasTheRequest(TestMethod test)
    {
        var acts = MemberCalls(test.Declaration, "Advance", "Cancel", "CancelAsync").Select(call => call.SpanStart).ToList();
        var received = MemberCalls(test.Declaration, "ReceivedAsync").Select(call => call.SpanStart).DefaultIfEmpty(int.MaxValue).Min();
        return (received == int.MaxValue && (acts.Count > 0 || IsCancel(test.Name))) || acts.Any(act => act < received);
    }

    // A call of <receiver>.<member>(…) in the body (response.ReceivedAsync(), HeldResponse.WithoutTheResponse(call), clock.Advance(…)).
    private static bool Calls(MethodDeclarationSyntax method, string member) => MemberCalls(method, member).Any();

    // The calls of <receiver>.<one of members>(…) in the body.
    private static IEnumerable<InvocationExpressionSyntax> MemberCalls(MethodDeclarationSyntax method, params string[] members)
        => method.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(call => call.Expression is MemberAccessExpressionSyntax access && members.Contains(access.Name.Identifier.ValueText, StringComparer.Ordinal));

    // WireMock's real-clock delays (a call of WithDelay, WithRandomDelay or AddGlobalProcessingDelay, the GlobalProcessingDelay setting),
    // and TimeProvider.System in a response callback: a lambda passed to WithCallback, or a method of the file passed to it by name.
    private static IEnumerable<SyntaxNode> RealClockResponseDelays(CompilationUnitSyntax root)
    {
        var delays = root.DescendantNodes().Where(node => node switch
        {
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } =>
                access.Name.Identifier.ValueText is "WithDelay" or "WithRandomDelay" or "AddGlobalProcessingDelay",
            IdentifierNameSyntax name => name.Identifier.ValueText == "GlobalProcessingDelay",
            _ => false,
        });
        var callbacks = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(call => call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WithCallback" })
            .SelectMany(call => call.ArgumentList.Arguments)
            .SelectMany<ArgumentSyntax, SyntaxNode>(argument => argument.Expression is IdentifierNameSyntax methodGroup
                ? root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == methodGroup.Identifier.ValueText)
                : [argument.Expression]);
        var realClock = callbacks.SelectMany(callback => callback.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>())
            .Where(access => access is { Expression: IdentifierNameSyntax { Identifier.ValueText: "TimeProvider" }, Name.Identifier.ValueText: "System" });
        return delays.Concat(realClock);
    }

    // A call of GC.GetAllocatedBytesForCurrentThread, qualified or not (a using static).
    private static bool IsAllocationCountRead(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "GetAllocatedBytesForCurrentThread",
        IdentifierNameSyntax name => name.Identifier.ValueText == "GetAllocatedBytesForCurrentThread",
        _ => false,
    };

    // A body that runs per call: a method, constructor excluded (it would only fill a shared field), a local function or a lambda.
    private static bool IsBody(SyntaxNode node) => node is MethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax;

    private static bool HasParts(string name, int min, int max)
    {
        var parts = name.Split('_');
        return parts.Length >= min && parts.Length <= max && parts.All(NamePart.IsMatch) && char.IsUpper(parts[0][0]);
    }

    // new Faker(…) or new Faker<T>(…), and a target-typed new() whose field, local or property is declared as one of those.
    private static bool IsFaker(BaseObjectCreationExpressionSyntax creation) => creation switch
    {
        ObjectCreationExpressionSyntax explicitType => IsFakerType(explicitType.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax clause } => clause.Parent switch
        {
            VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } => IsFakerType(declaration.Type),
            PropertyDeclarationSyntax property => IsFakerType(property.Type),
            _ => false,
        },
        _ => false,
    };

    private static bool IsFakerType(TypeSyntax type) => type is IdentifierNameSyntax { Identifier.ValueText: "Faker" }
        or GenericNameSyntax { Identifier.ValueText: "Faker" } or QualifiedNameSyntax { Right.Identifier.ValueText: "Faker" };

    // The creation is the receiver of .WithConstantSeed(), Bogus's .UseSeed(…) or .LinkRandomizerTo(…) (TestCommon: it takes the
    // randomizer of a seeded faker), parentheses allowed.
    private static bool IsSeeded(BaseObjectCreationExpressionSyntax creation) => IsReceiverOf(creation, "WithConstantSeed", "UseSeed", "LinkRandomizerTo");

    // The expression, parentheses allowed, is the receiver of a call to one of the methods.
    private static bool IsReceiverOf(ExpressionSyntax expression, params string[] methods)
    {
        SyntaxNode node = expression;
        var parent = expression.Parent;
        while (parent is ParenthesizedExpressionSyntax)
        {
            node = parent;
            parent = parent.Parent;
        }

        return parent is MemberAccessExpressionSyntax access && access.Expression == node
            && methods.Contains(access.Name.Identifier.ValueText, StringComparer.Ordinal)
            && access.Parent is InvocationExpressionSyntax;
    }

    // A field or local initialised with the creation, whose every use in its type is the receiver of .LinkRandomizerTo(…): a DTO faker's
    // nested faker, linked to the outer one each time it generates (the _ratesFaker of the NBP fakes).
    private static bool IsLinkedMember(BaseObjectCreationExpressionSyntax creation)
    {
        if (creation.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator }
            || declarator.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } type)
            return false;

        var uses = type.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(name => name.Identifier.ValueText == declarator.Identifier.ValueText)
            .Select(name => name.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access && access.Name == name ? access : (ExpressionSyntax)name)
            .ToList();
        return uses.Count > 0 && uses.All(use => IsReceiverOf(use, "LinkRandomizerTo"));
    }

    // The simple name of the type a creation makes: written (new EntityDtoFaker()), or the declared type of a target-typed new().
    private static string? CreatedTypeName(BaseObjectCreationExpressionSyntax creation) => creation switch
    {
        ObjectCreationExpressionSyntax explicitType => SimpleTypeName(explicitType.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax clause } => clause.Parent switch
        {
            VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } => SimpleTypeName(declaration.Type),
            PropertyDeclarationSyntax property => SimpleTypeName(property.Type),
            _ => null,
        },
        _ => null,
    };

    private static string? SimpleTypeName(TypeSyntax type) => type switch
    {
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        _ => null,
    };

    // The single-line comments in the body name an Act and an Assert section (a combined Act & Assert counts as both).
    private static bool HasActAndAssert(MethodDeclarationSyntax method)
    {
        var body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
        var sections = body is null ? [] : body.DescendantTrivia()
            .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia))
            .Select(trivia => SectionComment.Match(trivia.ToString()))
            .Where(match => match.Success)
            .Select(match => match.Groups["section"].Value)
            .ToList();
        var combined = sections.Any(section => section.Contains('&', StringComparison.Ordinal));
        return combined || (sections.Contains("Act") && sections.Contains("Assert"));
    }
}
