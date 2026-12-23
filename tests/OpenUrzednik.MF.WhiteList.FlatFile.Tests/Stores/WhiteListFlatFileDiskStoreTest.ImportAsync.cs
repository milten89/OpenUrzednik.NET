using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task ImportAsync_WorkingFile_IsTakenOverWithoutACopy()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var day = await MinistryAsync();
        var workingFile = day.CurrentPath;
        var store = CreateDiskStore(out var directory);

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
    public async Task ImportAsync_DayMapped_ReplacesItAndLeavesNoHiddenFile()
    {
        // Arrange
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var result = await store.ImportAsync(await SyntheticAsync(second, []), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        Names(directory).ShouldBe(["20261212.bin"]);
    }

    [Fact]
    public async Task ImportAsync_DirectoryMissing_CreatesIt()
    {
        // Arrange
        using var parent = new TempDirectory();
        var path = parent.File("a") + Path.DirectorySeparatorChar + "b";
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = path });

        // Act
        var result = await store.ImportAsync(await MinistryAsync(), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        File.Exists(path + Path.DirectorySeparatorChar + "20191121.bin").ShouldBeTrue();
    }

    [Fact]
    public async Task ImportAsync_WriteFails_ThrowsAndLeavesTheDaysAsTheyWere()
    {
        // Arrange: a directory where the day's file belongs makes the final rename fail on every operating system.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        Directory.CreateDirectory(directory.File("20261212.bin"));
        var day = await SyntheticAsync(Hashes(NewFaker(), 1), []);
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
        File.WriteAllBytes(path, [1]);
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = path });
        var day = await MinistryAsync();
        var workingFile = day.CurrentPath;

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => store.ImportAsync(day, Token));
        File.Exists(workingFile).ShouldBeTrue();
    }

    [Fact]
    public async Task ImportAsync_DisposedDay_ThrowsObjectDisposedException()
    {
        // Arrange
        var day = await MinistryAsync();
        day.Dispose();
        var store = CreateDiskStore(out var directory);

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ImportAsync(day, Token));
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_DayNotMapped_ReplacesItInOneRename()
    {
        // Arrange
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        var deleted = RecordDeletes(store);

        // Act
        var result = await store.ImportAsync(await SyntheticAsync(second, []), Token);

        // Assert: the new file replaced the old one in place; no old file was renamed away to be deleted.
        result.IsSuccess.ShouldBeTrue();
        deleted.ShouldBeEmpty();
        Names(directory).ShouldBe(["20261212.bin"]);
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task ImportAsync_StoredDayCantBeReplaced_RenamesItAwayAndDeletesIt()
    {
        // Arrange: the system refuses to replace the stored day in one rename, as Windows does while it is mapped.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (overwrite)
                throw new IOException("Mapped.");
            move(source, destination, overwrite);
        };
        var deleted = RecordDeletes(store);

        // Act
        var result = await store.ImportAsync(await SyntheticAsync(second, []), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        deleted.ShouldHaveSingleItem().ShouldStartWith(".deleted-");
        Names(directory).ShouldBe(["20261212.bin"]);
        (await FindAsync(store, SyntheticDay, second[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAsync_ReplaceFails_ThrowsAndRestoresTheStoredDay(bool unauthorized)
    {
        // Arrange: the new file can't take the stored day's name, neither over it nor after it was renamed away.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        FailMoves(store, ImportToDay, () => unauthorized ? new UnauthorizedAccessException("Denied.") : new IOException("In use."));
        var day = await SyntheticAsync(Hashes(faker, 1), []);
        var workingFile = day.CurrentPath;

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert: the stored day is back under its name, and the day keeps its working file.
        exception.ShouldBeOfType(unauthorized ? typeof(UnauthorizedAccessException) : typeof(IOException));
        Names(directory).ShouldBe(["20261212.bin"]);
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        day.CurrentPath.ShouldBe(workingFile);
        File.Exists(workingFile).ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAsync_AnotherProcessStoredTheDayMeanwhile_KeepsItsFile(bool unauthorized)
    {
        // Arrange: the stored day can't be replaced (it is mapped); while it is renamed away, another process stores the day under its
        // name, and the system refuses a rename onto an existing file.
        var faker = NewFaker();
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(Hashes(faker, 1), []));
        byte[] theirs = [1, 2, 3];
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (ImportToDay(source, destination))
            {
                if (File.Exists(destination))
                    throw new IOException("Mapped.");
                File.WriteAllBytes(destination, theirs);
                if (!overwrite)
                    throw unauthorized ? new UnauthorizedAccessException("Exists.") : new IOException("Exists.");
            }

            move(source, destination, overwrite);
        };
        var day = await SyntheticAsync(Hashes(faker, 1), []);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert: their file stays; the old one is left hidden for the next list to delete.
        exception.ShouldBeOfType(unauthorized ? typeof(UnauthorizedAccessException) : typeof(IOException));
        File.ReadAllBytes(directory.File("20261212.bin")).ShouldBe(theirs);
        Names(directory).Length.ShouldBe(2);
        Names(directory).ShouldContain(name => name.StartsWith(".deleted-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImportAsync_FailsAfterTakingTheWorkingFile_PutsItBackAndDeletesNothing()
    {
        // Arrange
        var store = CreateDiskStore(out var directory);
        FailMoves(store, ImportToDay, () => new IOException("In use."));
        var deleted = RecordDeletes(store);
        var day = await MinistryAsync();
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
    public async Task ImportAsync_WorkingFileCantGoBack_DeletesIt(bool unauthorized)
    {
        // Arrange: the import fails, and so does moving the working file back where it was.
        var store = CreateDiskStore(out var directory);
        var day = await MinistryAsync();
        var workingFile = day.CurrentPath;
        FailMoves(store, ImportToDay, () => new IOException("In use."));
        FailMoves(store, (_, destination) => destination == workingFile,
            () => unauthorized ? new UnauthorizedAccessException("Denied.") : new IOException("In use."));
        var deleted = RecordDeletes(store);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => store.ImportAsync(day, Token));

        // Assert: no file of the import stays in the store's directory.
        exception.ShouldBeAssignableTo<IOException>();
        Names(directory).ShouldBeEmpty();
        deleted.ShouldHaveSingleItem().ShouldStartWith(".import-");
    }

    [Fact]
    public async Task ImportAsync_DayStoredElsewhere_CopiesItAndDeletesTheCopyOnFailure()
    {
        // Arrange: the day's file already belongs to another store, so this import copies it.
        var day = await MinistryAsync();
        var (_, other) = await DiskStoreWithAsync(day);
        var store = CreateDiskStore(out var directory);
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
