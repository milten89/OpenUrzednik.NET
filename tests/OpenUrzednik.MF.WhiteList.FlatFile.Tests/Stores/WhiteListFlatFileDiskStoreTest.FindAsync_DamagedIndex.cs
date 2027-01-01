using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// A prefix index that doesn't fit its list, found by a lookup (#560): logged once per stored file, then kept, removed or quarantined as a
// damaged block is. The stored file's checksums are written anew, so the block checks pass and the lookup reaches the index entry.
public sealed partial class WhiteListFlatFileDiskStoreTest
{
    private static readonly WhiteListFlatFileList[] BothLists = [WhiteListFlatFileList.Active, WhiteListFlatFileList.Exempt];
    private static readonly WhiteListFlatFileReadMethod[] BothReadMethods = [WhiteListFlatFileReadMethod.MemoryMapped, WhiteListFlatFileReadMethod.RandomAccess];

    public static MatrixTheoryData<WhiteListFlatFileList, WhiteListFlatFileReadMethod> DamagedIndexes() => new(BothLists, BothReadMethods);

    public static MatrixTheoryData<WhiteListFlatFileDamagedDay, WhiteListFlatFileList, WhiteListFlatFileReadMethod> DamagedIndexesTheStoreTakesOut()
        => new([WhiteListFlatFileDamagedDay.Remove, WhiteListFlatFileDamagedDay.Quarantine], BothLists, BothReadMethods);

    public static MatrixTheoryData<WhiteListFlatFileDamagedDay, WhiteListFlatFileList, WhiteListFlatFileReadMethod> DamagedIndexesOfEachSetting()
        => new([WhiteListFlatFileDamagedDay.Keep, WhiteListFlatFileDamagedDay.Remove, WhiteListFlatFileDamagedDay.Quarantine], BothLists, BothReadMethods);

    [Theory]
    [MemberData(nameof(DamagedIndexes))]
    public async Task FindAsync_DamagedIndex_Kept_FailsOnlyTheLookupsThatReadTheEntryAndLogsItOnce(WhiteListFlatFileList list,
        WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, damaged, intact) = await DamagedIndexStoreAsync(WhiteListFlatFileDamagedDay.Keep, list, logger, readMethod);
        var openings = CountOpenings(store);

        // Act
        var first = await store.FindAsync(SyntheticDay, [damaged], Token);
        var again = await store.FindAsync(SyntheticDay, [damaged], Token);
        var otherEntry = await store.FindAsync(SyntheticDay, [intact], Token);
        var info = await store.GetDayAsync(SyntheticDay, Token);

        // Assert
        ShouldBeDamagedIndex(first, list);
        ShouldBeDamagedIndex(again, list);
        otherEntry.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        info.Value.ActiveCount.ShouldBe(BlockDays.ActiveCount);
        Names(directory).ShouldBe([SyntheticName]);
        openings.Value.ShouldBe(1);
        ShouldHaveLoggedTheDay(logger, WhiteListFlatFileDamagedDay.Keep, 1);
    }

    [Theory]
    [MemberData(nameof(DamagedIndexesTheStoreTakesOut))]
    public async Task FindAsync_DamagedIndex_RemovedOrQuarantined_FailsTheLookupThenTheDayIsGone(WhiteListFlatFileDamagedDay damagedDay,
        WhiteListFlatFileList list, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the day is open already and answers a lookup of another entry.
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, damaged, intact) = await DamagedIndexStoreAsync(damagedDay, list, logger, readMethod);
        (await store.FindAsync(SyntheticDay, [intact], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var result = await store.FindAsync(SyntheticDay, [damaged], Token);

        // Assert: the lease is retired before the file is deleted, so even Windows deletes it at once.
        ShouldBeDamagedIndex(result, list);
        ShouldBeDayNotFound(await store.FindAsync(SyntheticDay, [intact], Token), SyntheticDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).Length.ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Quarantine ? 1 : 0);
        Names(directory).ShouldAllBe(name => name.StartsWith(".damaged-20261212-", StringComparison.Ordinal));
        ShouldHaveLoggedTheDay(logger, damagedDay, 1);
        ShouldMapNothingIn(directory);
    }

    [Theory]
    [MemberData(nameof(DamagedIndexesTheStoreTakesOut))]
    public async Task FindAsync_DamagedIndex_CannotBeRenamed_ThrowsAndLaterTriesOnlyTheRenameAgain(WhiteListFlatFileDamagedDay damagedDay,
        WhiteListFlatFileList list, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, damaged, intact) = await DamagedIndexStoreAsync(damagedDay, list, logger, readMethod);
        var openings = CountOpenings(store);
        var failing = true;
        FailMoves(store, (_, _) => failing, () => new UnauthorizedAccessException("Denied."));
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.FindAsync(SyntheticDay, [damaged], Token));

        // Act: a lookup of an intact entry tries the rename again too, as the day is recorded as damaged.
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.FindAsync(SyntheticDay, [intact], Token));
        var refused = Names(directory);
        failing = false;
        var renamed = await store.FindAsync(SyntheticDay, [intact], Token);

        // Assert: one opening and one log entry in all.
        refused.ShouldBe([SyntheticName]);
        ShouldBeDamagedIndex(renamed, list);
        ShouldBeDayNotFound(await store.FindAsync(SyntheticDay, [intact], Token), SyntheticDay);
        Names(directory).ShouldNotContain(SyntheticName);
        openings.Value.ShouldBe(1);
        ShouldHaveLoggedTheDay(logger, damagedDay, 1);
    }

    [Theory]
    [MemberData(nameof(DamagedIndexesOfEachSetting))]
    public async Task FindAsync_DamagedIndex_ConcurrentLookups_AllGetTheErrorAndLogItOnce(WhiteListFlatFileDamagedDay damagedDay,
        WhiteListFlatFileList list, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the day is open; the lock of the writes is held, so no lookup finds the day gone before every one found the damage.
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, damaged, intact) = await DamagedIndexStoreAsync(damagedDay, list, logger, readMethod);
        (await store.FindAsync(SyntheticDay, [intact], Token)).IsSuccess.ShouldBeTrue();
        await store.Days.Writes.WaitAsync(Token);
        Task<OpenUrzednikResult<WhiteListFlatFileMatch>>[] finds;
        try
        {
            // Act: each outer task ends when its FindAsync returned, which is after it found the damage or the day recorded as damaged.
            finds = await Within(Task.WhenAll(Enumerable.Range(0, BlockDays.ThreadCount).Select(_ =>
                Task.Factory.StartNew(() => store.FindAsync(SyntheticDay, [damaged], Token), Token, TaskCreationOptions.None, TaskScheduler.Default))));
        }
        finally
        {
            store.Days.Writes.Release();
        }

        var results = await Within(Task.WhenAll(finds));

        // Assert
        results.Length.ShouldBe(BlockDays.ThreadCount);
        foreach (var result in results)
            ShouldBeDamagedIndex(result, list);
        Names(directory).Contains(SyntheticName).ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Keep);
        ShouldHaveLoggedTheDay(logger, damagedDay, 1);
    }

    [Theory]
    [MemberData(nameof(DamagedIndexesOfEachSetting))]
    public async Task FindAsync_DamagedIndex_FoundByALookupThatHeldTheDayMeanwhile_IsNotLoggedAgain(WhiteListFlatFileDamagedDay damagedDay,
        WhiteListFlatFileList list, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: a lookup holds the day's lease when it reads its candidates, and only then another lookup finds the damage and has it
        // handled; the first one goes on with the same open file and finds the damage too.
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, damaged, _) = await DamagedIndexStoreAsync(damagedDay, list, logger, readMethod);
        Task<OpenUrzednikResult<WhiteListFlatFileMatch>>? meanwhile = null;
        var candidates = Substitute.For<IReadOnlyList<WhiteListFlatFileHash>>();
        candidates.Count.Returns(1);
        candidates[0].Returns(_ =>
        {
            meanwhile ??= store.FindAsync(SyntheticDay, [damaged], Token);
            return damaged;
        });

        // Act
        var result = await store.FindAsync(SyntheticDay, candidates, Token);

        // Assert
        ShouldBeDamagedIndex(result, list);
        ShouldBeDamagedIndex(await meanwhile.ShouldNotBeNull(), list);
        Names(directory).Contains(SyntheticName).ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Keep);
        ShouldHaveLoggedTheDay(logger, damagedDay, 1);
    }

    [Theory]
    [MemberData(nameof(DamagedIndexesOfEachSetting))]
    public async Task FindAsync_DamagedIndex_InAFileStoredAfterTheDamagedOne_IsLoggedAgain(WhiteListFlatFileDamagedDay damagedDay,
        WhiteListFlatFileList list, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the day is deleted after its damage was found (a kept one; the others are gone already) and stored again, and the new
        // file, with the same bytes and last write time, is damaged too.
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, damaged, _) = await DamagedIndexStoreAsync(damagedDay, list, logger, readMethod);
        var path = directory.File(SyntheticName);
        var bytes = await File.ReadAllBytesAsync(path, Token);
        var written = File.GetLastWriteTimeUtc(path);
        ShouldBeDamagedIndex(await store.FindAsync(SyntheticDay, [damaged], Token), list);
        (await store.DeleteDayAsync(SyntheticDay, Token)).IsSuccess.ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Keep);
        await File.WriteAllBytesAsync(path, bytes, Token);
        File.SetLastWriteTimeUtc(path, written);

        // Act
        var result = await store.FindAsync(SyntheticDay, [damaged], Token);

        // Assert
        ShouldBeDamagedIndex(result, list);
        Names(directory).Contains(SyntheticName).ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Keep);
        ShouldHaveLoggedTheDay(logger, damagedDay, 2);
    }

    // A store whose directory holds the day of BlockDays with one entry of the list's prefix index changed (a bucket that ends before it
    // starts), the checksums written anew; a hash whose lookup reads that entry, and one whose lookup doesn't. The fixture disposes both.
    private async Task<(WhiteListFlatFileDiskStore Store, TempDirectory Directory, WhiteListFlatFileHash Damaged, WhiteListFlatFileHash Intact)>
        DamagedIndexStoreAsync(WhiteListFlatFileDamagedDay damagedDay, WhiteListFlatFileList list, IOpenUrzednikLogger logger,
            WhiteListFlatFileReadMethod readMethod)
    {
        var (source, active, exempt) = await BlockDays.CreateAsync(Work);
        var layout = BlockDays.Layout(source);
        var (damaged, index) = list == WhiteListFlatFileList.Active ? (active[10], layout.ActiveIndexOffset) : (exempt[10], layout.ExemptIndexOffset);
        BlockDays.Overwrite(source, index + (BlockDays.Prefix(damaged) * (long)sizeof(uint)), [2, 0, 0, 0, 1, 0, 0, 0]);
        BlockDays.RewriteChecksums(source);
        var directory = new TempDirectory();
        Disposables.Add(directory);
        File.Move(source, directory.File(SyntheticName));
        return (CreateDiskStore(directory, damagedDay, logger, readMethod), directory, damaged, active[150]);
    }

    private static void ShouldBeDamagedIndex(OpenUrzednikResult<WhiteListFlatFileMatch> result, WhiteListFlatFileList list)
        => result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field
            .ShouldBe(list == WhiteListFlatFileList.Active ? "activeIndex" : "exemptIndex");

    // The synthetic day logged `times` times as a damaged file, and nothing else logged.
    private static void ShouldHaveLoggedTheDay(IOpenUrzednikLogger logger, WhiteListFlatFileDamagedDay damagedDay, int times)
    {
        logger.Received(times).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store is damaged: {code}; handled by {damagedDay}",
            "date", "2026-12-12", "code", IntegrityCheckFailedError.ErrorCode, "damagedDay", damagedDay);
        logger.ReceivedCalls().Count().ShouldBe(times);
    }
}
