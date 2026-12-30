using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    public async Task ThrowIfDisposed_DisposedDay_Throws()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        day.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(day.ThrowIfDisposed).ObjectName.ShouldBe(typeof(WhiteListFlatFileDay).FullName);
    }

    [Fact]
    public async Task ThrowIfDisposed_OpenDay_DoesNothing()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker);
        using (day)
        {
            // Act & Assert
            Should.NotThrow(day.ThrowIfDisposed);
        }
    }
}
