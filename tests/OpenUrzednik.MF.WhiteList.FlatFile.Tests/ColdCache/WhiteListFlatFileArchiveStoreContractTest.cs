using System.Collections.ObjectModel;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

// The contract of IWhiteListFlatFileArchiveStore (ADR-0027) that every built-in archive store keeps; each store's test class derives
// from this one and runs every test here.
public abstract class WhiteListFlatFileArchiveStoreContractTest : IDisposable
{
    protected static readonly DateTime Day1 = new(2019, 11, 19);
    protected static readonly DateTime Day2 = new(2019, 11, 20);
    protected static readonly DateTime Day3 = new(2019, 11, 21);

    // Disposed in reverse order.
    protected Collection<IDisposable> Disposables { get; } = [];

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        for (var i = Disposables.Count - 1; i >= 0; i--)
            Disposables[i].Dispose();
    }

    /// <summary>A new, empty store; each call makes another one.</summary>
    protected abstract IWhiteListFlatFileArchiveStore CreateStore();

    protected static byte[] Bytes(byte seed, int length = 40)
        => Enumerable.Range(0, length).Select(i => unchecked((byte)(seed + i))).ToArray();

    protected static async Task SaveAsync(IWhiteListFlatFileArchiveStore store, DateTime day, byte[] bytes)
    {
        using var archive = new MemoryStream(bytes);
        var saved = await store.SaveAsync(day, archive, Token);
        saved.IsSuccess.ShouldBeTrue(saved.IsSuccess ? "" : saved.Errors[0].Message);
    }

    protected static async Task<byte[]> ReadAsync(IWhiteListFlatFileArchiveStore store, DateTime day)
    {
        var opened = await store.OpenAsync(day, Token);
        opened.IsSuccess.ShouldBeTrue(opened.IsSuccess ? "" : opened.Errors[0].Message);
        using var stream = opened.Value;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81_920, Token);
        return copy.ToArray();
    }

    protected static async Task ReplaceAsync(IWhiteListFlatFileArchiveStore store, DateTime day, byte[] bytes)
    {
        using var archive = new MemoryStream(bytes);
        var replaced = await store.ReplaceAsync(day, archive, Token);
        replaced.IsSuccess.ShouldBeTrue(replaced.IsSuccess ? "" : replaced.Errors[0].Message);
    }

    protected static async Task<byte[]> ReadPreviousAsync(IWhiteListFlatFileArchiveStore store, DateTime day)
    {
        var opened = await store.OpenPreviousAsync(day, Token);
        opened.IsSuccess.ShouldBeTrue(opened.IsSuccess ? "" : opened.Errors[0].Message);
        using var stream = opened.Value;
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81_920, Token);
        return copy.ToArray();
    }

    protected static async Task<IReadOnlyList<WhiteListFlatFileArchiveInfo>> ListDaysAsync(IWhiteListFlatFileArchiveStore store)
        => (await store.ListDaysAsync(Token)).Value;

    protected static CancellationToken Cancelled() => new(canceled: true);

    [Fact]
    public async Task SaveAsync_NewDay_KeepsTheBytes()
    {
        // Arrange
        var sut = CreateStore();

        // Act
        await SaveAsync(sut, Day3, Bytes(1));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(1));
        (await ListDaysAsync(sut)).ShouldBe([new WhiteListFlatFileArchiveInfo(Day3, 40)]);
    }

    [Fact]
    public async Task SaveAsync_StreamAfterItsStart_KeepsTheBytesFromThePosition()
    {
        // Arrange
        var sut = CreateStore();
        using var archive = new MemoryStream(Bytes(1));
        archive.Position = 10;

        // Act
        var result = await sut.SaveAsync(Day3, archive, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(1).AsSpan(10).ToArray());
    }

    [Fact]
    public async Task SaveAsync_DayStored_KeepsTheStoredArchiveWithoutReadingTheNewOne()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        using var unreadable = new DelegateStream(canReadFunc: () => true, readFunc: (_, _, _) => throw new InvalidOperationException("read"));

        // Act
        var result = await sut.SaveAsync(Day3, unreadable, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(1));
    }

    [Fact]
    public async Task SaveAsync_TimeOfDay_KeepsTheDayAtMidnight()
    {
        // Arrange
        var sut = CreateStore();

        // Act
        await SaveAsync(sut, new DateTime(2019, 11, 21, 15, 30, 0, DateTimeKind.Utc), Bytes(1));

        // Assert
        var listed = (await ListDaysAsync(sut)).ShouldHaveSingleItem();
        listed.Date.ShouldBe(Day3);
        listed.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        (await ReadAsync(sut, new DateTime(2019, 11, 21, 8, 0, 0))).ShouldBe(Bytes(1));
    }

    [Fact]
    public void SaveAsync_NullArchive_ThrowsSynchronously()
    {
        // Arrange
        var sut = CreateStore();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = sut.SaveAsync(Day3, null!, Token); }).ParamName.ShouldBe("archive");
    }

    [Fact]
    public void SaveAsync_UnreadableArchive_ThrowsSynchronously()
    {
        // Arrange
        var sut = CreateStore();
        using var archive = new DelegateStream(canReadFunc: () => false);

        // Act & Assert
#pragma warning disable CA2025 // The call throws before it creates a task, which is what the test checks; no task uses the stream.
        Should.Throw<ArgumentException>(() => { _ = sut.SaveAsync(Day3, archive, Token); }).ParamName.ShouldBe("archive");
#pragma warning restore CA2025
    }

    [Fact]
    public async Task SaveAsync_Cancelled_ThrowsAndKeepsNothing()
    {
        // Arrange
        var sut = CreateStore();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            using var archive = new MemoryStream(Bytes(1));
            await sut.SaveAsync(Day3, archive, Cancelled());
        });
        (await ListDaysAsync(sut)).ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAsync_MissingDay_ReturnsNotFound()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day2, Bytes(1));

        // Act
        var result = await sut.OpenAsync(Day3, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
    }

    [Fact]
    public async Task OpenAsync_Cancelled_Throws()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenAsync(Day3, Cancelled()));
    }

    [Fact]
    public async Task ListDaysAsync_NoArchive_ReturnsEmpty()
    {
        // Act
        var result = await CreateStore().ListDaysAsync(Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task ListDaysAsync_SavedInAnyOrder_ListsOldestFirstWithLengths()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day2, Bytes(1, 20));
        await SaveAsync(sut, Day3, Bytes(2, 30));
        await SaveAsync(sut, Day1, Bytes(3, 10));

        // Act
        var listed = await ListDaysAsync(sut);

        // Assert
        listed.ShouldBe([new WhiteListFlatFileArchiveInfo(Day1, 10), new WhiteListFlatFileArchiveInfo(Day2, 20), new WhiteListFlatFileArchiveInfo(Day3, 30)]);
    }

    [Fact]
    public async Task ListDaysAsync_Cancelled_Throws()
    {
        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => CreateStore().ListDaysAsync(Cancelled()));
    }

    [Fact]
    public async Task DeleteDayAsync_StoredDay_RemovesOnlyIt()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day2, Bytes(1));
        await SaveAsync(sut, Day3, Bytes(2));

        // Act
        var result = await sut.DeleteDayAsync(new DateTime(2019, 11, 21, 12, 0, 0), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await sut.OpenAsync(Day3, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
        (await ListDaysAsync(sut)).ShouldBe([new WhiteListFlatFileArchiveInfo(Day2, 40)]);
    }

    [Fact]
    public async Task DeleteDayAsync_MissingDay_ReturnsNotFound()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day2, Bytes(1));

        // Act
        var result = await sut.DeleteDayAsync(Day3, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
        (await ListDaysAsync(sut)).ShouldHaveSingleItem().Date.ShouldBe(Day2);
    }

    [Fact]
    public async Task DeleteDayAsync_OpenedBefore_ReaderKeepsReading()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        var opened = await sut.OpenAsync(Day3, Token);
        using var reader = opened.Value;

        // Act
        var result = await sut.DeleteDayAsync(Day3, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        using var copy = new MemoryStream();
        await reader.CopyToAsync(copy, 81_920, Token);
        copy.ToArray().ShouldBe(Bytes(1));
    }

    [Fact]
    public async Task DeleteDayAsync_Cancelled_ThrowsAndKeepsTheDay()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.DeleteDayAsync(Day3, Cancelled()));
        (await ListDaysAsync(sut)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task SaveAsync_AfterDelete_KeepsTheNewBytes()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        (await sut.DeleteDayAsync(Day3, Token)).IsSuccess.ShouldBeTrue();

        // Act
        await SaveAsync(sut, Day3, Bytes(9, 12));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(9, 12));
    }

    [Fact]
    public async Task ReplaceAsync_DayStored_KeepsTheOldArchiveAsThePreviousOne()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        await ReplaceAsync(sut, new DateTime(2019, 11, 21, 12, 0, 0), Bytes(2, 30));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(2, 30));
        (await ReadPreviousAsync(sut, Day3)).ShouldBe(Bytes(1));
        (await ListDaysAsync(sut)).ShouldBe([new WhiteListFlatFileArchiveInfo(Day3, 70)]);
    }

    [Fact]
    public async Task ReplaceAsync_Twice_KeepsOnlyTheLastPreviousArchive()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        await ReplaceAsync(sut, Day3, Bytes(2));

        // Act
        await ReplaceAsync(sut, Day3, Bytes(3));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(3));
        (await ReadPreviousAsync(sut, Day3)).ShouldBe(Bytes(2));
        (await ListDaysAsync(sut)).ShouldBe([new WhiteListFlatFileArchiveInfo(Day3, 80)]);
    }

    [Fact]
    public async Task ReplaceAsync_NewDay_SavesItWithoutAPreviousArchive()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day2, Bytes(1));

        // Act
        await ReplaceAsync(sut, Day3, Bytes(2));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(2));
        (await sut.OpenPreviousAsync(Day3, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
        (await ReadAsync(sut, Day2)).ShouldBe(Bytes(1));
    }

    [Fact]
    public void ReplaceAsync_NullOrUnreadableArchive_ThrowsSynchronously()
    {
        // Arrange
        var sut = CreateStore();
        using var archive = new DelegateStream(canReadFunc: () => false);

        // Act & Assert
#pragma warning disable CA2025 // The calls throw before they create a task, which is what the test checks; no task uses the stream.
        Should.Throw<ArgumentNullException>(() => { _ = sut.ReplaceAsync(Day3, null!, Token); }).ParamName.ShouldBe("archive");
        Should.Throw<ArgumentException>(() => { _ = sut.ReplaceAsync(Day3, archive, Token); }).ParamName.ShouldBe("archive");
#pragma warning restore CA2025
    }

    [Fact]
    public async Task ReplaceAsync_Cancelled_ThrowsAndKeepsTheDay()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            using var archive = new MemoryStream(Bytes(2));
            await sut.ReplaceAsync(Day3, archive, Cancelled());
        });
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(1));
        (await sut.OpenPreviousAsync(Day3, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
    }

    [Fact]
    public async Task OpenPreviousAsync_MissingDay_ReturnsNotFound()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day2, Bytes(1));

        // Act
        var result = await sut.OpenPreviousAsync(Day3, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
    }

    [Fact]
    public async Task OpenPreviousAsync_Cancelled_Throws()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        await ReplaceAsync(sut, Day3, Bytes(2));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.OpenPreviousAsync(Day3, Cancelled()));
    }

    [Fact]
    public async Task DeleteDayAsync_ReplacedDay_RemovesItsPreviousArchiveToo()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        await ReplaceAsync(sut, Day3, Bytes(2));

        // Act
        var result = await sut.DeleteDayAsync(Day3, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await sut.OpenAsync(Day3, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
        (await sut.OpenPreviousAsync(Day3, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
        (await ListDaysAsync(sut)).ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveAsync_ReplacedDay_KeepsTheReplacement()
    {
        // Arrange
        var sut = CreateStore();
        await SaveAsync(sut, Day3, Bytes(1));
        await ReplaceAsync(sut, Day3, Bytes(2));

        // Act
        await SaveAsync(sut, Day3, Bytes(3));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(2));
        (await ReadPreviousAsync(sut, Day3)).ShouldBe(Bytes(1));
    }
}
