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

    // The projects of OpenUrzednik.Packages.slnf that pack: every one without IsPackable=false.
    private static readonly Lazy<List<string>> PackableProjects = new(() =>
    {
        using var filter = JsonDocument.Parse(RepositoryFiles.Read("OpenUrzednik.Packages.slnf"));
        using var projects = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray();
        return projects
            .Select(project => project.GetString()!)
            .Where(path => !Regex.IsMatch(RepositoryFiles.Read(path), @"<IsPackable>\s*false\s*</IsPackable>", RegexOptions.IgnoreCase, RegexTimeouts.Default))
            .Select(Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    });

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

    // The lists that name the published packages (/new-provider, section 5 and 6) hold exactly the packable projects of the solution
    // filter: a package missing from one isn't checked after a release, can't be picked in an issue, or has no documented icon; an
    // extra entry names a package that isn't published.
    [Fact]
    public void PackableProject_Always_IsInTheReleaseCheckPackages()
    {
        // Arrange: the PACKAGES list of check_nuget.py, which /prepare-release after checks on nuget.org.
        var script = RepositoryFiles.Read(".claude/skills/prepare-release/scripts/check_nuget.py");
        var list = Regex.Match(script, @"^PACKAGES = \[(?<body>[^\]]*)\]", RegexOptions.Multiline, RegexTimeouts.Default);
        var listed = Regex.Matches(list.Groups["body"].Value, "\"(?<id>[^\"]+)\"", RegexOptions.None, RegexTimeouts.Default)
            .Cast<Match>()
            .Select(match => match.Groups["id"].Value);

        // Act & Assert
        list.Success.ShouldBeTrue("no PACKAGES list found in check_nuget.py");
        Difference(listed).ShouldBeEmpty("list exactly the packable projects of OpenUrzednik.Packages.slnf in PACKAGES of check_nuget.py");
    }

    [Theory]
    [InlineData(".github/ISSUE_TEMPLATE/bug_report.yml")]
    [InlineData(".github/ISSUE_TEMPLATE/feature_request.yml")]
    [InlineData(".github/ISSUE_TEMPLATE/0-question.yml")]
    public void PackableProject_Always_IsInTheIssueFormPackageDropdown(string form)
    {
        // Act
        var listed = PackageDropdown(RepositoryFiles.Read(form)).Where(option => option.StartsWith("OpenUrzednik.", StringComparison.Ordinal)).ToList();

        // Assert
        listed.ShouldNotBeEmpty($"no package dropdown (id: package) found in {form}");
        Difference(listed).ShouldBeEmpty($"list exactly the packable projects of OpenUrzednik.Packages.slnf in the package dropdown of {form}");
    }

    [Fact]
    public void PackableProject_Always_IsInTheBrandingIconTable()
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
        Difference(listed).ShouldBeEmpty("list exactly the packable projects of OpenUrzednik.Packages.slnf in the Package → icon table of BRANDING.md");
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

    // The packable projects a list lacks and the entries it has that aren't one, each with a reason.
    private static List<string> Difference(IEnumerable<string> listed)
    {
        var names = listed.ToHashSet(StringComparer.Ordinal);
        return PackableProjects.Value.Where(project => !names.Contains(project)).Select(project => project + ": missing")
            .Concat(names.Where(name => !PackableProjects.Value.Contains(name, StringComparer.Ordinal)).OrderBy(name => name, StringComparer.Ordinal).Select(name => name + ": not a packable project"))
            .ToList();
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
