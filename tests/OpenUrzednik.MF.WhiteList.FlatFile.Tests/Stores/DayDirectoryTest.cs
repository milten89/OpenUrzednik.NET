using System.Runtime.CompilerServices;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// DayDirectory called directly, in a temp directory of each test; WhiteListFlatFileDiskStoreTest reaches it through the store. Each test
// makes one call and checks its effect at once, without waiting: a call that keeps the lock of the writes, or maps a day again and
// again, fails here in milliseconds. A class of its own, so xUnit runs it in parallel with the store's tests: under Stryker.NET its
// failure is reported, and the mutant counts as killed, also while a store test that the same mutant makes wait for the lock waits
// until Stryker's time limit (#573).
public sealed partial class DayDirectoryTest : IDisposable
{
    // The ministry's test day (21.11.2019) and the name of its file in the directory.
    private const string MinistryName = "20191121.bin";
    private static readonly DateOnly MinistryDay = ArchiveFixtures.Day;

    private readonly TempDirectory _directory = new();
    private readonly TempDirectory _work = new();

    // The first mappings of the directories CreateDays made.
    private readonly StrongBox<int> _mappings = new();

    public void Dispose()
    {
        _work.Dispose();
        _directory.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The day's file in the directory.
    private string MinistryPath => _directory.File(MinistryName);

    // A directory of the days in this test's temp directory, read with the default read method; the caller disposes it. Its first
    // mappings are counted in `_mappings`, and a second one fails at once: no test here maps a day twice, and a call that maps the day
    // again and again would hang this class's other tests too, because xUnit runs them one after another.
    private DayDirectory CreateDays(WhiteListFlatFileDamagedDay damagedDay = WhiteListFlatFileDamagedDay.Keep)
        => new(_directory.FullPath, damagedDay, NullOpenUrzednikLogger.Instance) { AfterMapping = FailTheSecondMapping(_mappings) };

    // The ministry's day decoded into the work directory, as the download client leaves it; the caller disposes it.
    private Task<WhiteListFlatFileDay> MinistryAsync() => StoreDays.MinistryAsync(_work, "ministry-" + Guid.NewGuid().ToString("N") + ".bin");

    // A file under the day's name, shorter than a day file's header: a stored day for a list or a delete, and a damaged file for the
    // day's first mapping (its check fails with a WhiteListFlatFileHeaderInvalidError).
    private void WriteShortDayFile() => File.WriteAllBytes(MinistryPath, [1, 2, 3]);

    // A hook after a first mapping (DayDirectory.AfterMapping) that counts the mappings in `mappings` and fails the second one at once.
    private static Func<DateOnly, CancellationToken, Task> FailTheSecondMapping(StrongBox<int> mappings)
        => (_, _) => Interlocked.Increment(ref mappings.Value) == 1
            ? Task.CompletedTask
            : throw new InvalidOperationException("The day was mapped a second time.");

    // The lock of the writes is free again: a call that kept it would make every later import, list, delete or removal wait forever.
    private static void ShouldHaveReleasedTheWriteLock(DayDirectory days)
        => days.Writes.CurrentCount.ShouldBe(1, "the call kept the lock of the writes");
}
