using System.Text.RegularExpressions;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// .claude/rules/packaging-and-ci.md: the rulesets require status checks by job name. docs/GITHUB-SETUP.md lists each ruleset's
// required checks in its "Required status checks" row; this test fails when a workflow no longer produces one of them (a renamed
// job, a changed matrix), so the rename and the ruleset update land together. The rulesets themselves can't be read here: when
// a ruleset changes, update its row. It also checks that a workflow triggered by label events never cancels runs (#417).
// A job's check name is its `name:` (or its key without one), with ${{ matrix.<key> }} expanded to each value of that key in the
// job's matrix (an inline list `key: [a, b]` or `- key: value` entries of include; the matrix is read up to an exclude list).
public class RequiredChecksTest
{
    [Fact]
    public void RequiredCheck_Always_IsTheNameOfAWorkflowJob()
    {
        // Arrange
        var required = RequiredChecks(RepositoryFiles.Read("docs/GITHUB-SETUP.md")).ToList();
        var produced = new DirectoryInfo(RepositoryFiles.PathOf(".github/workflows")).EnumerateFiles().Where(file => file.Extension is ".yml" or ".yaml")
            .SelectMany(file => CheckNames(File.ReadAllText(file.FullName)))
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var missing = required.Where(check => !produced.Contains(check)).Distinct().ToList();

        // Assert
        required.ShouldNotBeEmpty("no \"Required status checks\" row found in docs/GITHUB-SETUP.md");
        produced.ShouldContain("format", "the job names of the workflows weren't read: the detection broke");
        missing.ShouldBeEmpty("no workflow job has this name: rename the job back, or update the ruleset and its row in docs/GITHUB-SETUP.md");
    }

    // #417: opening a PR with a label fires `opened` and `labeled` for the same commit. A workflow triggered by label events that
    // cancels in-progress runs always leaves one cancelled run, which the PR shows as a failed check. Cancelling outdated runs
    // of a push is fine; label events don't make a run outdated.
    [Fact]
    public void LabelTriggeredWorkflow_Always_KeepsRunsInProgress()
    {
        // Arrange
        var workflows = new DirectoryInfo(RepositoryFiles.PathOf(".github/workflows")).EnumerateFiles().Where(file => file.Extension is ".yml" or ".yaml")
            .Select(file => (path: RepositoryFiles.Relative(file), text: File.ReadAllText(file.FullName)))
            .Where(workflow => LabelTrigger.IsMatch(workflow.text))
            .ToList();

        // Act
        var violations = workflows
            .Where(workflow => Regex.IsMatch(workflow.text, @"^[ \t]*cancel-in-progress:[ \t]*(?!false[ \t]*(#.*)?\r?$)\S", RegexOptions.Multiline, RegexTimeouts.Default))
            .Select(workflow => workflow.path)
            .ToList();

        // Assert
        workflows.ShouldNotBeEmpty("no label-triggered workflow found: the detection broke");
        violations.ShouldBeEmpty("set cancel-in-progress: false: a label event runs again for the same commit, and the cancelled run shows as a failed check");
    }

    // A `types:` flow list naming labeled or unlabeled, or such an item of a block list (`- labeled`).
    private static readonly Regex LabelTrigger = new(@"^[ \t]*types:[^\n#]*\b(un)?labeled\b|^[ \t]*-[ \t]*['""]?(un)?labeled\b",
        RegexOptions.Multiline | RegexOptions.CultureInvariant, RegexTimeouts.Default);

    // The backticked names in the last cell of every table row that starts with "| Required status checks".
    private static IEnumerable<string> RequiredChecks(string setup) => setup.Split('\n')
        .Where(line => line.StartsWith("| Required status checks", StringComparison.Ordinal))
        .SelectMany(line => Regex.Matches(line.TrimEnd('\r', ' ', '|').Split('|').Last(), "`([^`]+)`", RegexOptions.None, RegexTimeouts.Default).Cast<Match>().Select(match => match.Groups[1].Value));

    private static IEnumerable<string> CheckNames(string workflow)
        => Jobs(workflow).SelectMany(job => JobCheckNames(job.Key, job.Lines));

    // The jobs under `jobs:`: each one's key and its lines, up to the next job or the next top-level key.
    private static IEnumerable<(string Key, List<string> Lines)> Jobs(string workflow)
    {
        var lines = workflow.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var jobs = lines.FindIndex(line => Regex.IsMatch(line, @"^jobs:[ \t]*(#.*)?$"));
        if (jobs < 0)
            yield break;

        var job = new List<string>();
        string? key = null;
        foreach (var line in lines.Skip(jobs + 1).Append(string.Empty).Append("end:"))
        {
            var jobKey = Regex.Match(line, @"^  (?<key>[A-Za-z0-9_-]+):[ \t]*(#.*)?$");
            var topLevel = line.Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#');
            if (!jobKey.Success && !topLevel)
            {
                job.Add(line);
                continue;
            }

            if (key is not null)
                yield return (key, [.. job]);

            if (topLevel)
                yield break;
            key = jobKey.Groups["key"].Value;
            job.Clear();
        }
    }

    private static IEnumerable<string> JobCheckNames(string key, List<string> job)
    {
        var nameLine = job.Select(line => Regex.Match(line, @"^    name:[ \t]*(?<name>.+?)[ \t]*$", RegexOptions.None, RegexTimeouts.Default)).FirstOrDefault(match => match.Success);
        var name = nameLine is null ? key : nameLine.Groups["name"].Value.Trim('\'', '"');
        var placeholder = Regex.Match(name, @"\$\{\{\s*matrix\.(?<key>[A-Za-z0-9_-]+)\s*\}\}", RegexOptions.None, RegexTimeouts.Default);
        if (!placeholder.Success)
            return [name];

        var matrixKey = placeholder.Groups["key"].Value;
        var matrix = MatrixLines(job).ToList();
        var values = matrix
            .Select(line => Regex.Match(line, $@"^[ \t]+{Regex.Escape(matrixKey)}:[ \t]*\[(?<values>[^\]]*)\]", RegexOptions.None, RegexTimeouts.Default))
            .Where(match => match.Success)
            .SelectMany(match => match.Groups["values"].Value.Split(','))
            .Concat(matrix
                .Select(line => Regex.Match(line, $@"^[ \t]+-[ \t]+{Regex.Escape(matrixKey)}:[ \t]*(?<value>[^#]+?)[ \t]*(#.*)?$", RegexOptions.None, RegexTimeouts.Default))
                .Where(match => match.Success)
                .Select(match => match.Groups["value"].Value))
            .Select(value => value.Trim().Trim('\'', '"'))
            .Where(value => value.Length > 0);
        return values.Select(value => name.Replace(placeholder.Value, value, StringComparison.Ordinal));
    }

    // The lines of the job's `matrix:` mapping: every line after it that is indented deeper, so the steps' `- name:` lines don't count.
    private static IEnumerable<string> MatrixLines(List<string> job)
    {
        var start = job.FindIndex(line => Regex.IsMatch(line, @"^[ \t]*matrix:[ \t]*(#.*)?$"));
        if (start < 0)
            yield break;
        var indent = Indent(job[start]);
        foreach (var line in job.Skip(start + 1))
        {
            // An exclude list removes combinations: its entries produce no check.
            if (Regex.IsMatch(line, @"^[ \t]+exclude:[ \t]*(#.*)?$")
                || (line.Trim().Length > 0 && !line.TrimStart().StartsWith('#') && Indent(line) <= indent))
                yield break;
            yield return line;
        }
    }

    private static int Indent(string line) => line.Length - line.TrimStart(' ', '\t').Length;
}
