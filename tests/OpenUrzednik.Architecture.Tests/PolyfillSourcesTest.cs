using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// .claude/rules/target-frameworks.md: a polyfill is .NET's own code, ported from dotnet/runtime at a pinned commit, with .NET's
// own tests for the member. Every C# file in a folder named Polyfills (src/, samples/, benchmarks/, and the helpers of tests/,
// such as TestCommon/Polyfills) keeps the .NET Foundation's MIT header and names each runtime file it was ported from on a
// line "// Source: dotnet/runtime@<commit> <path>". Each top-level static class with members it declares (attribute classes and
// member-less marker types, copied without behaviour, excepted; a nested helper is tested through its class) has a test file
// under tests/ named after it ("<Class>Test…"), which keeps the same header and names the runtime test file its data comes from,
// or says why runtime has none ("// No dotnet/runtime tests: <reason>").
// THIRD-PARTY-NOTICES.md carries the license. Checked as text and syntax, with no compilation.
public class PolyfillSourcesTest
{
    private static readonly string[] Folders = ["src", "tests", "samples", "benchmarks"];

    private static readonly string[] LicenseHeader =
    [
        "// Licensed to the .NET Foundation under one or more agreements.",
        "// The .NET Foundation licenses this file to you under the MIT license.",
    ];

    private static readonly Regex SourceLine = new(@"^// Source: dotnet/runtime@[0-9a-f]{40} \S+\.cs$", RegexOptions.Multiline, RegexTimeouts.Default);

    private static readonly Regex NoTestsLine = new(@"^// No dotnet/runtime tests: \S", RegexOptions.Multiline, RegexTimeouts.Default);

    private static readonly Lazy<IReadOnlyList<FileInfo>> Polyfills = new(FindPolyfills);

    private static readonly Lazy<IReadOnlyList<FileInfo>> TestFiles = new(() => SourceFiles("tests").Where(IsTestFile).ToList());

    [Fact]
    public void Polyfill_InRepositoryCode_KeepsTheDotNetLicenseHeader()
    {
        // Act
        var violations = Polyfills.Value.Where(file => !HasLicenseHeader(file)).Select(RepositoryFiles.Relative).ToList();

        // Assert
        Polyfills.Value.ShouldNotBeEmpty("no polyfill found: the detection broke");
        violations.ShouldBeEmpty($"start a polyfill with .NET's MIT header, its first two lines: {string.Join(" / ", LicenseHeader)}");
    }

    [Fact]
    public void Polyfill_InRepositoryCode_NamesItsRuntimeSource()
    {
        // Act
        var violations = Polyfills.Value.Where(file => !SourceLine.IsMatch(File.ReadAllText(file.FullName))).Select(RepositoryFiles.Relative).ToList();

        // Assert
        violations.ShouldBeEmpty("port the polyfill from dotnet/runtime and name each source file on its own line: // Source: dotnet/runtime@<40-hex commit> <path>.cs");
    }

    [Fact]
    public void PolyfillClass_InRepositoryCode_HasATestFile()
    {
        // Act
        var violations = Polyfills.Value
            .SelectMany(file => BehaviourClasses(file).Where(name => !TestFiles.Value.Any(test => test.Name.StartsWith($"{name}Test", StringComparison.Ordinal)))
                .Select(name => $"{RepositoryFiles.Relative(file)}: {name}"))
            .ToList();

        // Assert
        violations.ShouldBeEmpty("port .NET's tests of each polyfill class into a test file named <Class>Test… under tests/");
    }

    [Fact]
    public void PolyfillTest_InRepositoryCode_NamesItsRuntimeTests()
    {
        // Arrange
        var classes = Polyfills.Value.SelectMany(BehaviourClasses).ToHashSet(StringComparer.Ordinal);

        // Act
        var tests = TestFiles.Value.Where(test => classes.Any(name => test.Name.StartsWith($"{name}Test", StringComparison.Ordinal))).ToList();
        var violations = tests
            .Where(test => !HasLicenseHeader(test) || !(SourceLine.IsMatch(File.ReadAllText(test.FullName)) || NoTestsLine.IsMatch(File.ReadAllText(test.FullName))))
            .Select(RepositoryFiles.Relative)
            .ToList();

        // Assert
        tests.ShouldNotBeEmpty("no polyfill test found: the detection broke");
        violations.ShouldBeEmpty("start a polyfill's test file with .NET's MIT header and name the runtime test file its data comes from "
            + "(// Source: dotnet/runtime@<commit> <path>.cs), or say why there is none (// No dotnet/runtime tests: <reason>)");
    }

    private static List<FileInfo> FindPolyfills()
        => Folders.SelectMany(SourceFiles)
            .Where(file => file.Directory!.Name == "Polyfills" && !IsTestFile(file))
            .ToList();

    private static IEnumerable<FileInfo> SourceFiles(string folder)
        => new DirectoryInfo(RepositoryFiles.PathOf(folder))
            .EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !RepositoryFiles.Relative(file).Split('/').Any(part => part is "bin" or "obj"));

    // A test file of an xUnit project (tests/OpenUrzednik.*.Tests); TestCommon's polyfills are helpers, not tests.
    // Not a list pattern: on net472 it needs System.Index, which this project doesn't have there.
    private static bool IsTestFile(FileInfo file)
    {
        var parts = RepositoryFiles.Relative(file).Split('/');
        return parts.Length > 1 && parts[0] == "tests" && parts[1].EndsWith(".Tests", StringComparison.Ordinal);
    }

    private static bool HasLicenseHeader(FileInfo file)
        => File.ReadLines(file.FullName).Take(LicenseHeader.Length).SequenceEqual(LicenseHeader, StringComparer.Ordinal);

    // The top-level static classes with members a polyfill file declares: attribute classes aren't static, a marker type such as
    // IsExternalInit has no members, and a nested holder is tested through its class (read once per #if build, so both branches count).
    private static IEnumerable<string> BehaviourClasses(FileInfo file)
        => SourceBuilds.Parse(File.ReadAllText(file.FullName))
            .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            .Where(type => type.Parent is not TypeDeclarationSyntax && type.Modifiers.Any(SyntaxKind.StaticKeyword) && type.Members.Count != 0)
            .Select(type => type.Identifier.ValueText)
            .Distinct(StringComparer.Ordinal);
}
