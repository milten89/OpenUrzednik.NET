using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The lookups in a day with damaged blocks (#553), which only the built-in hot stores get (the maintainer's D2: the refresher imports
// such a day into no other store), so their tests run these and the store contract doesn't. Block 1 holds active hashes 64 to 127,
// block 4 exempt hashes 56 to 99 and the start of the active index (BlockDays.DamagedDayAsync(directory, 1, 4)), so the disk store
// also fails a lookup of a hash with a low prefix, which reads that part of the index; the hashes looked up here have higher prefixes.
internal static class DamagedDayLookups
{
    internal static async Task ShouldFailOnlyTheDamagedBlocksAsync(IWhiteListFlatFileStore store, DateTime day, WhiteListFlatFileHash[] active,
        WhiteListFlatFileHash[] exempt)
    {
        (await OutcomeAsync(store, day, active[0])).ShouldBe("active");
        (await OutcomeAsync(store, day, active[199])).ShouldBe("active");
        (await OutcomeAsync(store, day, exempt[20])).ShouldBe("exempt");
        (await OutcomeAsync(store, day, active[64])).ShouldBe(Invariant($"damaged {BlockDays.BlockOffset(1)}"));
        (await OutcomeAsync(store, day, active[127])).ShouldBe(Invariant($"damaged {BlockDays.BlockOffset(1)}"));
        (await OutcomeAsync(store, day, exempt[99])).ShouldBe(Invariant($"damaged {BlockDays.BlockOffset(4)}"));
        var info = (await store.GetDayAsync(day, TestContext.Current.CancellationToken)).Value;
        info.ActiveCount.ShouldBe(BlockDays.ActiveCount);
        info.ExemptCount.ShouldBe(BlockDays.ExemptCount);
    }

    // The outcome of a lookup of one hash: active, exempt, none, or damaged with the block's offset.
    private static async Task<string> OutcomeAsync(IWhiteListFlatFileStore store, DateTime day, WhiteListFlatFileHash hash)
    {
        var result = await store.FindAsync(day, [hash], TestContext.Current.CancellationToken);
        if (result.IsFailure)
            return Invariant($"damaged {result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset}");
        if (result.Value == WhiteListFlatFileMatch.None)
            return "none";
        return result.Value == WhiteListFlatFileMatch.Active(0) ? "active" : "exempt";
    }
}
