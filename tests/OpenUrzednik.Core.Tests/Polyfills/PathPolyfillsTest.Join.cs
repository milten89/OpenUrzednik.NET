using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

// src/Polyfills' Path.Join for .NET Framework and netstandard2.0. The tests run on every target, so on .NET they pin the
// behaviour the polyfill copies.
public partial class PathPolyfillsTest
{
    private static readonly char Separator = Path.DirectorySeparatorChar;

    [Fact]
    public void Join_TwoParts_PutsOneSeparatorBetweenThem()
    {
        // Act
        var joined = Path.Join("a", "b");

        // Assert
        joined.ShouldBe($"a{Separator}b");
    }

    [Fact]
    public void Join_PartEndsOrStartsWithASeparator_AddsNoSecondOne()
    {
        // Act
        var afterEnd = Path.Join($"a{Separator}", "b");
        var beforeStart = Path.Join("a", $"{Separator}b");
        var altSeparator = Path.Join("a/", "b");

        // Assert
        afterEnd.ShouldBe($"a{Separator}b");
        beforeStart.ShouldBe($"a{Separator}b");
        altSeparator.ShouldBe("a/b");
    }

    [Fact]
    public void Join_RootedLaterPart_KeepsTheEarlierParts()
    {
        // Arrange
        var rooted = Path.GetTempPath();

        // Act
        var joined = Path.Join("base", rooted);

        // Assert
        joined.ShouldStartWith("base");
        joined.ShouldEndWith(rooted);
    }

    [Fact]
    public void Join_NullOrEmptyParts_SkipsThem()
    {
        // Act
        var joined = Path.Join(null, "a", string.Empty, "b");
        var nothing = Path.Join(null, string.Empty);

        // Assert
        joined.ShouldBe($"a{Separator}b");
        nothing.ShouldBe(string.Empty);
    }

    [Fact]
    public void Join_ThreeAndFiveParts_JoinsEveryPart()
    {
        // Act
        var three = Path.Join("a", "b", "c");
        var five = Path.Join("a", "b", "c", "d", "e");

        // Assert
        three.ShouldBe($"a{Separator}b{Separator}c");
        five.ShouldBe($"a{Separator}b{Separator}c{Separator}d{Separator}e");
    }
}
