#if NET
using NSubstitute;

using OpenUrzednik.Core;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task RestoreAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var refresher = Substitute.For<IWhiteListFlatFileRefresher>();
        refresher.RestoreAsync(new DateTime(2019, 11, 21), TestContext.Current.CancellationToken).Returns(OpenUrzednikResult.Success(Refreshed));

        // Act
        var result = await refresher.RestoreAsync(new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBeSameAs(Refreshed);
        ((DateTime)refresher.ReceivedCalls().ShouldHaveSingleItem().GetArguments()[0]!).Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public void RestoreAsync_NullRefresher_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((IWhiteListFlatFileRefresher)null!).RestoreAsync(new DateOnly(2019, 11, 21)); })
            .ParamName.ShouldBe("refresher");
    }
}
#endif
