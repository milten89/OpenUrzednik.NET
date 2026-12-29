using System.Reflection;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0031: in a public method that returns a task, a null argument and an undefined enum value throw synchronously, before the
// task exists. An async method can't do that (its checks run inside the task), so such a method isn't async: it checks its
// arguments and returns the task of a private ...CoreAsync method.
// The shared HTTP layer (src/Http) is internal, so the public surface leaves it out; its own rule (#452) is read from the source
// as syntax, every target's #if branches included (SourceBuilds): no async method, local function or lambda checks an argument. A check is a
// call to a ThrowIf... method other than ThrowIfCancellationRequested (ArgumentNullException.ThrowIfNull, a type's own ThrowIf...
// helper), or a throw of an Argument...Exception, so a helper that checks arguments is named ThrowIf... for the rule to see it.
public class SynchronousArgumentChecksTest
{
    private const string SharedHttpFolder = "src/Http";

    private static readonly string[] StateMachineAttributes =
    [
        "System.Runtime.CompilerServices.AsyncStateMachineAttribute",
        "System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute",
    ];

    // Argument...Exception types a check throws.
    private static readonly string[] ArgumentExceptions = ["ArgumentException", "ArgumentNullException", "ArgumentOutOfRangeException"];

    [Fact]
    public void PublicAsyncMethod_WithReferenceOrEnumParameter_IsNotAnAsyncStateMachine()
    {
        // Act
        var violations = PublicSurface.Types()
            .SelectMany(PublicSurface.Methods)
            .Concat(PublicSurface.HiddenInterfaceImplementations())
            .Where(method => !method.IsAbstract && PublicSurface.ReturnsAsync(method))
            .Where(method => method.GetParameters().Any(p => NeedsCheck(p.ParameterType)))
            .Where(method => method.GetCustomAttributesData().Any(a => StateMachineAttributes.Contains(a.AttributeType.FullName)))
            .Select(PublicSurface.Describe)
            .ToList();

        // Assert
        violations.ShouldBeEmpty();
    }

    [Fact]
    public void SharedHttpAsyncBody_Always_ChecksNoArgument()
    {
        // Arrange
        var bodies = new DirectoryInfo(RepositoryFiles.PathOf(SharedHttpFolder)).EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => (file, path: RepositoryFiles.Relative(file)))
            .Where(source => !source.path.Contains("/obj/", StringComparison.Ordinal) && !source.path.Contains("/bin/", StringComparison.Ordinal))
            .SelectMany(source => SourceBuilds.Parse(File.ReadAllText(source.file.FullName))
                .SelectMany(tree => tree.GetRoot().DescendantNodes().Where(IsAsync))
                .Select(body => (source.path, body)))
            .ToList();

        // Act
        var violations = bodies
            .SelectMany(source => source.body.DescendantNodes().Where(IsArgumentCheck).Select(check => Describe(source.path, check)))
            .Distinct()
            .ToList();

        // Assert
        bodies.ShouldNotBeEmpty($"no async method found in {SharedHttpFolder}: the detection broke");
        violations.ShouldBeEmpty("check arguments before the task exists: the method isn't async, checks them and returns the task of a private ...CoreAsync method");
    }

    // A reference type can be null and an enum can be undefined; Nullable<enum> too. A generic parameter can be null unless it's
    // constrained to a non-nullable value type (struct, unmanaged), and can be an undefined value when it's constrained to Enum.
    private static bool NeedsCheck(Type type)
    {
        if (type.IsByRef)
            type = type.GetElementType()!;
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsGenericParameter)
        {
            return (type.GenericParameterAttributes & GenericParameterAttributes.NotNullableValueTypeConstraint) == 0
                   || type.GetGenericParameterConstraints().Contains(typeof(Enum));
        }
        return !type.IsValueType || type.IsEnum;
    }

    private static bool IsAsync(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax method => method.Modifiers.Any(SyntaxKind.AsyncKeyword),
        LocalFunctionStatementSyntax function => function.Modifiers.Any(SyntaxKind.AsyncKeyword),
        AnonymousFunctionExpressionSyntax lambda => lambda.Modifiers.Any(SyntaxKind.AsyncKeyword),
        _ => false,
    };

    private static bool IsArgumentCheck(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax invocation => InvokedName(invocation.Expression) is { } name
                                                 && name.StartsWith("ThrowIf", StringComparison.Ordinal)
                                                 && name != nameof(CancellationToken.ThrowIfCancellationRequested),
        ObjectCreationExpressionSyntax creation => creation.Parent is ThrowStatementSyntax or ThrowExpressionSyntax
                                                   && ArgumentExceptions.Contains(TypeName(creation.Type)),
        _ => false,
    };

    private static string? InvokedName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => null,
    };

    private static string TypeName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => type.ToString(),
    };

    private static string Describe(string path, SyntaxNode check)
        => Invariant($"{path}:{check.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {check.ToString().Split('\n')[0].Trim()}");
}
