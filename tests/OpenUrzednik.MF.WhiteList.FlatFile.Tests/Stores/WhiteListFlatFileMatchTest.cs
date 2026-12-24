using System.Diagnostics.CodeAnalysis;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed class WhiteListFlatFileMatchTest
{
    [Fact]
    public void Active_NegativeIndex_ThrowsArgumentOutOfRangeException()
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => WhiteListFlatFileMatch.Active(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => WhiteListFlatFileMatch.Exempt(-1));
    }

    [Fact]
    public void Equals_SameListAndCandidate_IsTrue()
    {
        // Act & Assert
        WhiteListFlatFileMatch.Exempt(2).Equals(WhiteListFlatFileMatch.Exempt(2)).ShouldBeTrue();
        (WhiteListFlatFileMatch.Exempt(2) == WhiteListFlatFileMatch.Exempt(2)).ShouldBeTrue();
        (WhiteListFlatFileMatch.Exempt(2) != WhiteListFlatFileMatch.Exempt(2)).ShouldBeFalse();
        WhiteListFlatFileMatch.Exempt(2).Equals((object)WhiteListFlatFileMatch.Exempt(2)).ShouldBeTrue();
        WhiteListFlatFileMatch.Exempt(2).GetHashCode().ShouldBe(WhiteListFlatFileMatch.Exempt(2).GetHashCode());
    }

    [Theory]
    [InlineData("Active", 1)]
    [InlineData("Exempt", 2)]
    public void Equals_ListOrCandidateDiffers_IsFalse(string list, int candidate)
    {
        // Arrange
        var other = list == "Active" ? WhiteListFlatFileMatch.Active(candidate) : WhiteListFlatFileMatch.Exempt(candidate);

        // Act & Assert
        WhiteListFlatFileMatch.Exempt(1).Equals(other).ShouldBeFalse();
        (WhiteListFlatFileMatch.Exempt(1) == other).ShouldBeFalse();
        (WhiteListFlatFileMatch.Exempt(1) != other).ShouldBeTrue();
    }

    [Fact]
    [SuppressMessage("Reliability", "CA1508:Avoid dead conditional code", Justification = "The test calls Equals with null on purpose.")]
    public void Equals_ObjectOfAnotherType_IsFalse()
    {
        // Act & Assert
        object? nothing = null;
        WhiteListFlatFileMatch.None.Equals("None").ShouldBeFalse();
        WhiteListFlatFileMatch.None.Equals(nothing).ShouldBeFalse();
    }

    [Fact]
    public void ToString_None_IsNone()
    {
        // Act & Assert
        WhiteListFlatFileMatch.None.ToString().ShouldBe("None");
    }

    [Fact]
    public void ToString_Match_NamesTheListAndCandidate()
    {
        // Act & Assert
        WhiteListFlatFileMatch.Active(0).ToString().ShouldBe("Active (candidate 0)");
        WhiteListFlatFileMatch.Exempt(12).ToString().ShouldBe("Exempt (candidate 12)");
    }
}
