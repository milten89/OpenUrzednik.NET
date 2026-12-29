using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public async Task Dispose_Always_DeletesTheWorkingFile()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);

        // Act
        day.Dispose();
        day.Dispose();

        // Assert
        directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task Dispose_ReaderStillOpen_LetsItFinish()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, active, _) = await DayAsync(directory, faker);
        using var reader = day.OpenActive();
        var first = new WhiteListFlatFileHash[1];
        await reader.ReadAsync(first, TestContext.Current.CancellationToken);

        // Act
        day.Dispose();

        // Assert
        (await ReadAllAsync(reader, 10)).ShouldBe(active.Skip(1).ToList());
    }

    [Fact]
    public async Task Dispose_FileHeldOpenByAnother_DoesNotThrow()
    {
        // Arrange: on Windows a handle without FileShare.Delete blocks the delete; elsewhere the delete succeeds.
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        using var holder = new FileStream(directory.File("day.bin"), FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act & Assert
        Should.NotThrow(day.Dispose);
    }

    [Fact]
    public async Task Dispose_FileAlreadyGone_ReadersThrowIOException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        File.Delete(directory.File("day.bin"));
        using var reader = day.OpenActive();

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await reader.ReadAsync(new WhiteListFlatFileHash[1], TestContext.Current.CancellationToken));
        Should.NotThrow(day.Dispose);
    }
}
