using System.Collections.ObjectModel;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The contract of IWhiteListFlatFileStore (ADR-0027) that every built-in store keeps; each store's test class derives from this one and
// runs every test here. Days are decoded into a work directory, as the download client does.
public abstract partial class WhiteListFlatFileStoreContractTest : IDisposable
{
    protected static readonly DateTime MinistryDay = ArchiveFixtures.Day.ToPublicDate();
    protected static readonly DateTime SyntheticDay = SampleDay.ToPublicDate();

    protected WhiteListFlatFileStoreContractTest()
    {
        Disposables.Add(Work);
    }

    private protected TempDirectory Work { get; } = new();

    // Disposed in reverse order: what a test adds after the work directory goes first.
    protected Collection<IDisposable> Disposables { get; } = [];

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        for (var i = Disposables.Count - 1; i >= 0; i--)
            Disposables[i].Dispose();
    }

    /// <summary>A new, empty store; each call makes another one.</summary>
    protected abstract IWhiteListFlatFileStore CreateStore();

    protected async Task<WhiteListFlatFileDay> MinistryAsync()
    {
        var day = await StoreDays.MinistryAsync(Work, "ministry-" + Guid.NewGuid().ToString("N") + ".bin");
        Disposables.Add(day);
        return day;
    }

    protected async Task<WhiteListFlatFileDay> SyntheticAsync(byte[][] active, byte[][] exempt)
    {
        var day = await StoreDays.SyntheticAsync(Work, active, exempt, "synthetic-" + Guid.NewGuid().ToString("N") + ".bin");
        Disposables.Add(day);
        return day;
    }

    protected async Task<IWhiteListFlatFileStore> StoreWithAsync(params WhiteListFlatFileDay[] days)
    {
        var store = CreateStore();
        foreach (var day in days)
            (await store.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        return store;
    }

    // Both lists of the ministry's test day, read from a copy of its own.
    protected async Task<(List<WhiteListFlatFileHash> Active, List<WhiteListFlatFileHash> Exempt)> MinistryHashesAsync()
    {
        using var day = await StoreDays.MinistryAsync(Work, "hashes-" + Guid.NewGuid().ToString("N") + ".bin");
        using var active = day.OpenActive();
        using var exempt = day.OpenExempt();
        return ((await ReadAllAsync(active, 8)).Select(StoreDays.Hash).ToList(), (await ReadAllAsync(exempt, 8)).Select(StoreDays.Hash).ToList());
    }

    protected static async Task<WhiteListFlatFileMatch> FindAsync(IWhiteListFlatFileStore store, DateTime day, params byte[][] hashes)
    {
        var result = await store.FindAsync(day, hashes.Select(StoreDays.Hash).ToArray(), Token);
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        return result.Value;
    }

    protected static WhiteListFlatFileDayNotFoundError ShouldBeDayNotFound<T>(OpenUrzednikResult<T> result, DateTime day)
    {
        result.IsFailure.ShouldBeTrue();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
        error.Date.ShouldBe(day);
        return error;
    }

    protected static byte[][] Hashes(Faker faker, int count) => SortedHashes(faker, count);

    protected static Faker NewFaker() => new Faker().WithConstantSeed();

    protected static CancellationToken Cancelled() => new(canceled: true);
}
