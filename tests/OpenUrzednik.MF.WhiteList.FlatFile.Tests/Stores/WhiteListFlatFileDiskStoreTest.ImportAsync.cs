using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task ImportAsync_DayWithDamagedBlocksAndDamagedDaysNotKept_RefusesItWithItsFirstBlock(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: a day the refresher opened from a damaged archive (#553); the first lookup would remove or quarantine it.
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory, damagedDay);
        var (day, _, _) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        using var dayScope = day;

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(BlockDays.BlockOffset(1));
        error.Message.ShouldBe("A block of the day's file doesn't match its checksum, and the hot store removes or quarantines a damaged day, so it doesn't import it.");
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        directory.Files().ShouldBeEmpty();
        File.Exists(day.CurrentPath).ShouldBeTrue();
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The explicit Dispose is the step the test checks.")]
    public async Task ImportAsync_WorkingFile_IsTakenOverWithoutACopy()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var day = await MinistryAsync();
        var workingFile = day.CurrentPath;
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert: the working file is now the stored day; the day reads it there and disposing the day leaves it.
        result.IsSuccess.ShouldBeTrue();
        File.Exists(workingFile).ShouldBeFalse();
        Names(directory).ShouldBe(["20191121.bin"]);
        day.CurrentPath.ShouldBe(directory.File("20191121.bin"));
        using (var reader = day.OpenActive())
            (await FlatFileSamples.ReadAllAsync(reader, 32)).Count.ShouldBe(ArchiveFixtures.ActiveCount);
        day.Dispose();
        Names(directory).ShouldBe(["20191121.bin"]);
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_DayOpenedFromABinaryFile_IsTakenOverAndAnswersLookups()
    {
        // Arrange: a day the download client opened from a kept binary day file (OpenBinaryAsync), as a restart restores one.
        var (active, _) = await MinistryHashesAsync();
        var bytes = await StoredMinistryBytesAsync();
        using var work = new TempDirectory();
        using var httpClient = new HttpClient();
        var client = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = work.FullPath });
        using var file = new MemoryStream(bytes);
        using var day = (await client.OpenBinaryAsync(MinistryDay, file, Token)).Value;
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        work.Files().ShouldBeEmpty();
        Names(directory).ShouldBe(["20191121.bin"]);
        (await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token)).ShouldBe(bytes);
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_DamagedDayKeptAndRestoredWithItsTimestamp_ChecksTheDayAgain()
    {
        // Arrange: a good copy restored over the kept damaged file with its length and last write time (a bit flip changes neither)
        // looks like the damaged file to the store, until an import of the day forgets the damage.
        var (active, _) = await MinistryHashesAsync();
        var good = await StoredMinistryBytesAsync();
        var (store, _, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);
        ShouldBeDamaged(await store.FindAsync(MinistryDay, [active[0]], Token));
        var damagedTime = File.GetLastWriteTimeUtc(path);
        await File.WriteAllBytesAsync(path, good, Token);
        File.SetLastWriteTimeUtc(path, damagedTime);
        ShouldBeDamaged(await store.FindAsync(MinistryDay, [active[0]], Token));

        // Act
        var result = await store.ImportAsync(await MinistryAsync(), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_DayStored_KeepsItAndLeavesTheWorkingFileToTheDay()
    {
        // Arrange
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        var stored = await File.ReadAllBytesAsync(directory.File("20261212.bin"), Token);
        var moves = new List<string>();
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            moves.Add(Path.GetFileName(destination));
            move(source, destination, overwrite);
        };
        using var day = await SyntheticAsync(Hashes(faker, 1), []);
        var workingFile = day.CurrentPath;

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert: nothing was moved or copied; the stored file is the same, and the day still owns its working file.
        result.IsSuccess.ShouldBeTrue();
        moves.ShouldBeEmpty();
        Names(directory).ShouldBe(["20261212.bin"]);
        (await File.ReadAllBytesAsync(directory.File("20261212.bin"), Token)).ShouldBe(stored);
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_MappedDayMovedAwayByAnotherProcess_FindAnswersFromTheNewDay()
    {
        // Arrange: the day is mapped, then another process takes its file away (as its delete does).
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        File.Move(directory.File("20261212.bin"), Work.File("moved-away.bin"));

        // Act
        var result = await store.ImportAsync(await SyntheticAsync(second, []), Token);

        // Assert: the cached mapping of the old file is retired, so a lookup without a check of the file maps the new one.
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_DirectoryMissing_CreatesIt()
    {
        // Arrange
        using var parent = new TempDirectory();
        var path = Path.Join(parent.File("a"), "b");
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = path });

        // Act
        var result = await store.ImportAsync(await MinistryAsync(), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        File.Exists(Path.Join(path, "20191121.bin")).ShouldBeTrue();
    }

    [Fact]
    public async Task ImportAsync_WriteFails_ThrowsAndLeavesTheDaysAsTheyWere()
    {
        // Arrange: a directory where the day's file belongs makes the final rename fail on every operating system.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        Directory.CreateDirectory(directory.File("20261212.bin"));
        using var day = await SyntheticAsync(Hashes(NewFaker(), 1), []);
        var workingFile = day.CurrentPath;

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert: no partial file, the day keeps its working file, and the stored day is unchanged.
        exception.ShouldSatisfyAllConditions(() => (exception is IOException || exception is UnauthorizedAccessException).ShouldBeTrue(exception.GetType().Name));
        Names(directory).ShouldBe(["20191121.bin"]);
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
    }

    [Fact]
    public async Task ImportAsync_DirectoryIsAFile_ThrowsIOExceptionAndKeepsTheWorkingFile()
    {
        // Arrange
        using var parent = new TempDirectory();
        var path = parent.File("store");
        await File.WriteAllBytesAsync(path, [1], Token);
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = path });
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => store.ImportAsync(day, Token));
        File.Exists(workingFile).ShouldBeTrue();
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task ImportAsync_DisposedDay_ThrowsObjectDisposedException()
    {
        // Arrange
        var day = await MinistryAsync();
        day.Dispose();
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ImportAsync(day, Token));
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_AnotherProcessStoresTheDayMeanwhile_KeepsItsFileAndSucceeds()
    {
        // Arrange: just before the import renames its file into place, another process stores the day under its name.
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        byte[] theirs = [1, 2, 3];
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (ImportToDay(source, destination))
                File.WriteAllBytes(destination, theirs);
            move(source, destination, overwrite);
        };
        var deleted = RecordDeletes(store);
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert: their file stays, no file of the import is left, and the day keeps its working file.
        result.IsSuccess.ShouldBeTrue();
        (await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token)).ShouldBe(theirs);
        Names(directory).ShouldBe(["20191121.bin"]);
        deleted.ShouldBeEmpty();
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
    }

    [Fact]
    public async Task ImportAsync_AnotherProcessStoresTheDayAndTheRenameIsDenied_Throws()
    {
        // Arrange: the day is there after the failure, but only an IOException means the name was taken.
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        byte[] theirs = [1, 2, 3];
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (ImportToDay(source, destination))
            {
                File.WriteAllBytes(destination, theirs);
                throw new UnauthorizedAccessException("Denied.");
            }

            move(source, destination, overwrite);
        };
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act & Assert
        await Should.ThrowAsync<UnauthorizedAccessException>(() => store.ImportAsync(day, Token));
        Names(directory).ShouldBe(["20191121.bin"]);
        day.CurrentPath.ShouldBe(workingFile);
    }

    [Fact]
    public async Task ImportAsync_FailsAfterTakingTheWorkingFile_PutsItBackAndDeletesNothing()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        FailMoves(store, ImportToDay, () => new IOException("In use."));
        var deleted = RecordDeletes(store);
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert
        exception.ShouldBeAssignableTo<IOException>();
        Names(directory).ShouldBeEmpty();
        deleted.ShouldBeEmpty();
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The explicit Dispose is the step the test checks.")]
    public async Task ImportAsync_WorkingFileCantGoBack_LeavesItToTheDay(bool unauthorized)
    {
        // Arrange: the import fails, and so does moving the working file back where it was.
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        var day = await MinistryAsync();
        var workingFile = day.CurrentPath;
        FailMoves(store, ImportToDay, () => new IOException("In use."));
        FailMoves(store, (_, destination) => destination == workingFile,
            () => unauthorized ? new UnauthorizedAccessException("Denied.") : new IOException("In use."));
        var deleted = RecordDeletes(store);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert: the store deletes nothing of the day's; the file stays under the hidden name, the day's, and disposing the day deletes it.
        exception.ShouldBeAssignableTo<IOException>();
        deleted.ShouldBeEmpty();
        var hidden = Names(directory).ShouldHaveSingleItem();
        hidden.ShouldMatch(@"^\.import-[0-9a-f]{32}\.bin$");
        day.CurrentPath.ShouldBe(directory.File(hidden));
        using (var reader = day.OpenActive())
            (await FlatFileSamples.ReadAllAsync(reader, 32)).Count.ShouldBe(ArchiveFixtures.ActiveCount);
        day.Dispose();
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_AnotherProcessStoresTheDayAndTheWorkingFileCantGoBack_LeavesItToTheDay()
    {
        // Arrange: another process stores the day just before the rename, and the working file can't go back where it was.
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        using var day = await MinistryAsync();
        var workingFile = day.CurrentPath;
        byte[] theirs = [1, 2, 3];
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (destination == workingFile)
                throw new IOException("In use.");
            if (ImportToDay(source, destination))
                File.WriteAllBytes(destination, theirs);
            move(source, destination, overwrite);
        };
        var deleted = RecordDeletes(store);

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert: their day stays, and the day's own file is never deleted by the store.
        result.IsSuccess.ShouldBeTrue();
        deleted.ShouldBeEmpty();
        (await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token)).ShouldBe(theirs);
        File.Exists(day.CurrentPath).ShouldBeTrue();
        Path.GetFileName(day.CurrentPath).ShouldStartWith(".import-");
    }

    [Fact]
    public async Task ImportAsync_DayStoredElsewhere_FlushesTheWholeCopyToTheDiskBeforeTheRename()
    {
        // Arrange: the day's file already belongs to another store, so this import copies it.
        using var day = await MinistryAsync();
        var (_, other) = await DiskStoreWithAsync(day);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        var opened = new List<(string Name, FlushRecordingFileStream File)>();
        store.Days.OpenCopy = path =>
        {
            var file = new FlushRecordingFileStream(path, FileMode.Open);
            opened.Add((Path.GetFileName(path), file));
            return file;
        };

        // Act
        var result = await store.ImportAsync(day, Token);

        // Assert: the hidden copy, whole, went to the disk; then it became the stored day.
        result.IsSuccess.ShouldBeTrue();
        var length = new FileInfo(other.File("20191121.bin")).Length;
        opened.Count.ShouldBe(1);
        opened[0].Name.ShouldStartWith(".import-");
        opened[0].File.Flushes.ShouldContain((true, 0L, length));
        Names(directory).ShouldBe(["20191121.bin"]);
        (await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token)).ShouldBe(await File.ReadAllBytesAsync(other.File("20191121.bin"), Token));
    }

    [Fact]
    public async Task ImportAsync_DayStoredElsewhere_CopiesItAndDeletesTheCopyOnFailure()
    {
        // Arrange: the day's file already belongs to another store, so this import copies it.
        using var day = await MinistryAsync();
        var (_, other) = await DiskStoreWithAsync(day);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        FailMoves(store, ImportToDay, () => new IOException("In use."));

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert
        exception.ShouldBeAssignableTo<IOException>();
        Names(directory).ShouldBeEmpty();
        Names(other).ShouldBe(["20191121.bin"]);
        day.CurrentPath.ShouldBe(other.File("20191121.bin"));
    }
}
