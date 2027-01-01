using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// A lookup holding a lease finishes on the mapping even after the store retired it; the last release unmaps the day.
public sealed class DayLeaseTest
{
    private const string DayPath = "20261212.bin";

    private static readonly DateTime LastWrite = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Retire_LeaseHeld_UnmapsAfterTheLastRelease()
    {
        // Arrange
        using var lookup = new CountingLookup();
        var lease = new DayLease(lookup, DayPath, 10, LastWrite);
        lease.TryAcquire().ShouldBeTrue();

        // Act
        lease.Retire();

        // Assert
        lookup.Disposals.ShouldBe(0);
        lease.Release();
        lookup.Disposals.ShouldBe(1);
        lease.TryAcquire().ShouldBeFalse();
    }

    [Fact]
    public void Retire_Twice_ReleasesTheStoresReferenceOnce()
    {
        // Arrange
        using var lookup = new CountingLookup();
        var lease = new DayLease(lookup, DayPath, 10, LastWrite);
        lease.TryAcquire().ShouldBeTrue();

        // Act
        lease.Retire();
        lease.Retire();

        // Assert: the holder's reference is still there; its release unmaps the day.
        lookup.Disposals.ShouldBe(0);
        lease.Release();
        lookup.Disposals.ShouldBe(1);
    }

    [Fact]
    public void TryAcquire_RetiredWhileHeld_RefusesANewLookup()
    {
        // Arrange: a lookup still holds the lease when the store retires it.
        using var lookup = new CountingLookup();
        var lease = new DayLease(lookup, DayPath, 10, LastWrite);
        lease.TryAcquire().ShouldBeTrue();
        lease.Retire();

        // Act
        var acquired = lease.TryAcquire();

        // Assert: a new lookup opens the day again instead of reading the retired mapping.
        acquired.ShouldBeFalse();
        lookup.Disposals.ShouldBe(0);
    }

    [Fact]
    public void TryAcquire_NotRetired_TakesAReference()
    {
        // Arrange
        using var lookup = new CountingLookup();
        var lease = new DayLease(lookup, DayPath, 10, LastWrite);

        // Act
        var first = lease.TryAcquire();
        var second = lease.TryAcquire();

        // Assert
        first.ShouldBeTrue();
        second.ShouldBeTrue();
        lease.Release();
        lease.Release();
        lookup.Disposals.ShouldBe(0);
        lease.Retire();
        lookup.Disposals.ShouldBe(1);
        lease.Lookup.ShouldBeSameAs(lookup);
        lease.Path.ShouldBe(DayPath);
    }

    [Fact]
    public void TryReportDamagedIndex_CalledAgain_IsTrueOnlyTheFirstTime()
    {
        // Arrange
        using var lookup = new CountingLookup();
        var lease = new DayLease(lookup, DayPath, 10, LastWrite);

        // Act
        var reports = new[] { lease.TryReportDamagedIndex(), lease.TryReportDamagedIndex(), lease.TryReportDamagedIndex() };

        // Assert
        reports.ShouldBe([true, false, false]);
    }

    [Fact]
    public void Maps_SameLengthAndTime_IsTrueOtherwiseFalse()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        File.WriteAllBytes(path, new byte[10]);
        File.SetLastWriteTimeUtc(path, LastWrite);
        var file = new FileInfo(path);
        using var lookup = new CountingLookup();

        // Act & Assert
        new DayLease(lookup, DayPath, 10, LastWrite).Maps(file).ShouldBeTrue();
        new DayLease(lookup, DayPath, 11, LastWrite).Maps(file).ShouldBeFalse();
        new DayLease(lookup, DayPath, 10, LastWrite.AddSeconds(1)).Maps(file).ShouldBeFalse();
    }

    private sealed class CountingLookup() : DayLookup(new WhiteListFlatFileDayInfo(new DateTime(2026, 12, 12), 5000, [], 0, 0))
    {
        public int Disposals { get; private set; }

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP010:Call base.Dispose(disposing)", Justification = "DayLookup.Dispose() is abstract: there is no base implementation to call.")]
        public override void Dispose() => Disposals++;

        protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset)
        {
            damagedOffset = 0;
            return Missing;
        }
    }
}
