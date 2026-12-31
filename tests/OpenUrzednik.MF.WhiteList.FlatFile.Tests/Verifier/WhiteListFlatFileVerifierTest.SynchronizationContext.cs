using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

// Library code awaits with ConfigureAwait(false): a check started on a UI or ASP.NET (.NET Framework) context never resumes on it. Each
// case lets one store call complete later and every earlier one at once, so the check is still on the context when it awaits that call.
public sealed partial class WhiteListFlatFileVerifierTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CheckNipBankAccountAsync_InASynchronizationContext_NeverResumesOnIt(int laterCall)
    {
        // Arrange: a miss, then a hit through the mask.
        var schedule = new YieldSchedule(laterCall + 1);
        var store = StoreCompletingLater(schedule, WhiteListFlatFileMatch.None, WhiteListFlatFileMatch.Active(0));
        var sut = CreateSut(store);
        Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>>? check = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(
            () => check = sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        (await check!).Value.VirtualAccount.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CheckNipAsync_InASynchronizationContext_NeverResumesOnIt(int laterCall)
    {
        // Arrange
        var schedule = new YieldSchedule(laterCall + 1);
        var store = StoreCompletingLater(schedule, WhiteListFlatFileMatch.Exempt(0));
        var sut = CreateSut(store);
        Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>>? check = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => check = sut.CheckNipAsync("1810004094", Day, Token), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        (await check!).Value.VatStatus.ShouldBe(VatStatus.Exempt);
    }

    // A store whose calls count on the schedule (1 = GetDayAsync, then each FindAsync): the scheduled one completes on the thread pool
    // once the schedule is released, every other one at once.
    private static IWhiteListFlatFileStore StoreCompletingLater(YieldSchedule schedule, params WhiteListFlatFileMatch[] matches)
    {
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(_ => Answer(schedule, OpenUrzednikResult.Success(DayInfo)));
        var calls = 0;
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                calls++;
                return Answer(schedule, OpenUrzednikResult.Success(matches[calls - 1]));
            });
        return store;
    }

    private static async Task<T> Answer<T>(YieldSchedule schedule, T value)
    {
        await Late.Call(schedule, Token).ConfigureAwait(false);
        return value;
    }
}
