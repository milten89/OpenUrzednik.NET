using System.Text.Json;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// The packages the test projects restore (.claude/rules/testing.md, #426). Read from each project's obj/project.assets.json, which a
// solution restore writes (CI and check.py restore the solution first).
public class TestDependenciesTest
{
    [Fact]
    public void SystemTextJsonPackage_OnNet8_IsNotRestored()
    {
        // Arrange
        // Our net8.0 builds take no System.Text.Json package, so a .NET 8 app loads the 8.0.x built into .NET 8. A package in a
        // net8.0 test project (a higher version wins over the framework's copy) would run those tests on a copy no app uses.
        var projects = RepositoryFiles.Projects("tests").ToList();

        // Act
        var offenders = new List<string>();
        foreach (var project in projects)
        {
            var assets = new FileInfo(project.DirectoryName + Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar + "project.assets.json");
            if (!assets.Exists)
            {
                offenders.Add($"{RepositoryFiles.Relative(project)}: not restored (no obj/project.assets.json; run `dotnet restore OpenUrzednik.slnx`)");
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(assets.FullName));
            using var targets = document.RootElement.GetProperty("targets").EnumerateObject();
            foreach (var target in targets.Where(t => t.Name == "net8.0" || t.Name.StartsWith("net8.0/", StringComparison.Ordinal)))
            {
                using var libraries = target.Value.EnumerateObject();
                offenders.AddRange(libraries
                    .Where(library => library.Name.StartsWith("System.Text.Json/", StringComparison.OrdinalIgnoreCase))
                    .Select(library => $"{RepositoryFiles.Relative(project)} [{target.Name}]: {library.Name}"));
            }
        }

        // Assert
        projects.ShouldNotBeEmpty();
        offenders.Distinct().ShouldBeEmpty(
            "keep System.Text.Json packages out of net8.0 test projects, so they run on the copy built into .NET 8; "
            + "find what brings it with `dotnet nuget why <project> System.Text.Json -f net8.0` (testing.md)");
    }
}
