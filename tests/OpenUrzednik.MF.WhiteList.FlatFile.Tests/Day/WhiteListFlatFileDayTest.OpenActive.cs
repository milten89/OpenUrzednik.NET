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
    public async Task OpenActive_FromTheStart_ReadsTheActiveList()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, active, _) = await DayAsync(directory, faker);
        using var dayScope = day;

        // Act
        using var reader = day.OpenActive();

        // Assert
        reader.Position.ShouldBe(0);
        (await ReadAllAsync(reader, 2)).ShouldBe(active);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task OpenActive_StartIndexInRange_ReadsFromThere(long startIndex)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, active, _) = await DayAsync(directory, faker);
        using var dayScope = day;

        // Act
        using var reader = day.OpenActive(startIndex);

        // Assert
        reader.Position.ShouldBe(startIndex);
        (await ReadAllAsync(reader, 4)).ShouldBe(active.Skip((int)startIndex).ToList());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public async Task OpenActive_StartIndexOutOfRange_ThrowsArgumentOutOfRangeException(long startIndex)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        using var dayScope = day;

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => day.OpenActive(startIndex)).ParamName.ShouldBe("startIndex");
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public async Task OpenActive_Disposed_ThrowsObjectDisposedException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        day.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => day.OpenActive()).ObjectName.ShouldBe(typeof(WhiteListFlatFileDay).FullName);
    }
}
