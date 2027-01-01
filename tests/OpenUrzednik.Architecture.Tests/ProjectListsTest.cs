using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// The lists a new project must join (/new-provider, .claude/rules/packaging-and-ci.md): a src/ project missing from one isn't published,
// trimmed, mutated or checked, and nothing else fails. Projects are compared by name: the file name without .csproj.
public class ProjectListsTest
{
    private static readonly string[] RepositoryFolders = ["src", "tests", "samples", "benchmarks"];

    private static readonly Lazy<XDocument> AotSmoke = new(() => XDocument.Parse(RepositoryFiles.Read("tests/OpenUrzednik.AotSmoke/OpenUrzednik.AotSmoke.csproj")));

    private static readonly Lazy<List<string>> SrcProjects = new(() => RepositoryFiles.Projects("src").Select(Name).OrderBy(n => n, StringComparer.Ordinal).ToList());

    // The src/ projects of OpenUrzednik.Packages.slnf, by repository-relative path.
    private static readonly Lazy<List<string>> FilterProjects = new(() =>
    {
        using var filter = JsonDocument.Parse(RepositoryFiles.Read("OpenUrzednik.Packages.slnf"));
        using var projects = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray();
        return projects.Select(project => project.GetString()!.Replace('\\', '/')).ToList();
    });

    // The packages of OpenUrzednik.Packages.slnf: every project that packs, and every one that stays unpackable until the release its
    // OpenUrzednikPackableFromRelease names, when /prepare-release makes it packable (#632).
    private static readonly Lazy<List<string>> PackageProjects = new(() => FilterProjects.Value
        .Where(path => !NotPackable(RepositoryFiles.Read(path)) || PackableFromRelease(RepositoryFiles.Read(path)).Success)
        .Select(Name)
        .OrderBy(name => name, StringComparer.Ordinal)
        .ToList());

    [Fact]
    public void SrcProject_Always_IsInThePackagesSolutionFilter()
    {
        // Arrange
        using var filter = JsonDocument.Parse(RepositoryFiles.Read("OpenUrzednik.Packages.slnf"));
        using var projects = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray();
        var listed = projects.Select(p => Name(p.GetString()!));

        // Act & Assert
        Missing(listed).ShouldBeEmpty("add it to OpenUrzednik.Packages.slnf, or it isn't packed and published");
    }

    [Fact]
    public void SrcProject_Always_IsReferencedByTheAotSmokeApp()
    {
        // Act & Assert
        Missing(Includes(AotSmoke.Value, "ProjectReference").Select(Name))
            .ShouldBeEmpty("add a ProjectReference to tests/OpenUrzednik.AotSmoke (ADR-0014)");
    }

    [Fact]
    public void SrcProject_Always_IsATrimmerRootOfTheAotSmokeApp()
    {
        // Act & Assert
        Missing(Includes(AotSmoke.Value, "TrimmerRootAssembly"))
            .ShouldBeEmpty("add a TrimmerRootAssembly to tests/OpenUrzednik.AotSmoke, so every type is trimmed and AOT-analyzed (ADR-0014)");
    }

    [Fact]
    public void SrcProject_Always_IsMutatedByAShard()
    {
        // Arrange: the shards tests/Mutation/run.py knows (shards.json), each through its Stryker config's project.
        using var shards = JsonDocument.Parse(RepositoryFiles.Read("tests/Mutation/shards.json"));
        using var shardList = shards.RootElement.GetProperty("shards").EnumerateObject();
        var mutated = shardList
            .Select(shard => ConfigProject(shard.Value.GetProperty("config").GetString()!))
            .ToList();

        // Act & Assert
        Missing(mutated).ShouldBeEmpty("add a Stryker shard for it (tests/Mutation, ADR-0028; /stryker)");
    }

    [Fact]
    public void SrcProject_Always_IsReferencedByTheArchitectureTests()
    {
        // Arrange
        var tests = XDocument.Parse(RepositoryFiles.Read("tests/OpenUrzednik.Architecture.Tests/OpenUrzednik.Architecture.Tests.csproj"));

        // Act & Assert
        Missing(Includes(tests, "ProjectReference").Select(Name)).ShouldBeEmpty("add a ProjectReference here and a type of it to SrcAssemblies.All");
    }

    // An unpackable project of the solution filter names the release that makes it packable (#632): /prepare-release finds the
    // marker on the release branch of that version and removes it with IsPackable=false, and until then the lists below name the
    // package already. Without a marker it would never be published; a marker the version has reached means a release that
    // didn't ship it.
    [Fact]
    public void PackagesFilterProject_NotPackable_NamesALaterRelease()
    {
        // Arrange
        using var version = JsonDocument.Parse(RepositoryFiles.Read("version.json"));
        var building = version.RootElement.GetProperty("version").GetString()!;

        // Act
        var problems = FilterProjects.Value
            .Select(path => (Path: path, Problem: PackabilityProblem(RepositoryFiles.Read(path), building)))
            .Where(project => project.Problem is not null)
            .Select(project => project.Path + ": " + project.Problem)
            .ToList();

        // Assert
        FilterProjects.Value.ShouldNotBeEmpty("no projects found in OpenUrzednik.Packages.slnf");
        problems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0.0</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", null)]
    [InlineData("<IsPackable>False</IsPackable><OpenUrzednikPackableFromRelease>2.1.0</OpenUrzednikPackableFromRelease>", "2.0.0", null)]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>10.0.0</OpenUrzednikPackableFromRelease>", "9.1.0-preview.{height}", null)]
    [InlineData("<PackageTags>A</PackageTags>", "2.0.0-preview.{height}", null)]
    [InlineData("<IsPackable>false</IsPackable>", "2.0.0-preview.{height}", "names no release")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease></OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "isn't a version")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "isn't a version")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>v2.0.0</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "isn't a version")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0.0-preview</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "isn't a version")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease> 2.0.0</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "isn't a version")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0.0</OpenUrzednikPackableFromRelease>", "2.0.0", "has reached")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>1.9.0</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "has reached")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0.0</OpenUrzednikPackableFromRelease>", "2.0.1", "has reached")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0.0\n</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "isn't a version")]
    [InlineData("<IsPackable>false</IsPackable><OpenUrzednikPackableFromRelease>2.0.0</OpenUrzednikPackableFromRelease>", "2.0", "version.json")]
    [InlineData("<OpenUrzednikPackableFromRelease>2.0.0</OpenUrzednikPackableFromRelease>", "2.0.0-preview.{height}", "packable already")]
    public void PackabilityProblem_OnASnippet_FindsAMissingMalformedOrReachedRelease(string properties, string building, string? expected)
    {
        // Arrange
        var project = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>" + properties + "</PropertyGroup></Project>";

        // Act
        var problem = PackabilityProblem(project, building);

        // Assert
        if (expected is null)
            problem.ShouldBeNull();
        else
            problem.ShouldNotBeNull().ShouldContain(expected);
    }

    // The lists that name the packages (/new-provider, section 5 and 6) hold exactly the packages of the solution filter, those still
    // unpackable until the release their marker names included: a package missing from one isn't checked after a release, can't be
    // picked in an issue, or has no documented icon; an extra entry names a package that is never published.
    [Fact]
    public void PackageProject_Always_IsInTheReleaseCheckPackages()
    {
        // Arrange: the PACKAGES list of check_nuget.py, which /prepare-release after checks on nuget.org.
        var script = RepositoryFiles.Read(".claude/skills/prepare-release/scripts/check_nuget.py");
        var list = Regex.Match(script, @"^PACKAGES = \[(?<body>[^\]]*)\]", RegexOptions.Multiline, RegexTimeouts.Default);
        var listed = Regex.Matches(list.Groups["body"].Value, "\"(?<id>[^\"]+)\"", RegexOptions.None, RegexTimeouts.Default)
            .Cast<Match>()
            .Select(match => match.Groups["id"].Value);

        // Act & Assert
        list.Success.ShouldBeTrue("no PACKAGES list found in check_nuget.py");
        Difference(listed).ShouldBeEmpty("list exactly the packages of OpenUrzednik.Packages.slnf in PACKAGES of check_nuget.py");
    }

    [Theory]
    [InlineData(".github/ISSUE_TEMPLATE/bug_report.yml")]
    [InlineData(".github/ISSUE_TEMPLATE/feature_request.yml")]
    [InlineData(".github/ISSUE_TEMPLATE/0-question.yml")]
    public void PackageProject_Always_IsInTheIssueFormPackageDropdown(string form)
    {
        // Act
        var listed = PackageDropdown(RepositoryFiles.Read(form)).Where(option => option.StartsWith("OpenUrzednik.", StringComparison.Ordinal)).ToList();

        // Assert
        listed.ShouldNotBeEmpty($"no package dropdown (id: package) found in {form}");
        Difference(listed).ShouldBeEmpty($"list exactly the packages of OpenUrzednik.Packages.slnf in the package dropdown of {form}");
    }

    [Fact]
    public void PackageProject_Always_IsInTheBrandingIconTable()
    {
        // Arrange
        var lines = RepositoryFiles.Read("assets/branding/BRANDING.md").Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var heading = lines.FindIndex(line => line.StartsWith("### Package → icon", StringComparison.Ordinal));

        // Act: the first cell of each row of the "Package → icon" table; `.X` after a full name stands for OpenUrzednik.X.
        var listed = lines.Skip(heading + 1)
            .SkipWhile(line => !line.StartsWith('|'))
            .TakeWhile(line => line.StartsWith('|'))
            .Skip(2)
            .SelectMany(row => Regex.Matches(row.Split('|')[1], "`(?<name>[^`]+)`", RegexOptions.None, RegexTimeouts.Default).Cast<Match>())
            .Select(match => match.Groups["name"].Value)
            .Select(name => name.StartsWith('.') ? "OpenUrzednik" + name : name)
            .ToList();

        // Assert
        heading.ShouldBeGreaterThanOrEqualTo(0, "no \"Package → icon\" heading found in BRANDING.md");
        Difference(listed).ShouldBeEmpty("list exactly the packages of OpenUrzednik.Packages.slnf in the Package → icon table of BRANDING.md");
    }

    [Fact]
    public void Project_InSrcTestsSamplesOrBenchmarks_IsInTheSolution()
    {
        // Arrange
        var solution = XDocument.Parse(RepositoryFiles.Read("OpenUrzednik.slnx"));
        var listed = solution.Descendants("Project").Select(project => (string?)project.Attribute("Path")).OfType<string>()
            .Select(path => path.Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var missing = RepositoryFolders
            .SelectMany(RepositoryFiles.Projects)
            .Select(RepositoryFiles.Relative)
            .Where(path => !listed.Contains(path))
            .ToList();

        // Assert
        missing.ShouldBeEmpty("add it to OpenUrzednik.slnx, or CI never builds or tests it");
    }

    [Fact]
    public void Shard_Always_RunsInTheMutationWorkflow()
    {
        // Arrange
        using var shards = JsonDocument.Parse(RepositoryFiles.Read("tests/Mutation/shards.json"));
        using var shardList = shards.RootElement.GetProperty("shards").EnumerateObject();
        var defined = shardList.Select(shard => shard.Name).ToList();
        // A plain, quoted or flow-sequence value: `a b`, "a b", [a, b].
        var inMatrix = MatrixLines(RepositoryFiles.Read(".github/workflows/mutation.yml"))
            .Select(line => Regex.Match(line, @"^[ \t]*(?:-[ \t]+)?shards:[ \t]*(?<names>[^#]*)"))
            .Where(match => match.Success)
            .SelectMany(match => match.Groups["names"].Value.Split([' ', '\t', ',', '"', '\'', '[', ']'], StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var missing = defined.Where(shard => !inMatrix.Contains(shard)).ToList();

        // Assert
        defined.ShouldNotBeEmpty("no shard found in tests/Mutation/shards.json");
        missing.ShouldBeEmpty("add it to a shards: line of the mutation.yml matrix, or it never runs");
    }

    // ADR-0028: a project split into several shards along its folders gates each file in exactly one of them. A file strict in none
    // (a new folder no shard's strict globs name) would lose its gate unnoticed; a file strict in two would be gated twice, and the
    // split would no longer follow folders. Polyfills/ and Dto/ aren't mutated (ADR-0028), so they need no shard.
    [Fact]
    public void SplitProject_Always_HasEachFileStrictInOneShard()
    {
        // Arrange: the shards of each workdir that has more than one, with their strict globs.
        using var shards = JsonDocument.Parse(RepositoryFiles.Read("tests/Mutation/shards.json"));
        using var shardList = shards.RootElement.GetProperty("shards").EnumerateObject();
        var groups = shardList
            .Select(shard => (
                Name: shard.Name,
                Workdir: shard.Value.GetProperty("workdir").GetString()!,
                Strict: StrictGlobs(shard.Value)))
            .GroupBy(shard => shard.Workdir, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .ToList();

        // Act
        var files = groups
            .SelectMany(group => SourceFiles(group.Key)
                .Where(file => !Regex.IsMatch(file, "/(Polyfills|Dto)/"))
                .Select(file => (
                    File: file,
                    Shards: group.Where(shard => shard.Strict.Exists(regex => regex.IsMatch(file))).Select(shard => shard.Name).ToList())))
            .ToList();
        var wrong = files
            .Where(file => file.Shards.Count != 1)
            .Select(file => file.File + ": " + (file.Shards.Count == 0 ? "no shard" : string.Join(", ", file.Shards)))
            .ToList();

        // Assert
        wrong.ShouldBeEmpty("give each file of a split project to exactly one shard's strict globs (ADR-0028; /stryker)");
    }

    // The repository-relative .cs files of a project folder, without bin/ and obj/.
    private static IEnumerable<string> SourceFiles(string folder)
        => new DirectoryInfo(RepositoryFiles.PathOf(folder)).EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => RepositoryFiles.Relative(file))
            .Where(file => !Regex.IsMatch(file, "/(bin|obj)/"));

    // A glob as tests/Mutation/run.py reads it: `**` crosses folders, `*` and `?` don't.
    internal static Regex GlobRegex(string glob)
    {
        var pattern = Regex.Escape(glob)
            .Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal);
        return new Regex("^" + pattern + "$", RegexOptions.CultureInvariant, RegexTimeouts.Default);
    }

    // ADR-0008: a pre-release is built when a package input changes, and its version height counts the same inputs. version.json
    // lists a directory as `dir` and nuget-pre-release.yml as `dir/**`; a file is the same in both.
    [Fact]
    public void PackageInput_Always_IsInBothVersionFiltersAndPreReleasePaths()
    {
        // Arrange
        using var version = JsonDocument.Parse(RepositoryFiles.Read("version.json"));
        using var pathFilters = version.RootElement.GetProperty("pathFilters").EnumerateArray();
        var filters = pathFilters
            .Select(filter => filter.GetString()!.TrimEnd('/'))
            .Select(filter => Directory.Exists(RepositoryFiles.PathOf(filter)) ? filter + "/**" : filter)
            .ToHashSet(StringComparer.Ordinal);
        var paths = PushPaths(RepositoryFiles.Read(".github/workflows/nuget-pre-release.yml")).ToHashSet(StringComparer.Ordinal);

        // Act
        var onlyInVersion = filters.Where(filter => !paths.Contains(filter)).ToList();
        var onlyInWorkflow = paths.Where(path => !filters.Contains(path)).ToList();

        // Assert
        filters.ShouldNotBeEmpty("no pathFilters found in version.json");
        paths.ShouldNotBeEmpty("no paths found under on.push in nuget-pre-release.yml");
        onlyInVersion.ShouldBeEmpty("add it to the paths of nuget-pre-release.yml (a directory as dir/**), or no pre-release is built when it changes");
        onlyInWorkflow.ShouldBeEmpty("add it to pathFilters in version.json (a directory as dir), or the version height misses it");
    }

    // The entries of the first `paths:` list of the workflow (on.push.paths in nuget-pre-release.yml), quotes removed.
    private static IEnumerable<string> PushPaths(string workflow)
    {
        var lines = workflow.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var start = lines.FindIndex(line => Regex.IsMatch(line, @"^[ \t]*paths:[ \t]*(#.*)?$"));
        if (start < 0)
            yield break;
        foreach (var line in lines.Skip(start + 1))
        {
            var match = Regex.Match(line, @"^[ \t]*-[ \t]+['""]?(?<path>[^'""#]+?)['""]?[ \t]*(#.*)?$", RegexOptions.None, RegexTimeouts.Default);
            if (!match.Success)
                yield break;
            yield return match.Groups["path"].Value;
        }
    }

    // The lines of the `matrix:` mapping: every line after it that is indented deeper (blank and comment lines included), so a
    // `shards:` key elsewhere in the workflow, such as a workflow_dispatch input, doesn't count.
    private static IEnumerable<string> MatrixLines(string workflow)
    {
        var lines = workflow.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var start = lines.FindIndex(line => Regex.IsMatch(line, @"^[ \t]*matrix:[ \t]*(#.*)?$"));
        if (start < 0)
            yield break;
        var indent = Indent(lines[start]);
        foreach (var line in lines.Skip(start + 1))
        {
            if (line.Trim().Length > 0 && !line.TrimStart().StartsWith('#') && Indent(line) <= indent)
                yield break;
            yield return line;
        }
    }

    private static int Indent(string line) => line.Length - line.TrimStart(' ', '\t').Length;

    // The options of the issue form's `id: package` dropdown: the list items after its `options:` line.
    private static IEnumerable<string> PackageDropdown(string form)
    {
        var lines = form.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var id = lines.FindIndex(line => Regex.IsMatch(line, @"^[ \t]*id:[ \t]*package[ \t]*$", RegexOptions.None, RegexTimeouts.Default));
        var options = id < 0 ? -1 : lines.FindIndex(id, line => Regex.IsMatch(line, @"^[ \t]*options:[ \t]*$", RegexOptions.None, RegexTimeouts.Default));
        if (options < 0)
            yield break;
        foreach (var line in lines.Skip(options + 1))
        {
            var match = Regex.Match(line, @"^[ \t]*-[ \t]+(?<option>.+?)[ \t]*$", RegexOptions.None, RegexTimeouts.Default);
            if (!match.Success)
                yield break;
            yield return match.Groups["option"].Value;
        }
    }

    // The packages a list lacks and the entries it has that aren't one, each with a reason.
    private static List<string> Difference(IEnumerable<string> listed)
    {
        var names = listed.ToHashSet(StringComparer.Ordinal);
        return PackageProjects.Value.Where(project => !names.Contains(project)).Select(project => project + ": missing")
            .Concat(names.Where(name => !PackageProjects.Value.Contains(name, StringComparer.Ordinal)).OrderBy(name => name, StringComparer.Ordinal).Select(name => name + ": not a package"))
            .ToList();
    }

    private static bool NotPackable(string project)
        => Regex.IsMatch(project, @"<IsPackable>\s*false\s*</IsPackable>", RegexOptions.IgnoreCase, RegexTimeouts.Default);

    private static Match PackableFromRelease(string project)
        => Regex.Match(project, "<OpenUrzednikPackableFromRelease>(?<version>[^<]*)</OpenUrzednikPackableFromRelease>", RegexOptions.None, RegexTimeouts.Default);

    // Why a project of the solution filter breaks the release marker rule (#632), or null: an unpackable project names the release that
    // makes it packable as X.Y.Z, above the version the branch builds (version.json's "version"; a preview of that release counts as
    // below it), and a packable one has no marker.
    private static string? PackabilityProblem(string project, string building)
    {
        var marker = PackableFromRelease(project);
        if (!NotPackable(project))
            return marker.Success ? "is packable already, but keeps its OpenUrzednikPackableFromRelease marker: /prepare-release removes both together" : null;
        if (!marker.Success)
            return "isn't packable and names no release: add <OpenUrzednikPackableFromRelease>X.Y.Z</OpenUrzednikPackableFromRelease> with the release that ships it (/prepare-release)";
        var value = marker.Groups["version"].Value;
        if (!Regex.IsMatch(value, @"^[0-9]+\.[0-9]+\.[0-9]+\z", RegexOptions.None, RegexTimeouts.Default) || !Version.TryParse(value, out var release))
            return $"OpenUrzednikPackableFromRelease '{value}' isn't a version X.Y.Z";
        var version = Regex.Match(building, @"^(?<core>[0-9]+\.[0-9]+\.[0-9]+)(?<suffix>-.*)?\z", RegexOptions.None, RegexTimeouts.Default);
        if (!version.Success)
            return $"the version '{building}' of version.json isn't X.Y.Z with an optional suffix";
        var core = Version.Parse(version.Groups["core"].Value);
        return release > core || (release == core && version.Groups["suffix"].Success)
            ? null
            : $"OpenUrzednikPackableFromRelease {value}: the version {building} has reached it, so /prepare-release of {value} should have made the project packable";
    }

    private static List<string> Missing(IEnumerable<string> listed)
    {
        var names = listed.ToHashSet(StringComparer.Ordinal);
        return SrcProjects.Value.Where(project => !names.Contains(project)).ToList();
    }

    private static IEnumerable<string> Includes(XDocument project, string item)
        => project.Descendants(item).Select(element => (string?)element.Attribute("Include")).OfType<string>();

    private static string Name(FileInfo project) => Path.GetFileNameWithoutExtension(project.Name);

    private static string Name(string path) => Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));

    // The project a shard's Stryker config mutates.
    private static string ConfigProject(string configPath)
    {
        using var config = JsonDocument.Parse(RepositoryFiles.Read(configPath));
        return Name(config.RootElement.GetProperty("stryker-config").GetProperty("project").GetString()!);
    }

    private static List<Regex> StrictGlobs(JsonElement shard)
    {
        using var strict = shard.GetProperty("strict").EnumerateArray();
        return strict.Select(glob => GlobRegex(glob.GetString()!)).ToList();
    }
}
