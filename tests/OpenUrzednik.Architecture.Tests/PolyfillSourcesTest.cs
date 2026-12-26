using System.Text.RegularExpressions;
using System.Xml.Linq;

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
// named after it ("<Class>Test…") in the test folder TestFolders maps its Polyfills folder to, a folder of a test project that
// compiles the polyfill. The test file keeps the same header and names the runtime test file its data comes from (a path in a
// tests folder of dotnet/runtime), or says why runtime has none ("// No dotnet/runtime tests: <reason>").
// Code of .NET's own namespaces (namespace System or System.*) is polyfill code: it lives in a Polyfills folder, nowhere else.
// THIRD-PARTY-NOTICES.md carries the license. Checked as text, syntax and project XML, with no compilation.
public class PolyfillSourcesTest
{
    private static readonly string[] Folders = ["src", "tests", "samples", "benchmarks"];

    // Where the tests of each Polyfills folder's classes live: a folder of the test project that runs them, so a test of a same-named
    // class elsewhere (FilePolyfills, StreamPolyfills, Sha256Polyfills and Sha512Polyfills each exist in more than one place) can't
    // stand in for it. A provider's own polyfills go to its test project's Polyfills folder; a shared area's (src/<Area>) to the test
    // project that tests the area through its test host; src/Polyfills, linked into every library, to Http.Tests (Http.TestHost links
    // the whole folder on net472) and Core.Tests (TestCommon links PathPolyfills); TestCommon's to Core.Tests, which runs them; and the
    // benchmarks' to the Core.Tests folder that links them (the benchmarks have no test project). Every mapped test project is checked to
    // compile its Polyfills folder (CompiledFolders). A new Polyfills folder with classes gets a line here.
    private static readonly Dictionary<string, string[]> TestFolders = new(StringComparer.Ordinal)
    {
        ["src/Polyfills"] = ["tests/OpenUrzednik.Http.Tests/Polyfills", "tests/OpenUrzednik.Core.Tests/Polyfills"],
        ["src/Dates/Polyfills"] = ["tests/OpenUrzednik.Core.Tests/Dates"],
        ["src/Http/Polyfills"] = ["tests/OpenUrzednik.Http.Tests/Infrastructure"],
        ["src/OpenUrzednik.Extensions.Logging/Polyfills"] = ["tests/OpenUrzednik.Extensions.Logging.Tests/Polyfills"],
        ["src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills"] = ["tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills"],
        ["tests/OpenUrzednik.TestCommon/Polyfills"] = ["tests/OpenUrzednik.Core.Tests/Polyfills"],
        ["benchmarks/OpenUrzednik.Benchmarks/Polyfills"] = ["tests/OpenUrzednik.Core.Tests/Benchmarks"],
    };

    private static readonly string[] LicenseHeader =
    [
        "// Licensed to the .NET Foundation under one or more agreements.",
        "// The .NET Foundation licenses this file to you under the MIT license.",
    ];

    private static readonly Regex SourceLine = new(@"^// Source: dotnet/runtime@[0-9a-f]{40} \S+\.cs$", RegexOptions.Multiline, RegexTimeouts.Default);

    // A test file's source is one of runtime's test files: its path runs through a tests folder.
    private static readonly Regex TestSourceLine = new(@"^// Source: dotnet/runtime@[0-9a-f]{40} \S*/tests/\S+\.cs$", RegexOptions.Multiline, RegexTimeouts.Default);

    private static readonly Regex NoTestsLine = new(@"^// No dotnet/runtime tests: \S", RegexOptions.Multiline, RegexTimeouts.Default);

    // A namespace declaration of .NET's own (file-scoped or block), matched on the text, so every #if branch counts.
    private static readonly Regex SystemNamespace = new(@"^[ \t]*namespace[ \t]+System\b", RegexOptions.Multiline, RegexTimeouts.Default);

    private static readonly Lazy<IReadOnlyList<FileInfo>> Polyfills = new(FindPolyfills);

    private static readonly char[] Wildcard = ['*'];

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
    public void PolyfillFolder_WithClasses_MapsToTestFoldersOfAProjectThatCompilesIt()
    {
        // Arrange
        var folders = Polyfills.Value.Where(file => BehaviourClasses(file).Any()).Select(PolyfillFolder).Distinct(StringComparer.Ordinal).ToList();

        // Act
        var unmapped = folders.Where(folder => !TestFolders.ContainsKey(folder)).ToList();
        var stale = TestFolders.Keys.Where(folder => !folders.Contains(folder, StringComparer.Ordinal)).ToList();
        var notCompiled = TestFolders
            .Where(entry => folders.Contains(entry.Key, StringComparer.Ordinal))
            .SelectMany(entry => entry.Value.Where(testFolder => !Directory.Exists(RepositoryFiles.PathOf(testFolder)) || !Compiles(TestProjectOf(testFolder), entry.Key))
                .Select(testFolder => $"{entry.Key} -> {testFolder}"))
            .ToList();

        // Assert
        folders.ShouldNotBeEmpty("no polyfill class found: the detection broke");
        unmapped.ShouldBeEmpty("map the Polyfills folder to the test folder(s) of the test project that runs its classes' tests in TestFolders");
        stale.ShouldBeEmpty("remove the TestFolders entry of a Polyfills folder that has no classes left");
        notCompiled.ShouldBeEmpty("map a Polyfills folder to an existing test folder of a test project that compiles it (its own Compile items, the projects it references and the .props they import)");
    }

    [Fact]
    public void PolyfillClass_InRepositoryCode_HasATestFileInItsTestFolder()
    {
        // Act
        var violations = Polyfills.Value
            .SelectMany(file => BehaviourClasses(file).Where(name => !TestFilesFor(file).Any(test => test.Name.StartsWith($"{name}Test", StringComparison.Ordinal)))
                .Select(name => $"{RepositoryFiles.Relative(file)}: {name} (in {string.Join(" or ", TestFolderNames(file))})"))
            .ToList();

        // Assert
        violations.ShouldBeEmpty("port .NET's tests of each polyfill class into a test file named <Class>Test… in the test folder TestFolders maps its Polyfills folder to");
    }

    [Fact]
    public void PolyfillTest_InRepositoryCode_NamesItsRuntimeTests()
    {
        // Act
        var tests = Polyfills.Value
            .SelectMany(file => BehaviourClasses(file).SelectMany(name => TestFilesFor(file).Where(test => test.Name.StartsWith($"{name}Test", StringComparison.Ordinal))))
            .GroupBy(test => test.FullName, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        var violations = tests
            .Where(test => !HasLicenseHeader(test) || !(TestSourceLine.IsMatch(File.ReadAllText(test.FullName)) || NoTestsLine.IsMatch(File.ReadAllText(test.FullName))))
            .Select(RepositoryFiles.Relative)
            .ToList();

        // Assert
        tests.ShouldNotBeEmpty("no polyfill test found: the detection broke");
        violations.ShouldBeEmpty("start a polyfill's test file with .NET's MIT header and name the runtime test file its data comes from "
            + "(// Source: dotnet/runtime@<commit> <path in a tests folder>.cs), or say why there is none (// No dotnet/runtime tests: <reason>)");
    }

    [Fact]
    public void SystemNamespace_OutsidePolyfills_IsNotDeclared()
    {
        // Arrange
        var polyfills = Polyfills.Value.Select(file => file.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Act
        var violations = Folders.SelectMany(SourceFiles)
            .Where(file => !polyfills.Contains(file.FullName) && SystemNamespace.IsMatch(File.ReadAllText(file.FullName)))
            .Select(RepositoryFiles.Relative)
            .ToList();

        // Assert
        violations.ShouldBeEmpty("code in .NET's own namespaces (namespace System or System.*) is a polyfill: port it from dotnet/runtime into a Polyfills folder");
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

    private static string PolyfillFolder(FileInfo file) => RepositoryFiles.Relative(file.Directory!);

    private static string[] TestFolderNames(FileInfo polyfill)
        => TestFolders.TryGetValue(PolyfillFolder(polyfill), out var testFolders) ? testFolders : [];

    // The test files directly in the polyfill's mapped test folders.
    private static IEnumerable<FileInfo> TestFilesFor(FileInfo polyfill)
        => TestFolderNames(polyfill)
            .Select(RepositoryFiles.PathOf)
            .Where(Directory.Exists)
            .SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles("*.cs"));

    // tests/<Project>/<folder> -> tests/<Project>/<Project>.csproj
    private static FileInfo TestProjectOf(string testFolder)
    {
        var parts = testFolder.Split('/');
        return new FileInfo(RepositoryFiles.PathOf($"{parts[0]}/{parts[1]}/{parts[1]}.csproj"));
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

    // Whether the files of a Polyfills folder are compiled into a project the test project references (itself included, transitively,
    // through ProjectReferences of the project file and of the files it imports): the folder is inside such a project (a project
    // compiles its own folder), or a Compile item of the project, of a file it imports or of a Directory.Build.props/.targets above it
    // names the folder (a file in it, a wildcard in it, or **\*.cs in a folder above it). Read from the XML, so conditions and Exclude
    // are ignored: a project counts if any of its builds compiles a file of the folder.
    private static bool Compiles(FileInfo testProject, string polyfillFolder)
    {
        var folder = Normalize(RepositoryFiles.PathOf(polyfillFolder));
        return CompiledFolders(testProject).Any(compiled => compiled.Recursive
            ? folder.StartsWith(compiled.Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || folder.Equals(compiled.Folder, StringComparison.OrdinalIgnoreCase)
            : folder.Equals(compiled.Folder, StringComparison.OrdinalIgnoreCase));
    }

    private static List<(string Folder, bool Recursive)> CompiledFolders(FileInfo testProject)
    {
        var compiled = new List<(string Folder, bool Recursive)>();
        var projects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>([Normalize(testProject.FullName)]);
        while (pending.Count != 0)
        {
            var project = pending.Pop();
            if (!projects.Add(project) || !File.Exists(project))
                continue;

            var projectDirectory = Path.GetDirectoryName(project)!;
            compiled.Add((projectDirectory, true));
            var imported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in ProjectFiles(project, imported))
            {
                foreach (var reference in Items(file, "ProjectReference").Select(include => ItemPath(include, file, projectDirectory)).OfType<string>())
                    pending.Push(Normalize(reference));

                compiled.AddRange(Items(file, "Compile").Select(include => CompiledFolder(include, file, projectDirectory)));
            }
        }

        return compiled;
    }

    // The project file, the Directory.Build.props and .targets files above it up to the repository root, and the files they import,
    // recursively.
    private static IEnumerable<string> ProjectFiles(string project, HashSet<string> seen)
    {
        var pending = new Stack<string>([project, .. DirectoryBuildProps(project)]);
        while (pending.Count != 0)
        {
            var file = Normalize(pending.Pop());
            if (!seen.Add(file) || !File.Exists(file))
                continue;

            yield return file;
            foreach (var import in XDocument.Load(file).Descendants().Where(element => element.Name.LocalName == "Import"))
            {
                var path = ResolveThisFileDirectory((string?)import.Attribute("Project") ?? string.Empty, file);
                if (!path.Contains("$(", StringComparison.Ordinal))
                    pending.Push(Path.IsPathRooted(path) ? path : Path.Join(Path.GetDirectoryName(file), path));
            }
        }
    }

    private static IEnumerable<string> DirectoryBuildProps(string project)
    {
        var root = Normalize(RepositoryFiles.Root.FullName);
        for (var directory = Path.GetDirectoryName(project); directory is not null && directory.StartsWith(root, StringComparison.OrdinalIgnoreCase); directory = Path.GetDirectoryName(directory))
        {
            foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                var file = Path.Join(directory, name);
                if (File.Exists(file))
                    yield return file;
            }
        }
    }

    private static IEnumerable<string> Items(string file, string itemType)
        => XDocument.Load(file).Descendants()
            .Where(element => element.Name.LocalName == itemType)
            .Select(element => (string?)element.Attribute("Include"))
            .OfType<string>()
            .SelectMany(include => include.Split(';'))
            .Where(include => include.Length != 0);

    // An item's path: $(MSBuildThisFileDirectory) is the declaring file's folder; any other relative path is the project's. Null when
    // another property is left in it.
    private static string? ItemPath(string include, string declaringFile, string projectDirectory)
    {
        var path = ResolveThisFileDirectory(include, declaringFile);
        if (path.Contains("$(", StringComparison.Ordinal))
            return null;

        path = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        return Path.IsPathRooted(path) ? path : Path.Join(projectDirectory, path);
    }

    // A Compile item's folder: the folder of the part before its first wildcard (Polyfills\Path*.cs is Polyfills), recursive with **.
    private static (string Folder, bool Recursive) CompiledFolder(string include, string declaringFile, string projectDirectory)
    {
        var path = ResolveThisFileDirectory(include, declaringFile).Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var wildcard = path.IndexOfAny(Wildcard);
        var recursive = path.Contains("**", StringComparison.Ordinal);
        var directory = wildcard == 0 ? string.Empty : Path.GetDirectoryName(wildcard > 0 ? path.Substring(0, wildcard) : path) ?? string.Empty;
        var full = Path.IsPathRooted(directory) ? directory : Path.Join(projectDirectory, directory);
        return (Normalize(full), recursive);
    }

    private static string ResolveThisFileDirectory(string path, string declaringFile)
        => path.Replace("$(MSBuildThisFileDirectory)", Path.GetDirectoryName(declaringFile) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string Normalize(string path)
        => Path.GetFullPath(path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)).TrimEnd(Path.DirectorySeparatorChar);
}
