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

    [Fact]
    public async Task GetDayAsync_DiskStoresFirstCheckInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: a built-in store's call goes through a path of its own (#631); its check of the file ends once the schedule is released.
        var schedule = new YieldSchedule(0);
        var sut = CreateSut(await DiskStoreCheckingLaterAsync(schedule));
        var span = CheckSpan();
        Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>>? info = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => info = NotCompleted(sut.GetDayAsync("Check", ArchiveFixtures.Day, span, Token)), schedule);

        // Assert
        posts.ShouldBe(0);
        (await info!).Value.ShouldBe(DayInfo);
    }

    [Fact]
    public async Task FindAsync_DiskStoresFirstCheckInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: as above.
        var schedule = new YieldSchedule(0);
        var sut = CreateSut(await DiskStoreCheckingLaterAsync(schedule));
        var span = CheckSpan();
        Task<OpenUrzednikResult<WhiteListFlatFileMatch>>? found = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(
            () => found = NotCompleted(sut.FindAsync("Check", ArchiveFixtures.Day, MissingHash, span, Token)), schedule);

        // Assert
        posts.ShouldBe(0);
        (await found!).Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    // The ministry's test day in a disk store whose first check of the file ends once the schedule is released.
    private async Task<IWhiteListFlatFileStore> DiskStoreCheckingLaterAsync(YieldSchedule schedule)
    {
        var store = await MinistryStoreAsync("disk");
        store.ShouldBeOfType<WhiteListFlatFileDiskStore>().Days.AfterMapping = (_, _) => schedule.Released;
        return store;
    }

    // The call returned before the store answered, so its await suspended on the context.
    private static Task<T> NotCompleted<T>(Task<T> call)
    {
        call.IsCompleted.ShouldBeFalse();
        return call;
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
