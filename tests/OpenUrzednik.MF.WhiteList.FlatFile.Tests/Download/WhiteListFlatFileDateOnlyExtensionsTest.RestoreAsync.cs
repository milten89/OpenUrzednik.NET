#if NET
using NSubstitute;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task RestoreAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var sut = CreateRefresher(out var store);

        // Act
        var result = await sut.RestoreAsync(new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.Day.ShouldBe(StoredDay);
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.HotStore);
        var call = store.ReceivedCalls().First(c => c.GetMethodInfo().Name == nameof(IWhiteListFlatFileStore.GetDayAsync));
        var day = (DateTime)call.GetArguments()[0]!;
        day.ShouldBe(new DateTime(2019, 11, 21));
        day.Kind.ShouldBe(DateTimeKind.Unspecified);
        call.GetArguments()[1].ShouldBe(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void RestoreAsync_NullRefresher_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((WhiteListFlatFileRefresher)null!).RestoreAsync(new DateOnly(2019, 11, 21)); })
            .ParamName.ShouldBe("refresher");
    }
}
#endif
