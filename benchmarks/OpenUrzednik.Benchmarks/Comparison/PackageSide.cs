using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// The package as the library comparison (#465) sets it up for each profile (<see cref="WhiteListFlatFileProfile"/>): the profile in the
/// options of the download client, the refresher and the verifier, and the disk store's read method as the dependency injection package
/// picks it for the profile (file reads for Memory, the mapped file otherwise). No archive store.
/// </summary>
internal static class PackageSide
{
    /// <summary>The profiles the comparison measures, in the order its tables show them.</summary>
    internal static readonly WhiteListFlatFileProfile[] Profiles = [WhiteListFlatFileProfile.Memory, WhiteListFlatFileProfile.Balanced, WhiteListFlatFileProfile.Speed];

    /// <summary>The library store of the check benchmarks for <paramref name="profile"/>.</summary>
    internal static StoreKind StoreKindOf(WhiteListFlatFileProfile profile)
        => profile == WhiteListFlatFileProfile.Memory ? StoreKind.LibraryDiskRandomAccess : StoreKind.LibraryDisk;

    /// <summary>The disk store in <c>hot</c> under <paramref name="folder"/>, with <paramref name="profile"/>'s read method.</summary>
    internal static WhiteListFlatFileDiskStore OpenStore(string folder, WhiteListFlatFileProfile profile)
        => new(new WhiteListFlatFileDiskStoreOptions
        {
            Directory = StoreDirectory(folder),
            ReadMethod = profile == WhiteListFlatFileProfile.Memory ? WhiteListFlatFileReadMethod.RandomAccess : WhiteListFlatFileReadMethod.MemoryMapped,
        });

    /// <summary>Where <see cref="OpenStore"/> keeps the day under <paramref name="folder"/>.</summary>
    internal static string StoreDirectory(string folder) => Path.Join(folder, "hot");

    /// <summary>A refresher that downloads over <paramref name="http"/> into <paramref name="store"/>, its work files under <paramref name="folder"/>.</summary>
    internal static WhiteListFlatFileRefresher Refresher(HttpClient http, IWhiteListFlatFileStore store, string folder, WhiteListFlatFileProfile profile,
        TimeProvider clock)
    {
        var options = new WhiteListFlatFileOptions { Profile = profile, MaxArchiveDays = 0, WorkDirectory = Path.Join(folder, "work") };
        var client = new WhiteListFlatFileDownloadClient(http, options, clock);
        return new WhiteListFlatFileRefresher(client, store, archiveStore: null, options: options, timeProvider: clock);
    }

    /// <summary>The verifier with <paramref name="profile"/>, on the default clock (it reads the clock only for its metrics).</summary>
    internal static WhiteListFlatFileVerifier Verifier(IWhiteListFlatFileStore store, WhiteListFlatFileProfile profile)
        => new(store, new WhiteListFlatFileOptions { Profile = profile });

    /// <summary>One check of <paramref name="check"/>'s strings on <paramref name="day"/>.</summary>
    internal static WhiteListFlatFileCheckResult Check(WhiteListFlatFileVerifier verifier, ComparisonCase check, DateTime day)
        => verifier.CheckNipBankAccountAsync(check.Nip, check.Account, day).GetAwaiter().GetResult().EnsureSuccess();

    /// <summary>The <c>memory</c> command's prepare (<see cref="ComparisonMemory"/>): the day into an empty store in <paramref name="folder"/>.</summary>
    internal static string PrepareInto(string variant, string folder, Uri payload, DataSet data)
    {
        var profile = Enum.Parse<WhiteListFlatFileProfile>(variant);
        using var http = LoopbackHandler.CreateClient(payload, data.Day);
        using var store = OpenStore(folder, profile);
        var result = Refresher(http, store, folder, profile, new FixedTimeProvider(data.Day)).RefreshAsync(data.Day.ToPublicDate()).GetAwaiter().GetResult();
        if (result.IsFailure)
            throw new InvalidOperationException("The refresh failed: " + result.Errors[0].Message);
        return StoreDirectory(folder);
    }

    /// <summary>The <c>memory</c> command's check (<see cref="ComparisonMemory"/>): every pair once, then the batch, on the store in <paramref name="folder"/>.</summary>
    internal static string CheckIn(string variant, string folder, DataSet data)
    {
        var profile = Enum.Parse<WhiteListFlatFileProfile>(variant);
        var set = ComparisonSet.Read(data);
        using var store = OpenStore(folder, profile);
        var verifier = Verifier(store, profile);
        var day = data.Day.ToPublicDate();
        foreach (var check in set.Cases)
            ComparisonSet.Expect(check, Answer(Check(verifier, check, day)), "The package");
        var batch = set.Batch();
        Parallel.For(0, batch.Length, i => Check(verifier, batch[i], day));
        return StoreDirectory(folder);
    }

    /// <summary>The package's answer in the comparison's form (<see cref="ComparisonSet.Answer"/>).</summary>
    internal static string Answer(WhiteListFlatFileCheckResult check)
        => ComparisonSet.Answer(check.VatStatus is not null, check.VatStatus == VatStatus.Exempt, check.VirtualAccount);
}
