using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon.Extensions;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayLookupTest
{
    private static readonly WhiteListFlatFileDayInfo DayInfo = new(new DateTime(2026, 12, 12), 5000, [], 2, 1);

    private static WhiteListFlatFileHash[] Hashes(int count)
    {
        var faker = new Faker().WithConstantSeed();
        return FlatFileSamples.SortedHashes(faker, count).Select(StoreDays.Hash).ToArray();
    }

    // A day whose lists answer from sets; the lookup of a hash in `damaged` in `damagedList` reports `outcome`, with block offset 8192.
    private sealed class SetDayLookup(HashSet<WhiteListFlatFileHash> active, HashSet<WhiteListFlatFileHash> exempt,
        HashSet<WhiteListFlatFileHash>? damaged = null, WhiteListFlatFileList damagedList = WhiteListFlatFileList.None, int outcome = 0) : DayLookup(DayInfo)
    {
        internal const int DamagedIndex = Damaged;
        internal const int DamagedBlock = BlockDamaged;

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP010:Call base.Dispose(disposing)", Justification = "DayLookup.Dispose() is abstract: there is no base implementation to call.")]
        public override void Dispose()
        {
            // Nothing to release.
        }

        protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset)
        {
            damagedOffset = 8192;
            if (list == damagedList && damaged is not null && damaged.Contains(hash))
                return outcome;

            return (list == WhiteListFlatFileList.Active ? active : exempt).Contains(hash) ? Found : Missing;
        }
    }
}
