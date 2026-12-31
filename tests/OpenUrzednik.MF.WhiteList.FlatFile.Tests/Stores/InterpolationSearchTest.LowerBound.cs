using Bogus;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class InterpolationSearchTest
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 30;
    private const ulong FixedSeed = 481;

    // The bounds of a list that holds every ulong.
    private const ulong Lowest = ulong.MinValue;
    private const ulong Highest = ulong.MaxValue;

    [Fact]
    public void LowerBound_EvenlySpacedKeys_ProbesTheKeyItselfFirst()
    {
        // Arrange: keys 1000 to 1999, bounds exactly those, so the key 1500 is halfway.
        var keys = Evenly(1000, start: 1000);

        // Act
        var (index, reads) = Search(keys, 1000, 1999, 1500);

        // Assert: the first probe is the key itself, the second the hash just below it (the key's place, now between 1000 and 1500).
        index.ShouldBe(500);
        reads.ShouldBe([500, 499]);
    }

    [Fact]
    public void LowerBound_KeyBelowTheBounds_IsTheFirstIndexWithoutARead()
    {
        // Arrange
        var keys = Evenly(100, start: 1000);

        // Act
        var (index, reads) = Search(keys, 1000, 1099, 999);

        // Assert
        index.ShouldBe(0);
        reads.ShouldBeEmpty();
    }

    [Fact]
    public void LowerBound_KeyAboveTheBounds_IsTheCountWithoutARead()
    {
        // Arrange
        var keys = Evenly(100, start: 1000);

        // Act
        var (index, reads) = Search(keys, 1000, 1099, 1100);

        // Assert
        index.ShouldBe(100);
        reads.ShouldBeEmpty();
    }

    [Fact]
    public void LowerBound_KeyEqualToTheLowBound_IsFound()
    {
        // Arrange
        var keys = Evenly(20, start: 5);

        // Act & Assert
        Search(keys, 5, 24, 5).Index.ShouldBe(0);
    }

    [Fact]
    public void LowerBound_KeyEqualToTheHighBound_IsFound()
    {
        // Arrange
        var keys = Evenly(20, start: 5);

        // Act & Assert
        Search(keys, 5, 24, 24).Index.ShouldBe(19);
    }

    [Fact]
    public void LowerBound_WindowOfHashes_ScansFromTheFirstWithoutInterpolating()
    {
        // Arrange: keys 0 to 7, bounds that would send an interpolation to the key's place, the fourth hash.
        var keys = Evenly(InterpolationSearch.Window);

        // Act
        var (index, reads) = Search(keys, 0, 10, 5);

        // Assert: the scan reads each hash from the first up to the key's.
        index.ShouldBe(5);
        reads.ShouldBe([0, 1, 2, 3, 4, 5]);
    }

    [Fact]
    public void LowerBound_OneMoreThanTheWindow_InterpolatesThenScans()
    {
        // Arrange: keys 0 to 8, bounds that send an interpolation to the first hash.
        var keys = Evenly(InterpolationSearch.Window + 1);

        // Act
        var (index, reads) = Search(keys, Lowest, 26, 2);

        // Assert: the probe at 0 leaves [1, 9), a window for the scan: 1 and 2.
        index.ShouldBe(2);
        reads.ShouldBe([0, 1, 2]);
    }

    [Fact]
    public void LowerBound_EmptyList_IsZeroWithoutARead()
    {
        // Act
        var (index, reads) = Search([], Lowest, Highest, 7);

        // Assert
        index.ShouldBe(0);
        reads.ShouldBeEmpty();
    }

    [Fact]
    public void LowerBound_KeyOfTheLastHashInTheWholeRange_ClampsTheProbeToTheLastHash()
    {
        // Arrange: the key's fraction of ulong's range rounds to 1, which would probe one past the list.
        var keys = Evenly(20, start: Highest - 19);

        // Act
        var (index, reads) = Search(keys, Lowest, Highest, Highest);

        // Assert: the first probe is the last hash, the second (the fraction is 1 again) the one before it.
        index.ShouldBe(19);
        reads.ShouldBe([19, 18]);
    }

    [Fact]
    public void LowerBound_KeyOfTheFirstHashInTheWholeRange_ProbesTheFirstHash()
    {
        // Arrange
        var keys = Evenly(20);

        // Act
        var (index, reads) = Search(keys, Lowest, Highest, 0);

        // Assert
        index.ShouldBe(0);
        reads.ShouldBe([0]);
    }

    [Fact]
    public void LowerBound_KeysTooLowForTheKey_ProbesFromBelowWithEachProbedKeyAsTheNewLowBound()
    {
        // Arrange: squares, so the key 160000 (the 400th) lies further up than a straight line between the bounds says.
        var keys = Enumerable.Range(0, 1000).Select(i => (ulong)i * (ulong)i).ToArray();

        // Act
        var (index, reads) = Search(keys, 0, 999UL * 999, 160_000);

        // Assert: the first probe falls short (160 of 1000), each later one uses the key just read as the low bound, until the 400th
        // hash, which is the key.
        index.ShouldBe(400);
        reads.ShouldBe([160, 276, 342, 375, 390, 396, 399, 400]);
    }

    [Fact]
    public void LowerBound_KeysTooHighForTheKey_ProbesFromAboveWithEachProbedKeyAsTheNewHighBound()
    {
        // Arrange: the squares mirrored, so the key lies further down than a straight line says.
        var keys = Enumerable.Range(0, 1000).Select(i => 998_001UL - ((999UL - (ulong)i) * (999UL - (ulong)i))).ToArray();

        // Act
        var (index, reads) = Search(keys, 0, 998_001, 998_001 - 160_000);

        // Assert: the eight probes (the last is the key's hash, the 600th); the binary search then finishes below it.
        index.ShouldBe(599);
        reads.Take(InterpolationSearch.MaxProbes).ShouldBe([839, 723, 657, 624, 609, 603, 600, 599]);
    }

    [Fact]
    public void LowerBound_KeysEqualToTheKey_IsTheFirstOfThem()
    {
        // Arrange: 100 hashes with the key 5 (what a hash's other bytes tell apart), 50 below it, 50 above.
        var keys = Enumerable.Repeat(2UL, 50).Concat(Enumerable.Repeat(5UL, 100)).Concat(Enumerable.Repeat(9UL, 50)).ToArray();

        // Act & Assert
        Search(keys, 0, 10, 5).Index.ShouldBe(50);
    }

    [Fact]
    public void LowerBound_SkewedKeys_GivesUpAfterTheMostProbesAndFinishesWithTheBinarySearchAndAScan()
    {
        // Arrange: 999 keys one apart and one far away, so every probe lands at the bottom of the range and narrows it by one hash.
        var keys = Evenly(999).Append(Highest).ToArray();

        // Act
        var (index, reads) = Search(keys, Lowest, Highest, 998);

        // Assert: eight probes at the bottom, then the middle of what is left ([8, 1000)), seven halvings down to a window ([994, 1000)),
        // and the scan of the five hashes from 994 to the key's.
        index.ShouldBe(998);
        reads.Take(InterpolationSearch.MaxProbes).ShouldBe(Enumerable.Range(0, InterpolationSearch.MaxProbes).ToList());
        reads[InterpolationSearch.MaxProbes].ShouldBe(504);
        reads.Count.ShouldBe(InterpolationSearch.MaxProbes + 7 + 5);
    }

    [Fact]
    public void LowerBound_SkewedKeysWithTheKeyInTheMiddle_KeepsTheMiddleAsTheHighBound()
    {
        // Arrange: the skewed list above, with the key of the hash the binary search reads first (the middle of [8, 1000)).
        var keys = Evenly(999).Append(Highest).ToArray();

        // Act
        var (index, reads) = Search(keys, Lowest, Highest, 504);

        // Assert: eight probes at the bottom; the middle holds the key, so it becomes the high bound ([8, 504)) and stays the answer;
        // six halvings down to a window ([498, 504)), and its scan.
        index.ShouldBe(504);
        reads.ShouldBe([.. Enumerable.Range(0, InterpolationSearch.MaxProbes), 504, 256, 380, 442, 473, 489, 497, 498, 499, 500, 501, 502, 503]);
    }

    [Fact]
    public void LowerBound_KeyBetweenTwoKeys_IsTheIndexOfTheNextKey()
    {
        // Arrange: even keys, an odd key between two of them.
        var keys = Evenly(1000, step: 2);

        // Act & Assert
        Search(keys, 0, 1998, 1001).Index.ShouldBe(501);
    }

    [Fact]
    public void LowerBound_ListNotSortedAndBoundsWrong_StillEndsInsideTheListWithinTheReadLimit()
    {
        // Arrange: a mapped file can change on disk, so nothing about the data holds; a fixed pseudo-random list.
        var faker = new Faker().WithConstantSeed();
        var keys = Enumerable.Range(0, 5000).Select(_ => faker.Random.ULong()).ToArray();

        // Act & Assert
        for (var i = 0; i < 200; i++)
        {
            var (index, reads) = Search(keys, Lowest, Highest, faker.Random.ULong());
            index.ShouldBeInRange(0, keys.Length);
            reads.Count.ShouldBeLessThanOrEqualTo(MostReads(keys.Length));
        }
    }

    [Fact]
    public void LowerBound_RandomListsAndKeys_AgreesWithABinarySearch()
    {
        // Arrange: FsCheck's lists, squeezed into the shapes interpolation finds hard (few distinct keys, a skewed spread), with
        // bounds that are the whole range or exactly the list's, and a key that is in the list or isn't.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var arbitrary = ArbMap.Default.ArbFor<(DoNotSize<ulong>[] Values, DoNotSize<ulong> Probe, byte Shape, bool Hit, bool Tight)>();
        var property = Prop.ForAll(arbitrary, input => AgreesWithBinarySearch(input.Values.Select(value => value.Item).ToArray(), input.Probe.Item,
            input.Shape, input.Hit, input.Tight));

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(PropertyChecks.Create(FixedCases, FixedSeed));
    }

    [Fact]
    public void LowerBound_RandomUnsortedListsAndBounds_EndInsideTheListWithinTheReadLimit()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var arbitrary = ArbMap.Default.ArbFor<(DoNotSize<ulong>[] Values, DoNotSize<ulong> Probe, DoNotSize<ulong> LowKey, DoNotSize<ulong> HighKey)>();
        var property = Prop.ForAll(arbitrary, input =>
        {
            var keys = input.Values.Select(value => value.Item).ToArray();
            var (index, reads) = Search(keys, input.LowKey.Item, input.HighKey.Item, input.Probe.Item);
            return index >= 0 && index <= keys.Length && reads.Count <= MostReads(keys.Length);
        });

        // Act & Assert
        property.Check(PropertyChecks.Create(FixedCases, FixedSeed));
    }

    // The most key reads a search of a list of this many keys makes: the interpolation probes, the halvings of what is left, and a scan
    // of a window.
    private static int MostReads(int count)
    {
        var steps = 0;
        for (var rest = count; rest > 0; rest >>= 1)
            steps++;
        return InterpolationSearch.MaxProbes + steps + InterpolationSearch.Window;
    }

    // The keys the shape gives (the values themselves, a handful of distinct ones, a few bits, or spread over the magnitudes), sorted;
    // then each candidate (the probe, the first and the last key, the middle one) gets the index a plain binary search gives, and the
    // search reads at most the limit.
    private static bool AgreesWithBinarySearch(ulong[] values, ulong probe, byte shape, bool hit, bool tight)
    {
        var keys = values.Select(value => Shaped(value, shape)).OrderBy(value => value).ToArray();
        var lowKey = tight && keys.Length > 0 ? keys[0] : Lowest;
        var highKey = tight && keys.Length > 0 ? keys[keys.Length - 1] : Highest;
        var candidates = new List<ulong> { hit && keys.Length > 0 ? keys[(int)(probe % (ulong)keys.Length)] : Shaped(probe, shape) };
        if (keys.Length > 0)
            candidates.AddRange([keys[0], keys[keys.Length - 1], keys[keys.Length / 2]]);

        foreach (var key in candidates)
        {
            var (index, reads) = Search(keys, lowKey, highKey, key);
            if (reads.Count > MostReads(keys.Length) || index != PlainLowerBound(keys, key))
                return false;
        }

        return true;
    }

    private static ulong Shaped(ulong value, byte shape) => (shape % 4) switch
    {
        0 => value,
        1 => value % 5,
        2 => value >> 56,
        _ => value >> (int)(value % 64),
    };

    // The plain binary search: the first index whose key isn't below the key.
    private static int PlainLowerBound(ulong[] keys, ulong key)
    {
        var low = 0;
        var high = keys.Length;
        while (low != high)
        {
            var middle = (low + high) / 2;
            if (keys[middle] < key)
                low = middle + 1;
            else
                high = middle;
        }

        return low;
    }
}
