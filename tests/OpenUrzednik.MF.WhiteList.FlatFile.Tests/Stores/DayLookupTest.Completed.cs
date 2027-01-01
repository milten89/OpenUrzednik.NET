using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayLookupTest
{
    [Fact]
    public async Task Completed_None_ReturnsTheSameCompletedTaskEachTime()
    {
        // Arrange
        using var lookup = new SetDayLookup([], []);

        // Act
        var first = lookup.Completed(new OpenUrzednikResult<WhiteListFlatFileMatch>(WhiteListFlatFileMatch.None));
        var second = lookup.Completed(new OpenUrzednikResult<WhiteListFlatFileMatch>(WhiteListFlatFileMatch.None));

        // Assert
        second.ShouldBeSameAs(first);
        first.Status.ShouldBe(TaskStatus.RanToCompletion);
        (await first).Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task Completed_EveryCachedCandidateOfBothLists_ReturnsOneTaskOfItsOwnMatchEach()
    {
        // Arrange: None, then Active(i) and Exempt(i) for each cached candidate, so two answers sharing a slot would show.
        using var lookup = new SetDayLookup([], []);
        var matches = new List<WhiteListFlatFileMatch> { WhiteListFlatFileMatch.None };
        for (var i = 0; i < DayLookup.CachedCandidates; i++)
        {
            matches.Add(WhiteListFlatFileMatch.Active(i));
            matches.Add(WhiteListFlatFileMatch.Exempt(i));
        }

        // Act
        var first = new List<Task<OpenUrzednikResult<WhiteListFlatFileMatch>>>();
        var second = new List<Task<OpenUrzednikResult<WhiteListFlatFileMatch>>>();
        foreach (var match in matches)
            first.Add(lookup.Completed(new OpenUrzednikResult<WhiteListFlatFileMatch>(match)));
        foreach (var match in matches)
            second.Add(lookup.Completed(new OpenUrzednikResult<WhiteListFlatFileMatch>(match)));

        // Assert
        (await Task.WhenAll(first)).Select(result => result.Value).ShouldBe(matches);
        for (var i = 0; i < matches.Count; i++)
            second[i].ShouldBeSameAs(first[i], matches[i].ToString());
        first.Distinct().Count().ShouldBe(matches.Count);
    }

    [Theory]
    [InlineData(WhiteListFlatFileList.Active, 32)]
    [InlineData(WhiteListFlatFileList.Exempt, 32)]
    [InlineData(WhiteListFlatFileList.Active, 1000)]
    public async Task Completed_LaterCandidate_ReturnsANewCompletedTaskEachTime(WhiteListFlatFileList list, int candidate)
    {
        // Arrange
        using var lookup = new SetDayLookup([], []);
        var match = list == WhiteListFlatFileList.Active ? WhiteListFlatFileMatch.Active(candidate) : WhiteListFlatFileMatch.Exempt(candidate);

        // Act
        var first = lookup.Completed(new OpenUrzednikResult<WhiteListFlatFileMatch>(match));
        var second = lookup.Completed(new OpenUrzednikResult<WhiteListFlatFileMatch>(match));

        // Assert
        second.ShouldNotBeSameAs(first);
        (await first).Value.ShouldBe(match);
        (await second).Value.ShouldBe(match);
    }

    [Fact]
    public async Task Completed_Failure_ReturnsANewCompletedTaskOfTheFailure()
    {
        // Arrange
        using var lookup = new SetDayLookup([], []);
        var failure = new OpenUrzednikResult<WhiteListFlatFileMatch>(new WhiteListFlatFileBlockDamagedError("A block is damaged.", 8192));

        // Act
        var first = lookup.Completed(failure);
        var second = lookup.Completed(failure);

        // Assert
        second.ShouldNotBeSameAs(first);
        first.Status.ShouldBe(TaskStatus.RanToCompletion);
        (await first).Errors.ShouldBeSameAs(failure.Errors);
    }

    [Fact]
    public async Task Completed_SameAnswerOfAnotherDay_ReturnsThatDaysOwnTask()
    {
        // Arrange
        using var day = new SetDayLookup([], []);
        using var otherDay = new SetDayLookup([], []);
        var match = new OpenUrzednikResult<WhiteListFlatFileMatch>(WhiteListFlatFileMatch.Active(3));

        // Act
        var task = day.Completed(match);
        var otherTask = otherDay.Completed(match);

        // Assert
        otherTask.ShouldNotBeSameAs(task);
        otherDay.Completed(match).ShouldBeSameAs(otherTask);
        (await otherTask).Value.ShouldBe(WhiteListFlatFileMatch.Active(3));
    }
}
