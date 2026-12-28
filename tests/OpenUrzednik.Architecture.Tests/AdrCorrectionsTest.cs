using System.Globalization;
using System.Text.RegularExpressions;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0022: an accepted ADR is corrected in place until a release ships it, with a dated line under `Corrections before release`.
// The lines are a history, so each is added at the end, with a date not before the line above it (#446: a line landed out of order).
public class AdrCorrectionsTest
{
    private static readonly Regex Heading = new(@"^#{1,6}\s+Corrections before release\s*$", RegexOptions.CultureInvariant, RegexTimeouts.Default);

    private static readonly Regex AnyHeading = new(@"^#{1,6}\s", RegexOptions.CultureInvariant, RegexTimeouts.Default);

    private static readonly Regex Entry = new(@"^\*\s+(?<date>\d{4}-\d{2}-\d{2})\b", RegexOptions.CultureInvariant, RegexTimeouts.Default);

    [Fact]
    public void CorrectionLines_Always_AreInDateOrder()
    {
        // Arrange
        var adrs = new DirectoryInfo(RepositoryFiles.PathOf("docs/adr")).EnumerateFiles("*.md")
            .Where(file => file.Name != "README.md" && char.IsDigit(file.Name[0]))
            .ToList();

        // Act
        var violations = adrs.SelectMany(file => OutOfOrder(RepositoryFiles.Relative(file), File.ReadAllLines(file.FullName))).ToList();

        // Assert
        adrs.ShouldNotBeEmpty("no ADR found in docs/adr: the detection broke");
        violations.ShouldBeEmpty("the dated lines under `Corrections before release` are in date order, oldest first (ADR-0022): move the line "
            + "to where its date belongs, or correct its date");
    }

    [Fact]
    public void OutOfOrder_ALineBeforeItsPredecessorsDate_IsReportedWithItsLine()
    {
        // Arrange
        string[] lines =
        [
            "### Corrections before release",
            "",
            "* 2026-12-12 · #321 · First.",
            "* 2026-12-27 · #446 · Second.",
            "* 2026-12-13 · #446 · Third, out of order.",
            "* 2026-12-27 · #556 · Fourth, same day as the second.",
            "",
            "### Next section",
            "* 2020-01-01 · not a correction.",
        ];

        // Act
        var violations = OutOfOrder("docs/adr/0001-x.md", lines);

        // Assert
        violations.ShouldBe(["docs/adr/0001-x.md:5 is dated 2026-12-13, before the line above it (2026-12-27)"]);
    }

    private static List<string> OutOfOrder(string path, string[] lines)
    {
        var violations = new List<string>();
        var inSection = false;
        DateTime? previous = null;
        for (var i = 0; i < lines.Length; i++)
        {
            if (AnyHeading.IsMatch(lines[i]))
            {
                inSection = Heading.IsMatch(lines[i]);
                previous = null;
                continue;
            }

            var entry = Entry.Match(lines[i]);
            if (!inSection || !entry.Success)
                continue;

            var date = DateTime.ParseExact(entry.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (date < previous)
            {
                violations.Add(Invariant(
                    $"{path}:{i + 1} is dated {entry.Groups["date"].Value}, before the line above it ({previous:yyyy-MM-dd})"));
            }
            else
            {
                previous = date;
            }
        }

        return violations;
    }
}
