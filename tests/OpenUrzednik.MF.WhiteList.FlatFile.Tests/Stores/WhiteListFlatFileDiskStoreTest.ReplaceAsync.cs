using System.Diagnostics.CodeAnalysis;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The disk store's replace (#554). The swap has two paths: one rename over the stored file, and, where the system refuses that (Windows
// with the file open), the stored file set aside and the new one renamed into place. The MoveFile seam drives both on every system;
// MoveLog records the renames. The netstandard2.0 build never tries the one rename on Windows, where .NET Framework runs these tests.
public sealed partial class WhiteListFlatFileDiskStoreTest
{
    private const string MinistryName = "20191121.bin";

    // The renames of a swap whose one rename the system refuses, and of one that goes through.
#if NETFRAMEWORK
    private static readonly string[] SwapAside = ["work -> .import-", "day -> .deleted-", ".import- -> day"];
    private static readonly string[] SwapOfAClosedFile = SwapAside;
#else
    private static readonly string[] SwapAside = ["work -> .import-", ".import- => day", "day -> .deleted-", ".import- -> day"];
    private static readonly string[] SwapOfAClosedFile = ["work -> .import-", ".import- => day"];
#endif

    [Theory]
    [InlineData(DamageKind.Opening)]
    [InlineData(DamageKind.Block)]
    [InlineData(DamageKind.Index)]
    public async Task ReplaceAsync_DamagedDay_AnswersEveryLookupAndForgetsTheDamage(string kind)
    {
        // Arrange: the damage was found, and the store may have the file open.
        var (store, day, damaged) = await DamagedAsync(kind);
        (await store.FindAsync(day, [damaged], Token)).IsFailure.ShouldBeTrue();
        var reports = 0;
        store.DayDamaged += (_, _) => reports++;
        var hashes = Hashes(NewFaker(), 2);
        using var whole = day == SyntheticDay ? await SyntheticAsync(hashes, []) : await MinistryAsync();

        // Act
        var result = await store.ReplaceAsync(whole, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await store.GetDayAsync(day, Token)).Value.ActiveCount.ShouldBe(whole.ActiveCount);
        var found = await store.FindAsync(day, [string.Equals(kind, DamageKind.Opening, StringComparison.Ordinal) ? damaged : StoreDays.Hash(hashes[0])], Token);
        found.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        reports.ShouldBe(0);
    }

    [Fact]
    public async Task ReplaceAsync_DamagedDayReplacedByAFileWithItsTimestamp_ChecksTheNewFile()
    {
        // Arrange: the good day's file has the damaged one's length and last write time, by which the store knows a damaged file.
        var (active, _) = await MinistryHashesAsync();
        var (store, _, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);
        ShouldBeDamaged(await store.FindAsync(MinistryDay, [active[0]], Token));
        using var day = await MinistryAsync();
        File.SetLastWriteTimeUtc(day.CurrentPath, File.GetLastWriteTimeUtc(path));

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    [SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The test awaits the replace before the day's using ends.")]
    public async Task ReplaceAsync_LookupHoldsTheOldDay_ItFinishesOnItAndLaterOnesUseTheNewDay(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the replace runs while a lookup that holds the day's file reads its candidates, on the real file system.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(readMethod, await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        using var day = await SyntheticAsync(second, []);
        Task<OpenUrzednikResult>? replace = null;
        var candidates = Substitute.For<IReadOnlyList<WhiteListFlatFileHash>>();
        candidates.Count.Returns(1);
        candidates[0].Returns(_ =>
        {
            replace ??= store.ReplaceAsync(day, Token);
            return StoreDays.Hash(first[0]);
        });

        // Act
        var found = await store.FindAsync(SyntheticDay, candidates, Token);

        // Assert: the old file may stay under a hidden name until the lookup ended; a later list deletes it.
        (await replace.ShouldNotBeNull()).IsSuccess.ShouldBeTrue();
        found.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.ListDaysAsync(Token)).Value.ShouldBe([SyntheticDay]);
        Names(directory).ShouldBe([SyntheticName]);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The explicit Dispose is the step the test checks.")]
    public async Task ReplaceAsync_StoredDayNotOpen_TakesTheWorkingFileOver()
    {
        // Arrange: .NET renames over a file that isn't open on every system.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var day = await MinistryAsync();
        var workingFile = day.CurrentPath;
        var moves = MoveLog(store);

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert: the working file is now the stored day, which disposing the day leaves.
        result.IsSuccess.ShouldBeTrue();
        moves.ShouldBe(SwapOfAClosedFile);
        File.Exists(workingFile).ShouldBeFalse();
        day.CurrentPath.ShouldBe(directory.File(MinistryName));
        day.Dispose();
        Names(directory).ShouldBe([MinistryName]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceAsync_RenameOverTheDayRefused_SetsItAsideFirst(bool unauthorized)
    {
        // Arrange
        var faker = NewFaker();
        var second = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(Hashes(faker, 1), []));
        RefuseOverwrites(store, unauthorized);
        var moves = MoveLog(store);
        var deleted = RecordDeletes(store);
        using var day = await SyntheticAsync(second, []);

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        moves.ShouldBe(SwapAside);
        deleted.ShouldHaveSingleItem().ShouldStartWith(".deleted-");
        Names(directory).ShouldBe([SyntheticName]);
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceAsync_DayCantBeSetAside_ThrowsAndKeepsIt(bool unauthorized)
    {
        // Arrange
        var first = Hashes(NewFaker(), 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        RefuseOverwrites(store);
        FailMoves(store, (source, _) => Path.GetFileName(source) == SyntheticName, () => Refusal(unauthorized));
        using var day = await SyntheticAsync(Hashes(NewFaker(), 2), []);
        var workingFile = day.CurrentPath;

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ReplaceAsync(day, Token));

        // Assert
        exception.Message.ShouldBe(Refusal(unauthorized).Message);
        Names(directory).ShouldBe([SyntheticName]);
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceAsync_NewDayCantTakeThePlace_PutsTheOldDayBackAndThrows(bool unauthorized)
    {
        // Arrange: the day was set aside, then the rename into place fails.
        var first = Hashes(NewFaker(), 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        RefuseOverwrites(store);
        FailMoves(store, ImportToDay, () => Refusal(unauthorized));
        var moves = MoveLog(store);
        using var day = await SyntheticAsync(Hashes(NewFaker(), 2), []);
        var workingFile = day.CurrentPath;

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ReplaceAsync(day, Token));

        // Assert
        exception.Message.ShouldBe(Refusal(unauthorized).Message);
        moves.ShouldBe([.. SwapAside, ".deleted- -> day", ".import- -> work"]);
        Names(directory).ShouldBe([SyntheticName]);
        day.CurrentPath.ShouldBe(workingFile);
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceAsync_OldDayCantGoBackEither_ThrowsTheSwapsFailure(bool unauthorized)
    {
        // Arrange: nothing can take the day's name once the day was set aside.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        RefuseOverwrites(store);
        FailMoves(store, ImportToDay, () => new IOException("The swap failed."));
        FailMoves(store, (source, _) => Path.GetFileName(source).StartsWith(".deleted-", StringComparison.Ordinal), () => Refusal(unauthorized));
        using var day = await MinistryAsync();

        // Act
        var exception = await Should.ThrowAsync<IOException>(() => store.ReplaceAsync(day, Token));

        // Assert: the day is missing now, and a later list deletes its hidden file.
        exception.Message.ShouldBe("The swap failed.");
        Names(directory).ShouldHaveSingleItem().ShouldStartWith(".deleted-");
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReplaceAsync_DayGoneBeforeItIsSetAside_StoresTheNewDay()
    {
        // Arrange: another process deletes the day just before it is set aside.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        RefuseOverwrites(store);
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (Path.GetFileName(source) == MinistryName)
                File.Delete(source);
            move(source, destination, overwrite);
        };
        using var day = await MinistryAsync();

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Names(directory).ShouldBe([MinistryName]);
        day.CurrentPath.ShouldBe(directory.File(MinistryName));
    }

    [Fact]
    public async Task ReplaceAsync_AnotherProcessStoresTheDayBetweenTheRenames_KeepsItsFileAndSucceeds()
    {
        // Arrange
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        byte[] theirs = [1, 2, 3];
        RefuseOverwrites(store);
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (!overwrite && ImportToDay(source, destination))
                File.WriteAllBytes(destination, theirs);
            move(source, destination, overwrite);
        };
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Names(directory).ShouldBe([MinistryName]);
        (await File.ReadAllBytesAsync(directory.File(MinistryName), Token)).ShouldBe(theirs);
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
    }

    [Fact]
    public async Task ReplaceAsync_DayNotStored_TakesNothingFromTheDay()
    {
        // Arrange
        var (store, directory) = await DiskStoreWithAsync();
        var moves = MoveLog(store);
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(MinistryDay);
        moves.ShouldBeEmpty();
        directory.Files().ShouldBeEmpty();
        day.CurrentPath.ShouldBe(workingFile);
    }

    [Fact]
    public async Task ReplaceAsync_OpenDayDeletedByAnotherProcess_ReturnsNotFoundAndDropsIt()
    {
        // Arrange: the store has the day open, and another process takes its file away.
        var first = Hashes(NewFaker(), 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        File.Move(directory.File(SyntheticName), Work.File("moved-away.bin"));

        // Act
        var result = await store.ReplaceAsync(await SyntheticAsync(first, []), Token);

        // Assert: a lookup doesn't check the file of an open day, so it would still answer from the lease.
        result.IsFailure.ShouldBeTrue();
        ShouldBeDayNotFound(await store.FindAsync(SyntheticDay, [StoreDays.Hash(first[0])], Token), SyntheticDay);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Keep)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task ReplaceAsync_DayWithDamagedBlocks_IsRefusedWithItsFirstBlock(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: a day the refresher opened from a damaged archive (#553), which even a store that keeps damaged days doesn't swap in.
        var first = Hashes(NewFaker(), 1);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory, damagedDay);
        (await store.ImportAsync(await SyntheticAsync(first, []), Token)).IsSuccess.ShouldBeTrue();
        var (day, _, _) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        using var dayScope = day;

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(BlockDays.BlockOffset(1));
        error.Message.ShouldBe("A block of the day's file doesn't match its checksum, and only a whole day replaces a stored one.");
        File.Exists(day.CurrentPath).ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ReplaceAsync_DayStoredElsewhere_SwapsInAFlushedCopy()
    {
        // Arrange: the day's file already belongs to another store, so this one copies it.
        using var day = await MinistryAsync();
        var (_, other) = await DiskStoreWithAsync(day);
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var flushed = new List<string>();
        var open = store.Days.OpenCopy;
        store.Days.OpenCopy = path =>
        {
            flushed.Add(Path.GetFileName(path));
            return open(path);
        };

        // Act
        var result = await store.ReplaceAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        flushed.ShouldHaveSingleItem().ShouldStartWith(".import-");
        Names(directory).ShouldBe([MinistryName]);
        Names(other).ShouldBe([MinistryName]);
        day.CurrentPath.ShouldBe(other.File(MinistryName));
    }

    [Fact]
    public async Task ReplaceAsync_CopyCantTakeThePlace_DeletesTheCopy()
    {
        // Arrange
        using var day = await MinistryAsync();
        var (_, other) = await DiskStoreWithAsync(day);
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        FailMoves(store, ImportToDay, () => new IOException("In use."));

        // Act
        await Should.ThrowAsync<IOException>(() => store.ReplaceAsync(day, Token));

        // Assert
        Names(directory).ShouldBe([MinistryName]);
        Names(other).ShouldBe([MinistryName]);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task ReplaceAsync_DisposedStore_ThrowsObjectDisposedException()
    {
        // Arrange
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        store.Dispose();

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(async () => await store.ReplaceAsync(await MinistryAsync(), Token));
    }

    [Fact]
    public async Task ReplaceAsync_ConcurrentLookups_AnswerFromTheOldOrTheNewDay()
    {
        // Arrange: both days have the first hash, and each replace has a file of its own. Lookups run on other threads until the last one.
        var faker = NewFaker();
        var hashes = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(hashes, []));
        (await FindAsync(store, SyntheticDay, hashes[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        using var stop = new CancellationTokenSource();
        var lookups = StartLookups(store, StoreDays.Hash(hashes[0]), stop.Token);

        // Act
        for (var i = 0; i < 20; i++)
            (await store.ReplaceAsync(await SyntheticAsync(hashes, []), Token)).IsSuccess.ShouldBeTrue();
        await stop.CancelAsync();

        // Assert
        foreach (var wrong in await Task.WhenAll(lookups))
            wrong.ShouldBeEmpty();
        (await store.ListDaysAsync(Token)).Value.ShouldBe([SyntheticDay]);
        Names(directory).ShouldBe([SyntheticName]);
    }

    private static List<Task<List<string>>> StartLookups(WhiteListFlatFileDiskStore store, WhiteListFlatFileHash hash, CancellationToken stopped)
        => Enumerable.Range(0, 4).Select(_ => Task.Run(() => WrongAnswersAsync(store, hash, stopped), Token)).ToList();

    // Looks the hash up until the test stops it, and returns the answers that are neither a match nor the day missing, which is the
    // accepted gap between the two renames of a file open on Windows.
    private static async Task<List<string>> WrongAnswersAsync(WhiteListFlatFileDiskStore store, WhiteListFlatFileHash hash, CancellationToken stopped)
    {
        var wrong = new List<string>();
        while (!stopped.IsCancellationRequested)
        {
            var found = await store.FindAsync(SyntheticDay, [hash], Token);
            if (found.IsFailure && found.Errors[0] is not WhiteListFlatFileDayNotFoundError)
                wrong.Add(found.Errors[0].Message);
            if (found.IsSuccess && found.Value != WhiteListFlatFileMatch.Active(0))
                wrong.Add("no match");
        }

        return wrong;
    }

    private static Exception Refusal(bool unauthorized) => unauthorized ? new UnauthorizedAccessException("Denied.") : new IOException("In use.");

    // Makes a rename over an existing file fail, as Windows does for a file that is open or mapped; the other renames go through.
    private static void RefuseOverwrites(WhiteListFlatFileDiskStore store, bool unauthorized = true)
    {
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (overwrite)
                throw Refusal(unauthorized);
            move(source, destination, overwrite);
        };
    }

    // Records the store's renames, also the refused ones, by the kind of their names: -> for a plain rename, => for one that overwrites.
    private static List<string> MoveLog(WhiteListFlatFileDiskStore store)
    {
        var moves = new List<string>();
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            moves.Add(Kind(source) + (overwrite ? " => " : " -> ") + Kind(destination));
            move(source, destination, overwrite);
        };
        return moves;

        static string Kind(string path)
        {
            var name = Path.GetFileName(path);
            return name.Length == MinistryName.Length ? "day" : name[0] == '.' ? name.Split('-')[0] + "-" : "work";
        }
    }
}
