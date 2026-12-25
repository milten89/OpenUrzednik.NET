namespace OpenUrzednik.IntegrationTests.Nbp;

/// <summary>
/// Response bodies captured from the real NBP API, stored in <c>Nbp/Fixtures</c>.
/// </summary>
internal static class NbpFixtures
{
    public static string Load(string name)
        // codeql[cs/path-combine] Every part after AppContext.BaseDirectory is a constant folder name or a fixture name the tests pass as a literal; none is rooted.
        => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Nbp", "Fixtures", name));
}
