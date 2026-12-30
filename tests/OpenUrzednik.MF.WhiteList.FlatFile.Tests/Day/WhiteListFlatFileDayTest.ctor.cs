using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Fact]
    public async Task Ctor_DecodedDay_ExposesItsInfo()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();

        // Act
        var (day, _, _) = await DayAsync(directory, faker, active: 5, exempt: 3);
        using var dayScope = day;

        // Assert
        day.Date.ShouldBe(new DateTime(2026, 12, 12));
        day.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        day.TransformationCount.ShouldBe(4321);
        day.ActiveCount.ShouldBe(5);
        day.ExemptCount.ShouldBe(3);
        day.Masks.ShouldBe([Mask]);
    }

    [Fact]
    public void Ctor_NoDamagedBlocks_HasNoDamage()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        using var day = new WhiteListFlatFileDay(directory.File("day.bin"), new BinaryDayInfo(new DateOnly(2026, 12, 12), 1, 200, 100, []));

        // Assert
        day.DamagedBlocks.ShouldBeEmpty();
        day.ActiveDamage.ShouldBeSameAs(Array.Empty<WhiteListFlatFileDay.DamagedRun>());
        day.ExemptDamage.ShouldBeSameAs(Array.Empty<WhiteListFlatFileDay.DamagedRun>());
    }

    // 200 active hashes in blocks 0 to 3 (hash 192 starts block 3), 100 exempt ones from offset 16,896 in block 3 to 23,296 in block 4;
    // each run as start, count, offset.
    public static TheoryData<long[], string, string> DamagedBlocks => new()
    {
        { [0], "0 64 4096", "" },
        { [3], "192 8 16384", "0 56 16384" },
        { [0, 2], "0 64 4096;128 64 12288", "" },
        { [2, 3, 4], "128 72 12288", "0 100 16384" },
        { [4], "", "56 44 20480" },
        { [5, 200], "", "" },
    };

    [Theory]
    [MemberData(nameof(DamagedBlocks))]
    public void Ctor_DamagedBlocks_HasTheRunsOfEachList(long[] blocks, string active, string exempt)
    {
        // Arrange
        using var directory = new TempDirectory();
        var info = new BinaryDayInfo(new DateOnly(2026, 12, 12), 1, 200, 100, []) { DamagedBlocks = blocks };

        // Act
        using var day = new WhiteListFlatFileDay(directory.File("day.bin"), info);

        // Assert
        day.DamagedBlocks.ShouldBeSameAs(blocks);
        Text(day.ActiveDamage).ShouldBe(active);
        Text(day.ExemptDamage).ShouldBe(exempt);
    }

    [Fact]
    public void Ctor_DamagedBlockStartingAtTheExemptList_HasNoActiveRun()
    {
        // Arrange: 128 active hashes fill blocks 0 and 1, so block 2 starts where the active list ends.
        using var directory = new TempDirectory();
        var info = new BinaryDayInfo(new DateOnly(2026, 12, 12), 1, 128, 64, []) { DamagedBlocks = [2] };

        // Act
        using var day = new WhiteListFlatFileDay(directory.File("day.bin"), info);

        // Assert
        day.ActiveDamage.ShouldBeEmpty();
        Text(day.ExemptDamage).ShouldBe("0 64 12288");
    }

    private static string Text(WhiteListFlatFileDay.DamagedRun[] runs)
        => string.Join(";", runs.Select(run => FormattableString.Invariant($"{run.Start} {run.Count} {run.Offset}")));
}
