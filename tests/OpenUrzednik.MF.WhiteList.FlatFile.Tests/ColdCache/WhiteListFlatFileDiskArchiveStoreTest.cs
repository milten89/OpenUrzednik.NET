using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

// Runs the archive store contract on the disk archive store, each store in a directory of its own that the first save creates, and
// adds the store's own cases: file names, failing writes and renames, refused deletes, other files and the size limit.
public sealed class WhiteListFlatFileDiskArchiveStoreTest : WhiteListFlatFileArchiveStoreContractTest
{
    protected override IWhiteListFlatFileArchiveStore CreateStore() => CreateDiskStore(out _);

    // A store in a directory "cold" that doesn't exist yet, inside a temp directory the fixture disposes.
    private WhiteListFlatFileDiskArchiveStore CreateDiskStore(out string directory, Func<string, Stream>? createFile = null,
        Action<Stream>? flushToDisk = null, Action<string, string>? moveFile = null, Action<string>? deleteFile = null, long? maxTotalBytes = null,
        Func<string, FileStream?>? openFile = null)
    {
        var parent = new TempDirectory();
        Disposables.Add(parent);
        directory = parent.File("cold");
        var store = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = directory })
        {
            MaxTotalBytes = maxTotalBytes,
        };
        return new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = directory })
        {
            CreateFile = createFile ?? store.CreateFile,
            FlushToDisk = flushToDisk ?? store.FlushToDisk,
            MoveFile = moveFile ?? store.MoveFile,
            DeleteFile = deleteFile ?? store.DeleteFile,
            OpenFile = openFile ?? store.OpenFile,
            MaxTotalBytes = maxTotalBytes,
        };
    }

    private static string[] Names(string directory) => Directory.GetFiles(directory).Select(path => Path.GetFileName(path)!).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task SaveAsync_FirstSave_CreatesTheDirectoryWithOneFileNamedByTheDay()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);
        Directory.Exists(directory).ShouldBeFalse();

        // Act
        await SaveAsync(sut, Day3, Bytes(1));

        // Assert
        Names(directory).ShouldBe(["20191121.archive"]);
        (await File.ReadAllBytesAsync(Path.Join(directory, "20191121.archive"), Token)).ShouldBe(Bytes(1));
    }

    [Fact]
    public async Task SaveAsync_Always_FlushesTheFileToTheDiskBeforeTheRename()
    {
        // Arrange
        string? flushedWhile = null;
        var directory = "";
        var sut = CreateDiskStore(out var created, flushToDisk: file =>
        {
            file.ShouldBeOfType<FileStream>();
            flushedWhile = string.Join(",", Names(directory));
        });
        directory = created;

        // Act
        await SaveAsync(sut, Day3, Bytes(1));

        // Assert: one hidden save file, no day file yet.
        flushedWhile.ShouldNotBeNull().ShouldMatch("^\\.save-[0-9a-f]{32}\\.archive$");
        Names(directory).ShouldBe(["20191121.archive"]);
    }

    [Fact]
    public async Task SaveAsync_WriteFails_ThrowsAndLeavesTheStoredArchivesAsTheyWere()
    {
        // Arrange
        var failing = false;
        var sut = CreateDiskStore(out var directory, createFile: path =>
        {
            var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
            return failing ? new FullDiskStream(file) : file;
        });
        await SaveAsync(sut, Day2, Bytes(1));
        failing = true;
        using var archive = new MemoryStream(Bytes(2));

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await sut.SaveAsync(Day3, archive, Token));
        Names(directory).ShouldBe(["20191120.archive"]);
    }

    [Fact]
    public async Task SaveAsync_ArchiveReadFails_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);
        await SaveAsync(sut, Day2, Bytes(1));
        using var archive = new OpenUrzednik.TestCommon.DelegateStream(canReadFunc: () => true, readFunc: (_, _, _) => throw new IOException("The store broke."));

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await sut.SaveAsync(Day3, archive, Token));
        Names(directory).ShouldBe(["20191120.archive"]);
    }

    [Fact]
    public async Task SaveAsync_AnotherProcessSavedTheDayMeanwhile_KeepsItsArchive()
    {
        // Arrange: the other process's file appears just before the rename, which then fails.
        var sut = CreateDiskStore(out var directory, moveFile: (source, destination) =>
        {
            File.WriteAllBytes(destination, Bytes(7));
            File.Move(source, destination);
        });

        // Act
        await SaveAsync(sut, Day3, Bytes(1));

        // Assert
        Names(directory).ShouldBe(["20191121.archive"]);
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(7));
    }

    [Fact]
    public async Task SaveAsync_RenameFails_ThrowsAndLeavesNoFile()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory, moveFile: static (_, _) => throw new IOException("The file system refused."));
        using var archive = new MemoryStream(Bytes(1));

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await sut.SaveAsync(Day3, archive, Token));
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveAsync_DefaultFlush_FlushesTheFileToTheDisk()
    {
        // Arrange: the store's own flush, on a file that records it.
        FlushRecordingFileStream? file = null;
#pragma warning disable IDISP001, IDISP003 // The store disposes the file it creates; the test keeps it only to read what it recorded.
        var sut = CreateDiskStore(out _, createFile: path => file = new FlushRecordingFileStream(path, FileMode.CreateNew));
#pragma warning restore IDISP001, IDISP003

        // Act
        await SaveAsync(sut, Day3, Bytes(1));

        // Assert
        file.ShouldNotBeNull().Flushes.ShouldContain((true, 40L, 40L));
    }

    [Fact]
    public async Task SaveAsync_Cancelled_ThrowsBeforeItCreatesTheDirectory()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);
        using var archive = new MemoryStream(Bytes(1));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await sut.SaveAsync(Day3, archive, new CancellationToken(canceled: true)));
        Directory.Exists(directory).ShouldBeFalse();
    }

    [Fact]
    public async Task SaveAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the archive's first read completes later on the thread pool, after the save awaits the copy.
        var sut = CreateDiskStore(out _);
        var schedule = new YieldSchedule(1);
        using var archive = new YieldingStream(new MemoryStream(Bytes(1)), schedule);
        Task<Core.OpenUrzednikResult>? save = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => save = sut.SaveAsync(Day3, archive, Token), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        (await save!).IsSuccess.ShouldBeTrue();
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(1));
    }

    [Fact]
    public async Task SaveAsync_AnotherProcessSavedTheDayMeanwhile_LeavesTheSizeLimitToIt()
    {
        // Arrange: over the limit with the other process's archive, which that process's own save trims after its rename.
        var sut = CreateDiskStore(out _, moveFile: (source, destination) =>
        {
            File.WriteAllBytes(destination, Bytes(7));
            File.Move(source, destination);
        }, maxTotalBytes: 100);
        await SaveAsync(sut, Day1, Bytes(1));
        await SaveAsync(sut, Day2, Bytes(2));

        // Act
        await SaveAsync(sut, Day3, Bytes(3));

        // Assert
        (await ListDaysAsync(sut)).Select(a => a.Date).ShouldBe([Day1, Day2, Day3]);
    }

    [Fact]
    public async Task OpenAsync_StoredDay_ReturnsAFileThatReadsAsynchronously()
    {
        // Arrange
        var sut = CreateDiskStore(out _);
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        using var stream = (await sut.OpenAsync(Day3, Token)).Value;

        // Assert
        stream.ShouldBeOfType<FileStream>().IsAsync.ShouldBeTrue();
    }

    [Fact]
    public async Task OpenAsync_MissingDay_ReturnsArchiveNotFoundErrorWithTheDay()
    {
        // Arrange
        var sut = CreateDiskStore(out _);

        // Act
        var result = await sut.OpenAsync(new DateTime(2019, 11, 21, 15, 30, 0, DateTimeKind.Utc), Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileArchiveNotFoundError>();
        error.Date.ShouldBe(Day3);
        error.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        error.Message.ShouldBe("The archive store doesn't have the flat file of the requested day.");
    }

    [Fact]
    public async Task OpenPreviousAsync_NoPreviousArchive_ReturnsArchiveNotFoundErrorWithTheDay()
    {
        // Arrange
        var sut = CreateDiskStore(out _);
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        var result = await sut.OpenPreviousAsync(Day3, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileArchiveNotFoundError>().Date.ShouldBe(Day3);
    }

    [Fact]
    public async Task DeleteDayAsync_MissingDay_ReturnsArchiveNotFoundErrorWithTheDay()
    {
        // Arrange
        var sut = CreateDiskStore(out _);
        await SaveAsync(sut, Day2, Bytes(1));

        // Act
        var result = await sut.DeleteDayAsync(Day3, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileArchiveNotFoundError>().Date.ShouldBe(Day3);
    }

    [Fact]
    public async Task DeleteDayAsync_FileNotDeletableYet_HidesItAndTheNextListDeletesIt()
    {
        // Arrange: the first delete is refused, as Windows does while another process has the file open without delete sharing.
        var refusals = 0;
        var sut = CreateDiskStore(out var directory, deleteFile: path =>
        {
            if (refusals++ == 0)
                throw new IOException("In use.");
            File.Delete(path);
        });
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        var result = await sut.DeleteDayAsync(Day3, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await sut.OpenAsync(Day3, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<NotFoundError>();
        Names(directory).ShouldHaveSingleItem().ShouldMatch("^\\.deleted-[0-9a-f]{32}\\.archive$");
        (await ListDaysAsync(sut)).ShouldBeEmpty();
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeleteDayAsync_DeleteNotPermittedYet_HidesTheFile()
    {
        // Arrange
        var refusals = 0;
        var sut = CreateDiskStore(out var directory, deleteFile: path =>
        {
            if (refusals++ == 0)
                throw new UnauthorizedAccessException("Read-only.");
            File.Delete(path);
        });
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        var result = await sut.DeleteDayAsync(Day3, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Names(directory).ShouldHaveSingleItem().ShouldStartWith(".deleted-");
    }

    [Fact]
    public async Task DeleteDayAsync_RenameRefused_ThrowsAndKeepsTheDay()
    {
        // Arrange
        var refuse = false;
        var sut = CreateDiskStore(out var directory, moveFile: (source, destination) =>
        {
            if (refuse)
                throw new IOException("Locked.");
            File.Move(source, destination);
        });
        await SaveAsync(sut, Day3, Bytes(1));
        refuse = true;

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await sut.DeleteDayAsync(Day3, Token));
        Names(directory).ShouldBe(["20191121.archive"]);
    }

    [Fact]
    public async Task ListDaysAsync_OtherFiles_ListsOnlyTheArchivesAndLeavesTheOthers()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);
        await SaveAsync(sut, Day3, Bytes(1));
        string[] others = [".save-0123.archive", "notes.txt", "2019112.archive", "201911211.archive", "2019112a.archive", "20191321.archive",
            "20191121.archivx", "+2019112.archive"];
        foreach (var other in others)
            await File.WriteAllBytesAsync(Path.Join(directory, other), [1], Token);

        // Act
        var listed = await ListDaysAsync(sut);

        // Assert
        listed.ShouldBe([new WhiteListFlatFileArchiveInfo(Day3, 40)]);
        Names(directory).Length.ShouldBe(others.Length + 1);
    }

    [Theory]
    [InlineData("20191121.archive", true)]
    [InlineData("20191121.archivx", false)]
    [InlineData("20191121.next", true)]
    [InlineData("20191121.nexx", false)]
    [InlineData("201911211.next", false)]
    [InlineData("20191121.previous", true)]
    [InlineData("20191121.previouz", false)]
    [InlineData("2019112.previous", false)]
    [InlineData("2019112.archive", false)]
    [InlineData("201911211.archive", false)]
    [InlineData("2019112a.archive", false)]
    [InlineData("+2019112.archive", false)]
    [InlineData("20191131.archive", false)]
    public void TryParseName_Name_ReadsOnlyAValidDay(string name, bool valid)
    {
        // Act
        var parsed = WhiteListFlatFileDiskArchiveStore.TryParseName(name, out var day);

        // Assert
        parsed.ShouldBe(valid);
        day.ShouldBe(valid ? new DateOnly(2019, 11, 21) : default);
    }

    [Fact]
    public async Task ReplaceAsync_FirstWrite_CreatesTheDirectoryWithOneFileNamedByTheDay()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);

        // Act
        await ReplaceAsync(sut, Day3, Bytes(1));

        // Assert
        Names(directory).ShouldBe(["20191121.archive"]);
    }

    [Fact]
    public async Task ReplaceAsync_Cancelled_ThrowsBeforeItCreatesTheDirectory()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);
        using var archive = new MemoryStream(Bytes(1));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await sut.ReplaceAsync(Day3, archive, new CancellationToken(canceled: true)));
        Directory.Exists(directory).ShouldBeFalse();
    }

    [Fact]
    public async Task ReplaceAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the archive's first read completes later on the thread pool, after the replace awaits the copy.
        var sut = CreateDiskStore(out _);
        await SaveAsync(sut, Day3, Bytes(1));
        var schedule = new YieldSchedule(1);
        using var archive = new YieldingStream(new MemoryStream(Bytes(2)), schedule);
        Task<Core.OpenUrzednikResult>? replace = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => replace = sut.ReplaceAsync(Day3, archive, Token), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        (await replace!).IsSuccess.ShouldBeTrue();
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(2));
    }

    [Fact]
    public async Task ReplaceAsync_OverTheSizeLimit_DeletesTheOldestUntilTheRestFit()
    {
        // Arrange: 40 bytes each, at most 100.
        var sut = CreateDiskStore(out _, maxTotalBytes: 100);
        await SaveAsync(sut, Day1, Bytes(1));
        await SaveAsync(sut, Day2, Bytes(2));

        // Act
        await ReplaceAsync(sut, Day3, Bytes(3));

        // Assert
        (await ListDaysAsync(sut)).Select(a => a.Date).ShouldBe([Day2, Day3]);
    }

    [Fact]
    public async Task ReplaceAsync_DayStored_KeepsTwoFilesNamedByTheDay()
    {
        // Arrange
        var sut = CreateDiskStore(out var directory);
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        await ReplaceAsync(sut, Day3, Bytes(2));

        // Assert
        Names(directory).ShouldBe(["20191121.archive", "20191121.previous"]);
        (await File.ReadAllBytesAsync(Path.Join(directory, "20191121.previous"), Token)).ShouldBe(Bytes(1));
    }

    // A crash at each rename of a replace (the move of the written file to the next name, the old previous archive's discard, the
    // current archive's move to the previous name, the next archive's move to the current name) leaves the day readable: the old
    // archives before the first, the new one with the one it replaces after it; the day's next replace completes the steps first.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ReplaceAsync_CrashAtARename_LeavesTheLastGoodArchives(int crashAt)
    {
        // Arrange: archive 2 replaced archive 1; replacing it with archive 3 crashes.
        var moves = 0;
        var armed = false;
        var sut = CreateDiskStore(out var directory, moveFile: (source, destination) =>
        {
            if (armed && ++moves == crashAt)
                throw new IOException("The process stopped.");
            File.Move(source, destination);
        });
        await SaveAsync(sut, Day3, Bytes(1));
        await ReplaceAsync(sut, Day3, Bytes(2));
        armed = true;
        using var archive = new MemoryStream(Bytes(3));

        // Act
        await Should.ThrowAsync<IOException>(async () => await sut.ReplaceAsync(Day3, archive, Token));

        // Assert
        var restarted = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = directory });
        (await ReadAsync(restarted, Day3)).ShouldBe(crashAt == 1 ? Bytes(2) : Bytes(3));
        (await ReadPreviousAsync(restarted, Day3)).ShouldBe(crashAt == 1 ? Bytes(1) : Bytes(2));
        (await ListDaysAsync(restarted)).ShouldHaveSingleItem().Date.ShouldBe(Day3);
        Names(directory).ShouldNotContain(name => name.StartsWith(".save-", StringComparison.Ordinal));

        await ReplaceAsync(restarted, Day3, Bytes(4));
        (await ReadAsync(restarted, Day3)).ShouldBe(Bytes(4));
        (await ReadPreviousAsync(restarted, Day3)).ShouldBe(crashAt == 1 ? Bytes(2) : Bytes(3));
        Names(directory).ShouldBe(["20191121.archive", "20191121.previous"]);
    }

    [Fact]
    public async Task OpenAsync_DayOpenTwiceAtOnce_ReadsBoth()
    {
        // Arrange: two readers share the file. Without FileShare.Read the second open fails: on Windows by the share mode, on Unix by
        // the exclusive lock .NET takes for FileShare.None.
        var sut = CreateDiskStore(out _);
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        using var first = (await sut.OpenAsync(Day3, Token)).Value;
        using var second = (await sut.OpenAsync(Day3, Token)).Value;

        // Assert
        first.ReadByte().ShouldBe(Bytes(1)[0]);
        second.ReadByte().ShouldBe(Bytes(1)[0]);
    }

    [Theory]
    [InlineData(3, 4)]
    [InlineData(4, 3)]
    public async Task OpenAsync_ReplaceRenamesBetweenTheTries_OpensTheNewArchive(int lastRenameBefore, int expectedOpens)
    {
        // Arrange: a replace running meanwhile writes the next file and moves the current archive to the previous name after the
        // first try (the next file) missed, and moves the next file to the current name before the third try (the next file again,
        // which misses it, so the fourth finds the current archive) or the fourth (the third finds the next file).
        var opens = 0;
        var directory = string.Empty;
        var sut = CreateDiskStore(out directory, openFile: path =>
        {
            opens++;
            var next = Path.Join(directory, "20191121.next");
            var current = Path.Join(directory, "20191121.archive");
            if (opens == 2)
            {
                File.WriteAllBytes(next, Bytes(2));
                File.Move(current, Path.Join(directory, "20191121.previous"));
            }

            if (opens == lastRenameBefore)
                File.Move(next, current);
#pragma warning disable CA2000 // The store hands the stream to the test, which disposes it.
            return File.Exists(path) ? File.OpenRead(path) : null;
#pragma warning restore CA2000
        });
        await SaveAsync(sut, Day3, Bytes(1));

        // Act
        var read = await ReadAsync(sut, Day3);

        // Assert
        read.ShouldBe(Bytes(2));
        opens.ShouldBe(expectedOpens);
    }

    [Fact]
    public async Task SaveAsync_ReplaceInterruptedBeforeItsLastRename_KeepsTheNewArchive()
    {
        // Arrange: the crash leaves the new archive under the next name and the old one under the previous name.
        var armed = false;
        var sut = CreateDiskStore(out var directory, moveFile: (source, destination) =>
        {
            if (armed && destination.EndsWith(".archive", StringComparison.Ordinal) && source.EndsWith(".next", StringComparison.Ordinal))
                throw new IOException("The process stopped.");
            File.Move(source, destination);
        });
        await SaveAsync(sut, Day3, Bytes(1));
        armed = true;
        using var archive = new MemoryStream(Bytes(2));
        await Should.ThrowAsync<IOException>(async () => await sut.ReplaceAsync(Day3, archive, Token));
        Names(directory).ShouldBe(["20191121.next", "20191121.previous"]);

        // Act
        await SaveAsync(sut, Day3, Bytes(3));

        // Assert
        (await ReadAsync(sut, Day3)).ShouldBe(Bytes(2));
        Names(directory).ShouldBe(["20191121.next", "20191121.previous"]);
    }

    [Fact]
    public async Task SaveAsync_OverTheSizeLimitWithAPreviousArchive_DeletesTheDayWithItsPrevious()
    {
        // Arrange: day 1's two archives and day 2's one are 120 bytes, over the 100 limit.
        var sut = CreateDiskStore(out var directory, maxTotalBytes: 100);
        await SaveAsync(sut, Day1, Bytes(1));
        await ReplaceAsync(sut, Day1, Bytes(2));

        // Act
        await SaveAsync(sut, Day2, Bytes(3));

        // Assert
        Names(directory).ShouldBe(["20191120.archive"]);
    }

    [Fact]
    public async Task SaveAsync_OverTheSizeLimit_DeletesTheOldestUntilTheRestFit()
    {
        // Arrange: 40 bytes each, at most 100.
        var sut = CreateDiskStore(out _, maxTotalBytes: 100);
        await SaveAsync(sut, Day1, Bytes(1));
        await SaveAsync(sut, Day2, Bytes(2));

        // Act
        await SaveAsync(sut, Day3, Bytes(3));

        // Assert
        (await ListDaysAsync(sut)).Select(a => a.Date).ShouldBe([Day2, Day3]);
    }

    [Fact]
    public async Task SaveAsync_AtTheSizeLimit_DeletesNothing()
    {
        // Arrange
        var sut = CreateDiskStore(out _, maxTotalBytes: 120);
        await SaveAsync(sut, Day1, Bytes(1));
        await SaveAsync(sut, Day2, Bytes(2));

        // Act
        await SaveAsync(sut, Day3, Bytes(3));

        // Assert
        (await ListDaysAsync(sut)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task SaveAsync_OlderDayOverTheSizeLimit_KeepsTheSavedDay()
    {
        // Arrange
        var sut = CreateDiskStore(out _, maxTotalBytes: 100);
        await SaveAsync(sut, Day2, Bytes(2));
        await SaveAsync(sut, Day3, Bytes(3));

        // Act
        await SaveAsync(sut, Day1, Bytes(1));

        // Assert
        (await ListDaysAsync(sut)).Select(a => a.Date).ShouldBe([Day1, Day3]);
    }

    [Fact]
    public async Task SaveAsync_OneArchiveOverTheSizeLimit_KeepsIt()
    {
        // Arrange
        var sut = CreateDiskStore(out _, maxTotalBytes: 10);

        // Act
        await SaveAsync(sut, Day3, Bytes(3));

        // Assert
        (await ListDaysAsync(sut)).ShouldHaveSingleItem().Date.ShouldBe(Day3);
    }

    [Fact]
    public async Task SaveAsync_NoSizeLimit_KeepsEveryArchive()
    {
        // Arrange
        var sut = CreateDiskStore(out _);
        await SaveAsync(sut, Day1, Bytes(1, 1000));
        await SaveAsync(sut, Day2, Bytes(2, 1000));

        // Act
        await SaveAsync(sut, Day3, Bytes(3, 1000));

        // Assert
        (await ListDaysAsync(sut)).Count.ShouldBe(3);
    }

    [Fact]
    public void Constructor_Options_TakesTheDirectoryAndTheSizeLimit()
    {
        // Arrange
        var directory = Path.Join(Path.GetTempPath(), "cold-" + Guid.NewGuid().ToString("N"));

        // Act
        var sut = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = directory, MaxTotalBytes = 2_000_000_000 });

        // Assert
        sut.Directory.ShouldBe(directory);
        sut.MaxTotalBytes.ShouldBe(2_000_000_000);
        Directory.Exists(directory).ShouldBeFalse();
    }

    [Fact]
    public void Constructor_NoOptions_UsesTheDefaultDirectoryWithoutALimit()
    {
        // Act
        var sut = new WhiteListFlatFileDiskArchiveStore();

        // Assert
        sut.Directory.ShouldBe(WhiteListFlatFileDiskArchiveStore.DefaultDirectory(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify)));
        sut.MaxTotalBytes.ShouldBeNull();
    }

    [Fact]
    public void Constructor_InvalidOptions_Throws()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = "relative" }))
            .ParamName.ShouldBe(nameof(WhiteListFlatFileDiskArchiveStoreOptions.Directory));
    }

    [Fact]
    public void DefaultDirectory_Folder_IsTheColdFolderUnderIt()
    {
        // Arrange
        var root = Path.Join(Path.GetTempPath(), "local");

        // Act & Assert
        WhiteListFlatFileDiskArchiveStore.DefaultDirectory(root).ShouldBe(Path.Join(root, "OpenUrzednik", "MF.WhiteList.FlatFile", "cold"));
    }

    [Fact]
    public void DefaultDirectory_NoFolder_ThrowsInvalidOperationException()
    {
        // Act & Assert
        Should.Throw<InvalidOperationException>(() => WhiteListFlatFileDiskArchiveStore.DefaultDirectory(""))
            .Message.ShouldContain("WhiteListFlatFileDiskArchiveStoreOptions.Directory");
    }
}
