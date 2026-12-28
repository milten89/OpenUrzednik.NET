using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The lookup's own guard against an index that doesn't fit its list: the store checks a file in full before its first lookup, but the
// file can still change on disk while it is mapped, so these tests map a damaged file directly, without that check.
public sealed partial class MappedDayLookupTest
{
    [Fact]
    public async Task Find_ActiveIndexPastTheList_ReturnsHeaderInvalid()
    {
        // Arrange: every slot past the list's end.
        var (path, active, _) = await MinistryCopyAsync();
        var layout = Layout(path);
        Overwrite(path, layout.ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
    }

    [Fact]
    public async Task Find_ExemptBucketReversed_ReturnsHeaderInvalid()
    {
        // Arrange: the exempt hash's slot ends its bucket before it starts.
        var (path, _, exempt) = await MinistryCopyAsync();
        var bytes = new byte[WhiteListFlatFileHash.Size];
        exempt[0].CopyTo(bytes);
        var slot = DayCorruptions.Prefix(bytes);
        Overwrite(path, Layout(path).ExemptIndexOffset + (slot * 4L), [2, 0, 0, 0, 1, 0, 0, 0]);
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([exempt[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("exemptIndex");
    }

    [Fact]
    public async Task Find_IndexesFitTheirLists_FindsBothLists()
    {
        // Arrange
        var (path, active, exempt) = await MinistryCopyAsync();
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var activeMatch = lookup.Find([active[active.Count - 1]]);
        var exemptMatch = lookup.Find([exempt[exempt.Count - 1]]);

        // Assert
        activeMatch.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        exemptMatch.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
    }

    // A copy of the ministry's day file of its own, with both of its lists.
    private async Task<(string Path, List<WhiteListFlatFileHash> Active, List<WhiteListFlatFileHash> Exempt)> MinistryCopyAsync()
    {
        using var day = await StoreDays.MinistryAsync(_directory, "day-" + Guid.NewGuid().ToString("N") + ".bin");
        using var activeReader = day.OpenActive();
        using var exemptReader = day.OpenExempt();
        var active = (await FlatFileSamples.ReadAllAsync(activeReader, 8)).Select(StoreDays.Hash).ToList();
        var exempt = (await FlatFileSamples.ReadAllAsync(exemptReader, 8)).Select(StoreDays.Hash).ToList();
        var path = _directory.File("copy-" + Guid.NewGuid().ToString("N") + ".bin");
        File.Copy(day.CurrentPath, path);
        return (path, active, exempt);
    }

    private static BinaryDayLayout Layout(string path)
    {
        var header = File.ReadAllBytes(path).AsSpan(0, BinaryDayFormat.HeaderLength);
        BinaryDayHeader.TryRead(header, out var read).ShouldBeNull();
        return read.Layout;
    }

    private static void Overwrite(string path, long offset, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = offset;
        file.Write(bytes, 0, bytes.Length);
    }

#if NET
    // The disk store's lookup (the store maps the day file and asks MappedDayLookup) allocates nothing per call: a binary search over the
    // mapped file's index, whatever the answer (performance.md).
    [Fact]
    public async Task Find_ActiveExemptAndMissingHashes_AllocatesNothing()
    {
        // Arrange
        AllocationChecks.SkipUnderStryker();
        var (path, active, exempt) = await MinistryCopyAsync();
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;
        WhiteListFlatFileHash[] activeHashes = [active[0]];
        WhiteListFlatFileHash[] exemptHashes = [exempt[0]];
        WhiteListFlatFileHash[] missingHashes = [default];

        // Act
        var allocated = AllocationChecks.Measure(() =>
        {
            lookup.Find(activeHashes);
            lookup.Find(exemptHashes);
            lookup.Find(missingHashes);
        });

        // Assert
        allocated.ShouldBe(0, "a lookup allocates nothing per call: no result object, no enumerator, no span copy (performance.md)");
    }
#endif
}
