#if NET
using NSubstitute;

using OpenUrzednik.Core;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    private static readonly WhiteListFlatFileDayInfo StoredDay = new(new DateTime(2019, 11, 21), 5000, [], 1, 2);

    // A refresher over a hot store that already has the fixtures' day: nothing to import, no request.
    private WhiteListFlatFileRefresher CreateRefresher(out IWhiteListFlatFileStore store)
    {
        store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success(StoredDay));
        store.ListDaysAsync(Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<IReadOnlyList<DateTime>>([StoredDay.Date]));
        var archiveStore = Substitute.For<IWhiteListFlatFileArchiveStore>();
        archiveStore.ListAsync(Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<IReadOnlyList<WhiteListFlatFileArchiveInfo>>([]));
        return new WhiteListFlatFileRefresher(CreateSut(out _), store, archiveStore);
    }

    [Fact]
    public async Task RefreshAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var sut = CreateRefresher(out var store);

        // Act
        var result = await sut.RefreshAsync(new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBe(StoredDay);
        var call = store.ReceivedCalls().First(c => c.GetMethodInfo().Name == nameof(IWhiteListFlatFileStore.GetDayAsync));
        var day = (DateTime)call.GetArguments()[0]!;
        day.ShouldBe(new DateTime(2019, 11, 21));
        day.Kind.ShouldBe(DateTimeKind.Unspecified);
        call.GetArguments()[1].ShouldBe(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RestoreAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var sut = CreateRefresher(out var store);

        // Act
        var result = await sut.RestoreAsync(new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBe(StoredDay);
        var call = store.ReceivedCalls().First(c => c.GetMethodInfo().Name == nameof(IWhiteListFlatFileStore.GetDayAsync));
        var day = (DateTime)call.GetArguments()[0]!;
        day.ShouldBe(new DateTime(2019, 11, 21));
        day.Kind.ShouldBe(DateTimeKind.Unspecified);
        call.GetArguments()[1].ShouldBe(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void RefreshAsync_NullRefresher_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((WhiteListFlatFileRefresher)null!).RefreshAsync(new DateOnly(2019, 11, 21)); })
            .ParamName.ShouldBe("refresher");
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
