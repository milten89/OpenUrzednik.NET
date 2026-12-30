#if NET
using NSubstitute;

using OpenUrzednik.Core;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    private static readonly WhiteListFlatFileRefreshResult Refreshed =
        new(new WhiteListFlatFileDayInfo(new DateTime(2019, 11, 21), 5000, [], 1, 2), WhiteListFlatFileRefreshSource.HotStore, [], replacedDamagedArchive: false,
            damagedBlockCount: 0);

    [Fact]
    public async Task RefreshAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var refresher = Substitute.For<IWhiteListFlatFileRefresher>();
        refresher.RefreshAsync(new DateTime(2019, 11, 21), TestContext.Current.CancellationToken).Returns(OpenUrzednikResult.Success(Refreshed));

        // Act
        var result = await refresher.RefreshAsync(new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBeSameAs(Refreshed);
        ((DateTime)refresher.ReceivedCalls().ShouldHaveSingleItem().GetArguments()[0]!).Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public void RefreshAsync_NullRefresher_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((IWhiteListFlatFileRefresher)null!).RefreshAsync(new DateOnly(2019, 11, 21)); })
            .ParamName.ShouldBe("refresher");
    }
}
#endif
