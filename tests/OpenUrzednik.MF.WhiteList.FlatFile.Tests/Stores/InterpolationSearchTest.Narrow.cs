using Bogus;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class InterpolationSearchTest
{
    // The bounds of a list that holds every ulong, and the number of hashes the largest list holds (FlatFileLimits.MaxListCount).
    private const ulong Lowest = ulong.MinValue;
    private const ulong Highest = ulong.MaxValue;

    [Fact]
    public void Narrow_EvenlySpacedKeys_ProbesTheKeyItselfOnce()
    {
        // Arrange: keys 1000 to 1999, bounds exactly those, so the key 1500 is halfway.
        var keys = Evenly(1000, start: 1000);

        // Act
        var (low, high, probes) = Narrow(keys, 1000, 1999, 1500);

        // Assert: the first probe hits, and the range stays the whole list for the caller's search.
        probes.ShouldBe([500]);
        (low, high).ShouldBe((0, 1000));
    }

    [Fact]
    public void Narrow_KeyBelowTheBounds_IsEmptyWithoutAProbe()
    {
        // Arrange
        var keys = Evenly(100, start: 1000);

        // Act
        var (low, high, probes) = Narrow(keys, 1000, 1099, 999);

        // Assert
        (low, high).ShouldBe((0, 0));
        probes.ShouldBeEmpty();
    }

    [Fact]
    public void Narrow_KeyAboveTheBounds_IsEmptyWithoutAProbe()
    {
        // Arrange
        var keys = Evenly(100, start: 1000);

        // Act
        var (low, high, probes) = Narrow(keys, 1000, 1099, 1100);

        // Assert
        (low, high).ShouldBe((0, 0));
        probes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(InterpolationSearch.Window)]
    public void Narrow_WindowOfHashesOrFewer_LeavesTheListWithoutAProbe(int count)
    {
        // Arrange
        var keys = Evenly(count);

        // Act
        var (low, high, probes) = Narrow(keys, Lowest, Highest, 3);

        // Assert
        (low, high).ShouldBe((0, count));
        probes.ShouldBeEmpty();
    }

    [Fact]
    public void Narrow_OneMoreThanTheWindow_Probes()
    {
        // Arrange: keys 0 to 8, bounds exactly those, so the key 4 is halfway.
        var keys = Evenly(InterpolationSearch.Window + 1);

        // Act
        var (_, _, probes) = Narrow(keys, 0, InterpolationSearch.Window, 4);

        // Assert
        probes.ShouldBe([4]);
    }

    [Fact]
    public void Narrow_KeyOfTheLastHashInTheWholeRange_ClampsTheProbeToTheLastHash()
    {
        // Arrange: the key's fraction of ulong's range rounds to 1, which would probe one past the list.
        var keys = Evenly(20, start: Highest - 19);

        // Act
        var (low, high, probes) = Narrow(keys, Lowest, Highest, Highest);

        // Assert
        probes.ShouldBe([19]);
        (low, high).ShouldBe((0, 20));
    }

    [Fact]
    public void Narrow_KeyOfTheFirstHashInTheWholeRange_ProbesTheFirstHash()
    {
        // Arrange
        var keys = Evenly(20);

        // Act
        var (low, high, probes) = Narrow(keys, Lowest, Highest, 0);

        // Assert
        probes.ShouldBe([0]);
        (low, high).ShouldBe((0, 20));
    }

    [Fact]
    public void Narrow_KeysTooLowForTheKey_NarrowsFromBelowWithTheProbedKeyAsTheNewLowBound()
    {
        // Arrange: squares, so the key 160000 (the 400th) lies further up than a straight line between the bounds says.
        var keys = Enumerable.Range(0, 1000).Select(i => (ulong)i * (ulong)i).ToArray();

        // Act
        var (low, high, probes) = Narrow(keys, 0, 999UL * 999, 160_000);

        // Assert: the first probe falls short (160 of 1000), each later one uses the key just read as the low bound, until the 400th
        // hash, which is the key.
        probes.ShouldBe([160, 276, 342, 375, 390, 396, 399, 400]);
        (low, high).ShouldBe((400, 1000));
    }

    [Fact]
    public void Narrow_KeysTooHighForTheKey_NarrowsFromAboveWithTheProbedKeyAsTheNewHighBound()
    {
        // Arrange: the squares mirrored, so the key lies further down than a straight line says.
        var keys = Enumerable.Range(0, 1000).Select(i => 998_001UL - ((999UL - (ulong)i) * (999UL - (ulong)i))).ToArray();

        // Act
        var (low, high, probes) = Narrow(keys, 0, 998_001, 998_001 - 160_000);

        // Assert
        probes.ShouldBe([839, 723, 657, 624, 609, 603, 600, 599]);
        (low, high).ShouldBe((0, 600));
    }

    [Fact]
    public void Narrow_KeysEqualToTheKey_StopsAtTheFirstProbeAndLeavesTheEqualKeys()
    {
        // Arrange: 100 hashes with the key 5 (what a hash's other bytes tell apart), 50 below it, 50 above.
        var keys = Enumerable.Repeat(2UL, 50).Concat(Enumerable.Repeat(5UL, 100)).Concat(Enumerable.Repeat(9UL, 50)).ToArray();

        // Act
        var (low, high, probes) = Narrow(keys, 0, 10, 5);

        // Assert: one probe, inside the equal keys, which all lie in the range.
        probes.Count.ShouldBe(1);
        probes[0].ShouldBeInRange(50, 149);
        low.ShouldBeLessThanOrEqualTo(50);
        high.ShouldBeGreaterThanOrEqualTo(150);
    }

    [Fact]
    public void Narrow_SkewedKeys_GivesUpAfterTheMostProbesAndLeavesTheKey()
    {
        // Arrange: 999 keys one apart and one far away, so every probe lands at the bottom of the range and narrows it by one hash.
        var keys = Evenly(999).Append(Highest).ToArray();

        // Act
        var (low, high, probes) = Narrow(keys, Lowest, Highest, 998);

        // Assert: it stopped by itself at the limit, with the key still in the range.
        probes.ShouldBe(Enumerable.Range(0, InterpolationSearch.MaxProbes).ToList());
        (low, high).ShouldBe((InterpolationSearch.MaxProbes, 1000));
        low.ShouldBeLessThanOrEqualTo(998);
    }

    [Fact]
    public void Narrow_KeyBetweenTwoKeys_LeavesARangeWithTheFirstKeyAboveIt()
    {
        // Arrange: even keys, an odd key between two of them.
        var keys = Evenly(1000, step: 2);

        // Act
        var (low, high, _) = Narrow(keys, 0, 1998, 1001);

        // Assert: the lower bound of the key (index 501) lies in the range or at its end.
        low.ShouldBeLessThanOrEqualTo(501);
        high.ShouldBeGreaterThanOrEqualTo(501);
    }

    [Fact]
    public void Narrow_ListNotSortedAndBoundsWrong_StillEndsInsideTheListWithinTheProbeLimit()
    {
        // Arrange: a mapped file can change on disk, so nothing about the data holds; a fixed pseudo-random list.
        var faker = new Faker().WithConstantSeed();
        var keys = Enumerable.Range(0, 5000).Select(_ => faker.Random.ULong()).ToArray();

        // Act & Assert
        for (var i = 0; i < 200; i++)
        {
            var key = faker.Random.ULong();
            var (low, high, probes) = Narrow(keys, ulong.MinValue, ulong.MaxValue, key);
            probes.Count.ShouldBeLessThanOrEqualTo(InterpolationSearch.MaxProbes);
            low.ShouldBeInRange(0, high);
            high.ShouldBeLessThanOrEqualTo(keys.Length);
        }
    }

    [Fact]
    public void Narrow_RandomListsAndKeys_FindTheSameKeysAsABinarySearch()
    {
        // Arrange: FsCheck's lists, squeezed into the shapes interpolation finds hard (few distinct keys, a skewed spread), with
        // bounds that are the whole range or exactly the list's, and a key that is in the list or isn't.
        PropertyChecks.SkipUnderStryker();
        var arbitrary = ArbMap.Default.ArbFor<(DoNotSize<ulong>[] Values, DoNotSize<ulong> Probe, byte Shape, bool Hit, bool Tight)>();
        var property = Prop.ForAll(arbitrary, input => AgreesWithBinarySearch(input.Values.Select(value => value.Item).ToArray(), input.Probe.Item,
            input.Shape, input.Hit, input.Tight));

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(PropertyChecks.CreateConfig());
    }

    [Fact]
    public void Narrow_RandomUnsortedListsAndBounds_EndInsideTheListWithinTheProbeLimit()
    {
        // Arrange
        PropertyChecks.SkipUnderStryker();
        var arbitrary = ArbMap.Default.ArbFor<(DoNotSize<ulong>[] Values, DoNotSize<ulong> Probe, DoNotSize<ulong> LowKey, DoNotSize<ulong> HighKey)>();
        var property = Prop.ForAll(arbitrary, input =>
        {
            var keys = input.Values.Select(value => value.Item).ToArray();
            var (low, high, probes) = Narrow(keys, input.LowKey.Item, input.HighKey.Item, input.Probe.Item);
            return probes.Count <= InterpolationSearch.MaxProbes && low >= 0 && low <= high && high <= keys.Length;
        });

        // Act & Assert
        property.Check(PropertyChecks.CreateConfig());
    }

    // The keys the shape gives (the values themselves, a handful of distinct ones, a few bits, or spread over the magnitudes), sorted;
    // then each candidate (the probe, the first and the last key, the middle one) is found by the range exactly when a plain binary
    // search finds it, and the search probes at most the limit.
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
            var (low, high, probes) = Narrow(keys, lowKey, highKey, key);
            if (probes.Count > InterpolationSearch.MaxProbes || low < 0 || low > high || high > keys.Length)
                return false;
            if (ContainsIn(keys, low, high, key) != (Array.BinarySearch(keys, key) >= 0))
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

    // The caller's search: a lower bound in [low, high), then one comparison.
    private static bool ContainsIn(ulong[] keys, int low, int high, ulong key)
    {
        var end = high;
        while (low != high)
        {
            var middle = (int)((uint)(low + high) / 2);
            if (keys[middle] < key)
                low = middle + 1;
            else
                high = middle;
        }

        return low != end && keys[low] == key;
    }
}
