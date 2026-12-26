using NSubstitute;

using OpenUrzednik.Core;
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
        var store = StoreCompletingLater(laterCall, WhiteListFlatFileMatch.None, WhiteListFlatFileMatch.Active(0));
        var sut = CreateSut(store);
        Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>>? check = null;

        // Act
        var posts = await CountingSynchronizationContext.CountPostsAsync(
            () => check = sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token));

        // Assert
        posts.ShouldBe(0);
        (await check!).Value.VirtualAccount.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CheckNipAsync_InASynchronizationContext_NeverResumesOnIt(int laterCall)
    {
        // Arrange
        var store = StoreCompletingLater(laterCall, WhiteListFlatFileMatch.Exempt(0));
        var sut = CreateSut(store);
        Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>>? check = null;

        // Act
        var posts = await CountingSynchronizationContext.CountPostsAsync(() => check = sut.CheckNipAsync("1810004094", Day, Token));

        // Assert
        posts.ShouldBe(0);
        (await check!).Value.VatStatus.ShouldBe(VatStatus.Exempt);
    }

    // A store whose call number laterCall (0 = GetDayAsync, then each FindAsync) completes on the thread pool after a delay, and every
    // other call at once.
    private static IWhiteListFlatFileStore StoreCompletingLater(int laterCall, params WhiteListFlatFileMatch[] matches)
    {
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(_ => Answer(laterCall == 0, OpenUrzednikResult.Success(DayInfo)));
        var calls = 0;
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                calls++;
                return Answer(laterCall == calls, OpenUrzednikResult.Success(matches[calls - 1]));
            });
        return store;
    }

    private static Task<T> Answer<T>(bool later, T value)
        => later
            ? Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Token).ConfigureAwait(false);
                return value;
            })
            : Task.FromResult(value);
}
