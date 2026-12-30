using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task OpenExempt_StartIndexInRange_ReadsTheExemptListFromThere(long startIndex)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, exempt) = await DayAsync(directory, faker);
        using var dayScope = day;

        // Act
        using var reader = day.OpenExempt(startIndex);

        // Assert
        (await ReadAllAsync(reader, 2)).ShouldBe(exempt.Skip((int)startIndex).ToList());
    }

    [Fact]
    public async Task OpenExempt_Default_StartsAtZero()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, exempt) = await DayAsync(directory, faker);
        using var dayScope = day;

        // Act
        using var reader = day.OpenExempt();

        // Assert
        reader.Position.ShouldBe(0);
        (await ReadAllAsync(reader, 10)).ShouldBe(exempt);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public async Task OpenExempt_StartIndexOutOfRange_ThrowsArgumentOutOfRangeException(long startIndex)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        using var dayScope = day;

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => day.OpenExempt(startIndex)).ParamName.ShouldBe("startIndex");
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public async Task OpenExempt_Disposed_ThrowsObjectDisposedException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        day.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => day.OpenExempt());
    }
}
