using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using Bogus;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task FindAsync_DayWithDamagedBlocks_FailsTheLookupsOfTheirHashesAndAnswersTheRest()
    {
        // Arrange: a day the refresher imports from a damaged archive (#553), which only the built-in stores get (DamagedDayLookups).
        var (day, active, exempt) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        Disposables.Add(day);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        (await store.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();

        // Act & Assert
        await DamagedDayLookups.ShouldFailOnlyTheDamagedBlocksAsync(store, SyntheticDay, active, exempt);
    }

    [Fact]
    public async Task FindAsync_ActiveIndexChangedOnDisk_ReturnsBlockDamagedAtTheSlotsBlock()
    {
        // Arrange: every slot past the list's end, without new checksums: the lookup's check of the slot's block finds it.
        var (active, _) = await MinistryHashesAsync();
        var bytes = await StoredMinistryBytesAsync();
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        var path = directory.File("20191121.bin");
        await File.WriteAllBytesAsync(path, bytes, Token);
        Overwrite(path, Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, FlatFile.Binary.BinaryDayFormat.IndexLength).ToArray());
        var activeBytes = new byte[WhiteListFlatFileHash.Size];
        active[0].CopyTo(activeBytes);
        var slot = Layout(path).ActiveIndexOffset + (DayCorruptions.Prefix(activeBytes) * 4);

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(DayCorruptions.BlockOf(slot));
    }

    [Fact]
    public async Task FindAsync_ExemptIndexChangedWithItsChecksum_ReturnsHeaderInvalid()
    {
        // Arrange: a slot whose bucket ends before it starts, with the checksum written anew: the check of the index finds it.
        var (_, exempt) = await MinistryHashesAsync();
        var bytes = await StoredMinistryBytesAsync();
        var exemptBytes = new byte[WhiteListFlatFileHash.Size];
        exempt[0].CopyTo(exemptBytes);
        var slot = DayCorruptions.Prefix(exemptBytes);
        var offset = (int)LayoutOf(bytes).ExemptIndexOffset + (slot * 4);
        new byte[] { 2, 0, 0, 0, 1, 0, 0, 0 }.CopyTo(bytes, offset);
        DayCorruptions.RewriteChecksum(bytes);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        await File.WriteAllBytesAsync(directory.File("20191121.bin"), bytes, Token);

        // Act
        var result = await store.FindAsync(MinistryDay, [exempt[0]], Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("exemptIndex");
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task FindAsync_DisposedStore_ThrowsObjectDisposedException()
    {
        // Arrange
        var store = CreateDiskStore();
        store.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => { _ = store.FindAsync(MinistryDay, [default], Token); });
        Should.Throw<ObjectDisposedException>(() => { _ = store.GetDayAsync(MinistryDay, Token); });
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ListDaysAsync(Token));
        await Should.ThrowAsync<ObjectDisposedException>(() => store.DeleteDayAsync(MinistryDay, Token));
        await Should.ThrowAsync<ObjectDisposedException>(async () => await store.ImportAsync(await MinistryAsync(), Token));
    }

    [Fact]
    public async Task FindAsync_DayFound_KeepsItMappedForTheNextLookup()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        MappedFiles.ShouldBeHeld(directory.File("20191121.bin"));
    }

    [Fact]
    public async Task FindAsync_FileMovedAwayByAnotherProcess_AnswersFromTheMappedDay()
    {
        // Arrange: a lookup doesn't check the file again (GetDayAsync and the store's own writes do).
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        File.Move(directory.File("20191121.bin"), Work.File("moved-away.bin"));

        // Act
        var result = await store.FindAsync(MinistryDay, [active[1]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task FindAsync_DayMapped_CompletesAtOnce()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();

        // Act
        var find = store.FindAsync(MinistryDay, [active[1]], Token);

        // Assert
        find.IsCompleted.ShouldBeTrue();
        (await find).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task FindAsync_DayMapped_SharesTheCompletedTaskOfTheSameAnswer()
    {
        // Arrange: the usual answers share their completed tasks (#547).
        var (active, exempt) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        WhiteListFlatFileHash[] exemptCandidates = [exempt[0], active[0]];

        // Act
        var found = store.FindAsync(MinistryDay, [active[1]], Token);
        var foundAgain = store.FindAsync(MinistryDay, [active[2]], Token);
        var exemptFound = store.FindAsync(MinistryDay, exemptCandidates, Token);
        var exemptFoundAgain = store.FindAsync(MinistryDay, exemptCandidates, Token);

        // Assert
        foundAgain.ShouldBeSameAs(found);
        exemptFoundAgain.ShouldBeSameAs(exemptFound);
        (await found).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await exemptFound).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
    }

#if NET
    [Fact]
    public async Task FindAsync_DayMappedUsualAnswers_AllocatesNothing()
    {
        // Arrange: a match of the first candidates or none completes in the day's shared tasks (#547); each answer is warmed up first.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var (active, exempt) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        WhiteListFlatFileHash[] activeHashes = [active[0]];
        WhiteListFlatFileHash[] exemptHashes = [exempt[0]];
        WhiteListFlatFileHash[] missingHashes = [default];
        (await store.FindAsync(MinistryDay, activeHashes, Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.FindAsync(MinistryDay, exemptHashes, Token)).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        (await store.FindAsync(MinistryDay, missingHashes, Token)).Value.ShouldBe(WhiteListFlatFileMatch.None);

        // Act
        var allocated = ThreadAllocations.Measure(() =>
        {
            _ = store.FindAsync(MinistryDay, activeHashes, Token);
            _ = store.FindAsync(MinistryDay, exemptHashes, Token);
            _ = store.FindAsync(MinistryDay, missingHashes, Token);
        });

        // Assert
        allocated.ShouldBe(0, "a lookup of a mapped day allocates no task for the usual answers (#547)");
    }
#endif

    [Fact]
    public async Task FindAsync_DayMapped_AnswersWithoutCheckingTheFileAgain()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        var openings = CountOpenings(store);
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();

        // Act
        var second = await store.FindAsync(MinistryDay, [active[1]], Token);
        var third = await store.FindAsync(MinistryDay, [active[0]], Token);
        var info = await store.GetDayAsync(MinistryDay, Token);
        var infoAgain = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        second.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        third.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        info.Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        infoAgain.Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        openings.Value.ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_DayMappedAndTokenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange: the lookup of a mapped day would complete at once, but the token is checked first.
        var (active, _) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var find = store.FindAsync(MinistryDay, [active[0]], cancellation.Token);

        // Assert
        find.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<OperationCanceledException>(() => find);
    }

    [Fact]
    public async Task FindAsync_FileChangedAfterImport_ReturnsChecksumMismatchAndKeepsTheFile()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        ShouldBeDamaged(result);
        Names(directory).ShouldBe(["20191121.bin"]);
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task FindAsync_DamagedFileKept_ReturnsTheSameErrorWithoutCheckingAgain()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, _, _) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);
        var first = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Act
        var second = await store.FindAsync(MinistryDay, [active[0]], Token);
        var info = await store.GetDayAsync(MinistryDay, Token);

        // Assert: the same error, not one of a new check.
        ShouldBeDamaged(second);
        second.Errors[0].ShouldBeSameAs(first.Errors[0]);
        info.Errors.ShouldHaveSingleItem().ShouldBeSameAs(first.Errors[0]);
    }

    [Fact]
    public async Task FindAsync_DamagedFileReplaced_ChecksTheNewFile()
    {
        // Arrange: the kept file is replaced by a good one of the same length; its last write time is set apart, as file systems that
        // keep the time in ticks of a few milliseconds may give two quick writes the same one.
        var (active, _) = await MinistryHashesAsync();
        var good = await StoredMinistryBytesAsync();
        var (store, _, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);
        var openings = CountOpenings(store);
        ShouldBeDamaged(await store.FindAsync(MinistryDay, [active[0]], Token));
        var damagedTime = File.GetLastWriteTimeUtc(path);
        await File.WriteAllBytesAsync(path, good, Token);
        File.SetLastWriteTimeUtc(path, damagedTime.AddMinutes(1));

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        openings.Value.ShouldBe(2);
    }

    [Fact]
    public async Task FindAsync_DamagedFileRemoved_ReturnsDayNotFoundUntilTheDayIsImportedAgain()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory, _) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Remove);
        var deleted = RecordDeletes(store);

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert: removed as DeleteDayAsync removes a day, the file unmapped first so even Windows deletes it at once.
        ShouldBeDamaged(result);
        deleted.ShouldHaveSingleItem().ShouldStartWith(".deleted-");
        Names(directory).ShouldBeEmpty();
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
        ShouldBeDayNotFound(await store.GetDayAsync(MinistryDay, Token), MinistryDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        (await store.ImportAsync(await MinistryAsync(), Token)).IsSuccess.ShouldBeTrue();
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task FindAsync_DamagedFileQuarantined_KeepsItUnderAHiddenNameTheStoreLeavesAlone()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Quarantine);
        var damaged = await File.ReadAllBytesAsync(path, Token);

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        ShouldBeDamaged(result);
        var quarantined = Names(directory).ShouldHaveSingleItem();
        quarantined.ShouldMatch("^\\.damaged-20191121-[0-9a-f]{32}\\.bin$");
        (await File.ReadAllBytesAsync(directory.File(quarantined), Token)).ShouldBe(damaged);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        (await store.DeleteDayAsync(MinistryDay, Token)).Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
        (await store.ImportAsync(await MinistryAsync(), Token)).IsSuccess.ShouldBeTrue();
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.DeleteDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).ShouldBe([quarantined]);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task FindAsync_DamagedFileReplacedBeforeItsRemoval_LeavesTheNewFile(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: the removal waits for the lock of the writes; meanwhile another process puts a good file in place.
        var (active, _) = await MinistryHashesAsync();
        var good = await StoredMinistryBytesAsync();
        var (logger, damageLogged) = SignalDamage();
        var (store, directory, path) = await DamagedStoreAsync(damagedDay, logger);
        var openings = CountOpenings(store);
        await store.Days.Writes.WaitAsync(Token);
        Task<OpenUrzednikResult<WhiteListFlatFileMatch>> find;
        try
        {
            find = store.FindAsync(MinistryDay, [active[0]], Token);
            await SignalledAsync(damageLogged, find);
            var damagedTime = File.GetLastWriteTimeUtc(path);
            File.Move(path, Work.File("damaged.bin"));
            await File.WriteAllBytesAsync(path, good, Token);
            File.SetLastWriteTimeUtc(path, damagedTime.AddMinutes(1));
        }
        finally
        {
            store.Days.Writes.Release();
        }

        // Act
        var result = await Within(find);

        // Assert
        ShouldBeDamaged(result);
        Names(directory).ShouldBe(["20191121.bin"]);
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        openings.Value.ShouldBe(2);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task FindAsync_DamagedFileGoneBeforeItsRemoval_ReturnsTheError(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: the removal waits for the lock of the writes; meanwhile another process takes the file away.
        var (active, _) = await MinistryHashesAsync();
        var (logger, damageLogged) = SignalDamage();
        var (store, directory, path) = await DamagedStoreAsync(damagedDay, logger);
        await store.Days.Writes.WaitAsync(Token);
        Task<OpenUrzednikResult<WhiteListFlatFileMatch>> find;
        try
        {
            find = store.FindAsync(MinistryDay, [active[0]], Token);
            await SignalledAsync(damageLogged, find);
            File.Move(path, Work.File("damaged.bin"));
        }
        finally
        {
            store.Days.Writes.Release();
        }

        // Act
        var result = await Within(find);

        // Assert
        ShouldBeDamaged(result);
        Names(directory).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove, ".deleted-", 0)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine, ".damaged-", 1)]
    public async Task FindAsync_DamagedFileCannotBeRenamed_ThrowsAndLaterTriesOnlyTheRenameAgain(WhiteListFlatFileDamagedDay damagedDay, string prefix,
        int filesLeft)
    {
        // Arrange: ADR-0027's local file-system failures propagate, and the file stays where it was; the store remembers the damage.
        var (active, _) = await MinistryHashesAsync();
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, _) = await DamagedStoreAsync(damagedDay, logger);
        var failing = true;
        FailMoves(store, (_, destination) => failing && Path.GetFileName(destination).StartsWith(prefix, StringComparison.Ordinal),
            () => new UnauthorizedAccessException("Denied."));
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.FindAsync(MinistryDay, [active[0]], Token));

        // Act: the next lookups try the rename again, which fails once more and then goes through.
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.FindAsync(MinistryDay, [active[0]], Token));
        var refused = Names(directory);
        failing = false;
        var renamed = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert: one check and one log entry in all (each check of a damaged file logs it).
        refused.ShouldBe(["20191121.bin"]);
        ShouldBeDamaged(renamed);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
        Names(directory).Length.ShouldBe(filesLeft);
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task FindAsync_DamagedFileDeletedWhileItIsQuarantined_ReturnsTheError()
    {
        // Arrange: another process deletes the file between the store's look at it and its rename.
        var (active, _) = await MinistryHashesAsync();
        var (store, _, _) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Quarantine);
        FailMoves(store, (_, destination) => Path.GetFileName(destination).StartsWith(".damaged-", StringComparison.Ordinal),
            () => new FileNotFoundException("Gone."));

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        ShouldBeDamaged(result);
    }

    [Fact]
    public async Task FindAsync_ConcurrentFirstLookupsOfADay_ShareOneCheck()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var openings = CountOpenings(store);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldOpenings(store, MinistryDay, gate.Task, started);
        var first = store.FindAsync(MinistryDay, [active[0]], Token);
        await SignalledAsync(started.Task, first);

        // Act: each call has joined the check in progress by the time it returns its task.
        var second = store.FindAsync(MinistryDay, [active[1]], Token);
        var info = store.GetDayAsync(MinistryDay, Token);
        var waited = first.IsCompleted || second.IsCompleted || info.IsCompleted;
        gate.SetResult(true);

        // Assert
        waited.ShouldBeFalse();
        (await Within(first)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await Within(second)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await Within(info)).Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        openings.Value.ShouldBe(1);
        store.Dispose();
        MappedFiles.ShouldBeReleased(directory.File("20191121.bin"));
    }

    [Fact]
    public async Task FindAsync_CheckOfAnotherDayRunning_DoesNotWaitForIt()
    {
        // Arrange: the ministry's day is being checked, and its check waits.
        var faker = NewFaker();
        var hashes = Hashes(faker, 2);
        var (active, _) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync(), await SyntheticAsync(hashes, []));
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldOpenings(store, MinistryDay, gate.Task, started);
        var ministry = store.FindAsync(MinistryDay, [active[0]], Token);
        await SignalledAsync(started.Task, ministry);
        WhiteListFlatFileMatch synthetic;
        try
        {
            // Act
            synthetic = await FindAsync(store, SyntheticDay, hashes[1]);
        }
        finally
        {
            gate.TrySetResult(true);
        }

        // Assert
        synthetic.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await Within(ministry)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task FindAsync_CancelledWhileTheDayIsChecked_ThrowsCancelsTheCheckAndLeavesNoMapping()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var openings = CountOpenings(store);
        var afterMapping = store.Days.AfterMapping;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldOpenings(store, MinistryDay, gate.Task, started, ended);
        using var cancellation = new CancellationTokenSource();
        var find = store.FindAsync(MinistryDay, [active[0]], cancellation.Token);
        await SignalledAsync(started.Task, find);

        // Act
        await cancellation.CancelAsync();

        // Assert: the check stops, unmaps the day, and doesn't keep the day from a later lookup. The lookup cancels the check before
        // its own task ends, so the check's token is cancelled by the time the gate opens: a store that never cancels it (a mutant, in
        // mutation testing) fails here at once instead of leaving the check waiting `Patience` for a cancellation that never comes.
        await Should.ThrowAsync<OperationCanceledException>(() => Within(find));
        gate.SetResult(true);
        (await Within(ended.Task)).ShouldBeTrue();
        PollUntil(() => IsReleased(directory.File("20191121.bin"))).ShouldBeTrue();
        store.Days.AfterMapping = afterMapping;
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        openings.Value.ShouldBe(1, "the cancelled opening stopped before the counted one; the later lookup opens the day itself");
    }

    [Fact]
    public async Task FindAsync_OneOfTwoLookupsCancelled_TheOtherGetsTheDay()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldOpenings(store, MinistryDay, gate.Task, started, ended);
        using var cancellation = new CancellationTokenSource();
        var cancelled = store.FindAsync(MinistryDay, [active[0]], cancellation.Token);
        var other = store.FindAsync(MinistryDay, [active[1]], Token);
        await SignalledAsync(started.Task, cancelled, other);

        // Act
        await cancellation.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => Within(cancelled));
        var stillChecking = !ended.Task.IsCompleted;
        gate.SetResult(true);

        // Assert
        stillChecking.ShouldBeTrue();
        (await Within(other)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await Within(ended.Task)).ShouldBeFalse();
    }

    [Fact]
    public async Task FindAsync_CorruptedDayFile_ReturnsATypedErrorOrTheReferenceAnswer()
    {
        // Act & Assert
        await SweepCorruptedDayFilesAsync(null);
    }

    [Fact]
    public async Task FindAsync_CorruptedDayFileReadWithFileReads_ReturnsATypedErrorOrTheReferenceAnswer()
    {
        // Act & Assert
        await SweepCorruptedDayFilesAsync(WhiteListFlatFileReadMethod.RandomAccess);
    }

    private static async Task SweepCorruptedDayFilesAsync(WhiteListFlatFileReadMethod? readMethod)
    {
        // Arrange: the corruption sweep's cases for the store (DayCorruptions): the header bits that get past the header check, the
        // lengths the store tells apart, the header changes that pass that check and damaged blocks. Each case is a day file in a
        // directory and a store of its own.
        var faker = new Faker().WithConstantSeed();
        var day = await DayCorruptions.CreateAsync(faker);
        var corruptions = DayCorruptions.SampledHeaderFlips().Select(flip => DayCorruptions.Flip(flip.Offset, flip.Bit))
            .Concat(DayCorruptions.StoreTruncations(day))
            .Concat(DayCorruptions.LayoutChanges())
            .Concat(DayCorruptions.BlockDamages(day))
            .ToList();
        var probes = day.Probes().ToList();
        using var directory = new TempDirectory();
        var mismatches = new List<string>();
        var cases = 0;
        var everyProbe = false;

        // Act: every probe of the first valid file; two probes of each other file (for a damaged one, the check's error, then the error
        // the store keeps for the file). The mutation shards re-run this test for each mutant it covers, so it stays small.
        foreach (var corruption in corruptions)
        {
            var caseDirectory = directory.File((cases++).ToString(CultureInfo.InvariantCulture));
            Directory.CreateDirectory(caseDirectory);
            await File.WriteAllBytesAsync(Path.Join(caseDirectory, "20261212.bin"), corruption.Damage(day.File), Token);
            using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = caseDirectory, ReadMethod = readMethod });
            var probeCount = !everyProbe && corruption.ForStore.Contains(DayCorruptions.Valid) ? probes.Count : 2;
            everyProbe |= probeCount == probes.Count;
            foreach (var (candidates, expected) in probes.Take(probeCount))
            {
                var result = default(OpenUrzednikResult<WhiteListFlatFileMatch>);
                await Should.NotThrowAsync(async () => result = await store.FindAsync(FlatFileSamples.SampleDay.ToPublicDate(), candidates, Token),
                    corruption.Name);
                var outcome = DayCorruptions.Outcome(result);
                if (!corruption.ForStore.Contains(outcome))
                    mismatches.Add(corruption.Name + ": " + outcome);
                else if (result.IsSuccess && result.Value != expected)
                    mismatches.Add(corruption.Name + ": " + result.Value + " instead of " + expected);
            }
        }

        // Assert
        mismatches.ShouldBeEmpty();
        cases.ShouldBe(corruptions.Count);
        everyProbe.ShouldBeTrue("no valid case ran every probe");
    }

    // A logger whose task completes once the store logs a damaged file: after the check, before the store acts on its result. A file
    // the mapping already rejects (never checked) is logged too, so a broken store can't leave the test waiting for a check.
    private static (IOpenUrzednikLogger Logger, Task Logged) SignalDamage()
    {
        var logged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var logger = Substitute.For<IOpenUrzednikLogger>();
        logger.WhenForAnyArgs(l => l.Log<string, string, WhiteListFlatFileDamagedDay>(default, default, default, default!, default!, default!, default!,
            default!, default!, default)).Do(_ => logged.TrySetResult(true));
        return (logger, logged.Task);
    }

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task FindAsync_DamagedBlockKept_FailsOnlyTheLookupsThatReadItAndLogsItOnce(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, active) = await DamagedBlockStoreAsync(WhiteListFlatFileDamagedDay.Keep, logger, readMethod);

        // Act
        var first = await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[10])], Token);
        var again = await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[20])], Token);
        var otherBlock = await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token);
        var info = await store.GetDayAsync(SyntheticDay, Token);

        // Assert
        var error = first.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(BinaryDayFormat.HeaderLength);
        again.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BinaryDayFormat.HeaderLength);
        otherBlock.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        info.Value.ActiveCount.ShouldBe(200);
        Names(directory).ShouldBe([SyntheticName]);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store has a damaged block at offset {offset}; handled by {damagedDay}",
            "date", "2026-12-12", "offset", (long)BinaryDayFormat.HeaderLength, "damagedDay", WhiteListFlatFileDamagedDay.Keep);
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove, "the store removes the day.", 0, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine, "the store quarantines the day.", 1, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove, "the store removes the day.", 0, WhiteListFlatFileReadMethod.RandomAccess)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine, "the store quarantines the day.", 1, WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task FindAsync_DamagedBlockRemovedOrQuarantined_FailsTheLookupThenTheDayIsGone(WhiteListFlatFileDamagedDay damagedDay, string ending,
        int filesLeft, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, active) = await DamagedBlockStoreAsync(damagedDay, logger, readMethod);
        (await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var result = await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[10])], Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(BinaryDayFormat.HeaderLength);
        error.Message.ShouldEndWith(ending);
        ShouldBeDayNotFound(await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token), SyntheticDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).Length.ShouldBe(filesLeft);
        Names(directory).ShouldNotContain(SyntheticName);
        logger.ReceivedCalls().Count().ShouldBe(1);
        ShouldMapNothingIn(directory);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove, ".deleted-", 0, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine, ".damaged-", 1, WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove, ".deleted-", 0, WhiteListFlatFileReadMethod.RandomAccess)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine, ".damaged-", 1, WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task FindAsync_DamagedBlockCannotBeRenamed_ThrowsAndLaterTriesOnlyTheRenameAgain(WhiteListFlatFileDamagedDay damagedDay, string prefix,
        int filesLeft, WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, directory, active) = await DamagedBlockStoreAsync(damagedDay, logger, readMethod);
        var openings = CountOpenings(store);
        var failing = true;
        FailMoves(store, (_, destination) => failing && Path.GetFileName(destination).StartsWith(prefix, StringComparison.Ordinal),
            () => new UnauthorizedAccessException("Denied."));
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.FindAsync(SyntheticDay, [StoreDays.Hash(active[10])], Token));

        // Act: a lookup of an intact block tries the rename again too, as the day is recorded as damaged.
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token));
        var refused = Names(directory);
        failing = false;
        var renamed = await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token);

        // Assert: one opening and one log entry in all.
        refused.ShouldBe([SyntheticName]);
        renamed.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BinaryDayFormat.HeaderLength);
        ShouldBeDayNotFound(await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token), SyntheticDay);
        Names(directory).Length.ShouldBe(filesLeft);
        openings.Value.ShouldBe(1);
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task FindAsync_TableNotMatchingTheHeader_FailsTheOpeningWithoutAWholeCheck(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the first table entry changed, so the header's checksum no longer covers the table; every other byte is as imported,
        // so a whole check of the file would pass it, and no lookup reads block 0's entry.
        var faker = NewFaker();
        var active = Hashes(faker, 200);
        var (store, directory) = await DiskStoreWithAsync(readMethod, await SyntheticAsync(active, []));
        var path = directory.File(SyntheticName);
        var tableOffset = Layout(path).TableOffset;
        var good = await File.ReadAllBytesAsync(path, Token);
        Overwrite(path, tableOffset, [(byte)(good[tableOffset] ^ 0x01)]);

        // Act
        var result = await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token);

        // Assert: the day is damaged like any other (Keep, the default, leaves the file and answers with the same error).
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        error.Algorithm.ShouldBe("XXH128");
        error.Expected.ShouldBe(Convert.ToHexStringLower(good.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength)));
        error.Actual.ShouldNotBe(error.Expected);
        (await store.GetDayAsync(SyntheticDay, Token)).Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
        Names(directory).ShouldBe([SyntheticName]);
    }
}
