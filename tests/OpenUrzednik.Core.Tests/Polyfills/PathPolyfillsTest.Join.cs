// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// The test data is .NET's own Path.Join test data, ported from dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e
// (src/libraries/System.Runtime/tests/System.Runtime.Extensions.Tests/System/IO/PathTests_Join.cs), for the string overloads
// the polyfill provides. On net472 the tests run src/Polyfills/PathPolyfills.cs (TestCommon's copy); on .NET they run the BCL's
// Path.Join, so the same data pins the polyfill to .NET's behaviour.
using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class PathPolyfillsTest
{
    private static readonly string Sep = Path.DirectorySeparatorChar.ToString();

    private static readonly string AltSep = Path.AltDirectorySeparatorChar.ToString();

    public static TheoryData<string?, string> OnePath => new()
    {
        { "", "" },
        { Sep, Sep },
        { AltSep, AltSep },
        { "a", "a" },
        { null, "" },
    };

    public static TheoryData<string?, string?, string> TwoPaths => new()
    {
        { "", "", "" },
        { Sep, "", Sep },
        { AltSep, "", AltSep },
        { "", Sep, Sep },
        { "", AltSep, AltSep },
        { Sep, Sep, $"{Sep}{Sep}" },
        { AltSep, AltSep, $"{AltSep}{AltSep}" },
        { "a", "", "a" },
        { "", "a", "a" },
        { "a", "a", $"a{Sep}a" },
        { $"a{Sep}", "a", $"a{Sep}a" },
        { "a", $"{Sep}a", $"a{Sep}a" },
        { $"a{Sep}", $"{Sep}a", $"a{Sep}{Sep}a" },
        { "a", $"a{Sep}", $"a{Sep}a{Sep}" },
        { $"a{AltSep}", "a", $"a{AltSep}a" },
        { "a", $"{AltSep}a", $"a{AltSep}a" },
        { $"a{Sep}", $"{AltSep}a", $"a{Sep}{AltSep}a" },
        { $"a{AltSep}", $"{AltSep}a", $"a{AltSep}{AltSep}a" },
        { "a", $"a{AltSep}", $"a{Sep}a{AltSep}" },
        { null, null, "" },
        { null, "a", "a" },
        { "a", null, "a" },
    };

    public static TheoryData<string?, string?, string?, string> ThreePaths => new()
    {
        { "", "", "", "" },
        { Sep, Sep, Sep, $"{Sep}{Sep}{Sep}" },
        { AltSep, AltSep, AltSep, $"{AltSep}{AltSep}{AltSep}" },
        { "a", "", "", "a" },
        { "", "a", "", "a" },
        { "", "", "a", "a" },
        { "a", "", "a", $"a{Sep}a" },
        { "a", "a", "", $"a{Sep}a" },
        { "", "a", "a", $"a{Sep}a" },
        { "a", "a", "a", $"a{Sep}a{Sep}a" },
        { "a", Sep, "a", $"a{Sep}a" },
        { $"a{Sep}", "", "a", $"a{Sep}a" },
        { $"a{Sep}", "a", "", $"a{Sep}a" },
        { "", $"a{Sep}", "a", $"a{Sep}a" },
        { "a", "", $"{Sep}a", $"a{Sep}a" },
        { $"a{AltSep}", "", "a", $"a{AltSep}a" },
        { $"a{AltSep}", "a", "", $"a{AltSep}a" },
        { "", $"a{AltSep}", "a", $"a{AltSep}a" },
        { "a", "", $"{AltSep}a", $"a{AltSep}a" },
        { null, null, null, "" },
        { "a", null, null, "a" },
        { null, "a", null, "a" },
        { null, null, "a", "a" },
        { "a", null, "a", $"a{Sep}a" },
    };

    public static TheoryData<string?, string?, string?, string?, string> FourPaths => new()
    {
        { "", "", "", "", "" },
        { Sep, Sep, Sep, Sep, $"{Sep}{Sep}{Sep}{Sep}" },
        { AltSep, AltSep, AltSep, AltSep, $"{AltSep}{AltSep}{AltSep}{AltSep}" },
        { "a", "", "", "", "a" },
        { "", "a", "", "", "a" },
        { "", "", "a", "", "a" },
        { "", "", "", "a", "a" },
        { "a", "b", "", "", $"a{Sep}b" },
        { "a", "", "b", "", $"a{Sep}b" },
        { "a", "", "", "b", $"a{Sep}b" },
        { "a", "b", "c", "", $"a{Sep}b{Sep}c" },
        { "a", "b", "", "c", $"a{Sep}b{Sep}c" },
        { "a", "", "b", "c", $"a{Sep}b{Sep}c" },
        { "", "a", "b", "c", $"a{Sep}b{Sep}c" },
        { "a", "b", "c", "d", $"a{Sep}b{Sep}c{Sep}d" },
        { "a", Sep, "b", "", $"a{Sep}b" },
        { "a", Sep, "", "b", $"a{Sep}b" },
        { "a", "", Sep, "b", $"a{Sep}b" },
        { $"a{Sep}", "b", "", "", $"a{Sep}b" },
        { $"a{Sep}", "", "b", "", $"a{Sep}b" },
        { $"a{Sep}", "", "", "b", $"a{Sep}b" },
        { "", $"a{Sep}", "b", "", $"a{Sep}b" },
        { "", $"a{Sep}", "", "b", $"a{Sep}b" },
        { "", "", $"a{Sep}", "b", $"a{Sep}b" },
        { "a", $"{Sep}b", "", "", $"a{Sep}b" },
        { "a", "", $"{Sep}b", "", $"a{Sep}b" },
        { "a", "", "", $"{Sep}b", $"a{Sep}b" },
        { $"{Sep}a", "", "", "", $"{Sep}a" },
        { "", $"{Sep}a", "", "", $"{Sep}a" },
        { "", "", $"{Sep}a", "", $"{Sep}a" },
        { "", "", "", $"{Sep}a", $"{Sep}a" },
        { $"{Sep}a", "b", "", "", $"{Sep}a{Sep}b" },
        { "", $"{Sep}a", "b", "", $"{Sep}a{Sep}b" },
        { "", "", $"{Sep}a", "b", $"{Sep}a{Sep}b" },
        { $"a{Sep}", $"{Sep}b", "", "", $"a{Sep}{Sep}b" },
        { $"a{Sep}", "", $"{Sep}b", "", $"a{Sep}{Sep}b" },
        { $"a{Sep}", "", "", $"{Sep}b", $"a{Sep}{Sep}b" },
        { $"a{AltSep}", "b", "", "", $"a{AltSep}b" },
        { $"a{AltSep}", "", "b", "", $"a{AltSep}b" },
        { $"a{AltSep}", "", "", "b", $"a{AltSep}b" },
        { "", $"a{AltSep}", "b", "", $"a{AltSep}b" },
        { "", $"a{AltSep}", "", "b", $"a{AltSep}b" },
        { "", "", $"a{AltSep}", "b", $"a{AltSep}b" },
        { "a", $"{AltSep}b", "", "", $"a{AltSep}b" },
        { "a", "", $"{AltSep}b", "", $"a{AltSep}b" },
        { "a", "", "", $"{AltSep}b", $"a{AltSep}b" },
        { null, null, null, null, "" },
        { "a", null, null, null, "a" },
        { null, "a", null, null, "a" },
        { null, null, "a", null, "a" },
        { null, null, null, "a", "a" },
        { "a", null, "b", null, $"a{Sep}b" },
        { "a", null, null, "b", $"a{Sep}b" },
    };

    [Theory]
    [MemberData(nameof(TwoPaths))]
    public void Join_TwoParts_JoinsThemAsDotNetDoes(string? path1, string? path2, string expected)
    {
        // Act
        var joined = Path.Join(path1, path2);

        // Assert
        joined.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(ThreePaths))]
    public void Join_ThreeParts_JoinsThemAsDotNetDoes(string? path1, string? path2, string? path3, string expected)
    {
        // Act
        var joined = Path.Join(path1, path2, path3);

        // Assert
        joined.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(FourPaths))]
    public void Join_FourParts_JoinsThemAsDotNetDoes(string? path1, string? path2, string? path3, string? path4, string expected)
    {
        // Act
        var joined = Path.Join(path1, path2, path3, path4);

        // Assert
        joined.ShouldBe(expected);
    }

    [Fact]
    public void Join_NullArray_ThrowsArgumentNull()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => Path.Join(null!));
    }

    [Fact]
    public void Join_EmptyArray_ReturnsEmpty()
    {
        // Act
        var joined = Path.Join(Array.Empty<string?>());

        // Assert
        joined.ShouldBe(string.Empty);
    }

    [Theory]
    [MemberData(nameof(OnePath))]
    public void Join_ArrayOfOne_ReturnsThePart(string? path1, string expected)
    {
        // Act
        var joined = Path.Join([path1]);

        // Assert
        joined.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(TwoPaths))]
    public void Join_ArrayOfTwo_JoinsThemAsDotNetDoes(string? path1, string? path2, string expected)
    {
        // Act
        var joined = Path.Join([path1, path2]);

        // Assert
        joined.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(ThreePaths))]
    public void Join_ArrayOfThree_JoinsThemAsDotNetDoes(string? path1, string? path2, string? path3, string expected)
    {
        // Act
        var joined = Path.Join([path1, path2, path3]);

        // Assert
        joined.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(FourPaths))]
    public void Join_ArrayOfFour_JoinsThemAsDotNetDoes(string? path1, string? path2, string? path3, string? path4, string expected)
    {
        // Act
        var joined = Path.Join([path1, path2, path3, path4]);

        // Assert
        joined.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(FourPaths))]
    public void Join_ArrayOfEight_JoinsThemAsTwoJoinedFours(string? path1, string? path2, string? path3, string? path4, string fourJoined)
    {
        // Act
        var joined = Path.Join([path1, path2, path3, path4, path1, path2, path3, path4]);

        // Assert
        joined.ShouldBe(Path.Join(fourJoined, fourJoined));
    }

    // Not in .NET's tests: the reason Path.Combine is banned. A rooted later part is appended, never put in place of the earlier ones.
    [Fact]
    public void Join_RootedLaterPart_KeepsTheEarlierParts()
    {
        // Act
        var separatorRooted = Path.Join("base", $"{Sep}abs");
        var driveRooted = Path.Join("base", "C:x");

        // Assert
        separatorRooted.ShouldBe($"base{Sep}abs");
        driveRooted.ShouldBe($"base{Sep}C:x");
    }
}
