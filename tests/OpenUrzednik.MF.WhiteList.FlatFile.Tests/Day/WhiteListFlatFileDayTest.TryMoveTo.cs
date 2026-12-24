using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public async Task TryMoveTo_DisposedDay_ThrowsAndMovesNothing()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        var path = day.CurrentPath;
        day.Dispose();
        var moves = 0;

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => day.TryMoveTo(directory.File("moved.bin"), (_, _) => moves++));
        moves.ShouldBe(0);
        day.CurrentPath.ShouldBe(path);
    }

    [Fact]
    public async Task TryMoveTo_OwnFile_MovesItAndReadsItThere()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, active, _) = await DayAsync(directory, faker);
        var destination = directory.File("moved.bin");

        // Act
        var moved = day.TryMoveTo(destination, File.Move);

        // Assert
        moved.ShouldBeTrue();
        day.CurrentPath.ShouldBe(destination);
        using var reader = day.OpenActive();
        (await FlatFileSamples.ReadAllAsync(reader, 32)).Count.ShouldBe(active.Length);
        day.Dispose();
        File.Exists(destination).ShouldBeFalse();
    }
}
