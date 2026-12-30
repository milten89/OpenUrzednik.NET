using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

// Components of an app's own that the Use… methods build with ActivatorUtilities: each takes the container's ActivationCounter, so a
// test sees how often the container created and disposed it, and delegates its work to a built-in component.

/// <summary>Counts, per type, the components created and disposed, and the retention policy's calls.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The tests register it, and the container creates it.")]
internal sealed class ActivationCounter
{
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    public int this[string name]
    {
        get
        {
            lock (_counts)
                return _counts.TryGetValue(name, out var count) ? count : 0;
        }
    }

    public void Add(string name)
    {
        lock (_counts)
            _counts[name] = this[name] + 1;
    }
}

/// <summary>The options of <see cref="CountingStore"/>.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options framework creates it.")]
internal sealed class CountingStoreOptions
{
    public string? Name { get; set; }
}

/// <summary>The options of <see cref="CountingArchiveStore"/>.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options framework creates it.")]
internal sealed class CountingArchiveStoreOptions
{
    public string? Directory { get; set; }
}

/// <summary>A hot store of the app's own, on the memory store, which the container disposes.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "ActivatorUtilities creates it in the package under test.")]
internal sealed class CountingStore : IWhiteListFlatFileStore, IDisposable
{
    private readonly WhiteListFlatFileMemoryStore _inner = new();
    private readonly ActivationCounter _counter;

    public CountingStore(CountingStoreOptions options, ActivationCounter counter, TimeProvider timeProvider)
    {
        Options = options;
        TimeProvider = timeProvider;
        _counter = counter;
        counter.Add(nameof(CountingStore));
    }

    public CountingStoreOptions Options { get; }

    public TimeProvider TimeProvider { get; }

    public void Dispose() => _counter.Add(nameof(CountingStore) + ".Dispose");

    public Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default) => _inner.ImportAsync(day, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes, CancellationToken cancellationToken = default)
        => _inner.FindAsync(day, hashes, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.GetDayAsync(day, cancellationToken);

    public Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default) => _inner.ListDaysAsync(cancellationToken);

    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.DeleteDayAsync(day, cancellationToken);
}

/// <summary>A hot store of the app's own that takes the disk store's options, which the package doesn't build itself.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "ActivatorUtilities creates it in the package under test.")]
internal sealed class DiskOptionsStore(WhiteListFlatFileDiskStoreOptions options) : IWhiteListFlatFileStore
{
    private readonly WhiteListFlatFileMemoryStore _inner = new();

    public WhiteListFlatFileDiskStoreOptions Options { get; } = options;

    public Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default) => _inner.ImportAsync(day, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes, CancellationToken cancellationToken = default)
        => _inner.FindAsync(day, hashes, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.GetDayAsync(day, cancellationToken);

    public Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default) => _inner.ListDaysAsync(cancellationToken);

    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.DeleteDayAsync(day, cancellationToken);
}

/// <summary>An archive store of the app's own, on the disk archive store in its options' directory.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "ActivatorUtilities creates it in the package under test.")]
internal sealed class CountingArchiveStore : IWhiteListFlatFileArchiveStore
{
    private readonly WhiteListFlatFileDiskArchiveStore _inner;

    public CountingArchiveStore(CountingArchiveStoreOptions options, ActivationCounter counter)
    {
        Options = options;
        _inner = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = options.Directory });
        counter.Add(nameof(CountingArchiveStore) + ":" + options.Directory);
    }

    public CountingArchiveStoreOptions Options { get; }

    public Task<OpenUrzednikResult> SaveAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default) => _inner.SaveAsync(day, archive, cancellationToken);

    public Task<OpenUrzednikResult> ReplaceAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default) => _inner.ReplaceAsync(day, archive, cancellationToken);

    public Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.OpenAsync(day, cancellationToken);

    public Task<OpenUrzednikResult<Stream>> OpenPreviousAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.OpenPreviousAsync(day, cancellationToken);

    public Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListDaysAsync(CancellationToken cancellationToken = default) => _inner.ListDaysAsync(cancellationToken);

    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default) => _inner.DeleteDayAsync(day, cancellationToken);
}

/// <summary>An archive format of the app's own, on the binary format.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "ActivatorUtilities creates it in the package under test.")]
internal sealed class CountingArchiveFormat : IWhiteListFlatFileArchiveFormat
{
    private readonly WhiteListFlatFileBinaryArchiveFormat _inner = new();

    public CountingArchiveFormat(ActivationCounter counter) => counter.Add(nameof(CountingArchiveFormat));

    public Task<OpenUrzednikResult<Stream>> EncodeAsync(WhiteListFlatFileDay day, Stream ministryArchive, CancellationToken cancellationToken = default)
        => _inner.EncodeAsync(day, ministryArchive, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(DateTime day, Stream stored, CancellationToken cancellationToken = default)
        => _inner.DecodeAsync(day, stored, cancellationToken);
}

/// <summary>A retention policy of the app's own, which deletes nothing and counts its calls.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "ActivatorUtilities creates it in the package under test.")]
internal sealed class CountingRetentionPolicy : IWhiteListFlatFileRetentionPolicy
{
    private readonly ActivationCounter _counter;

    public CountingRetentionPolicy(ActivationCounter counter)
    {
        _counter = counter;
        counter.Add(nameof(CountingRetentionPolicy));
    }

    public IReadOnlyList<DateTime> SelectDaysToDelete(WhiteListFlatFileRetentionContext context)
    {
        _counter.Add(nameof(SelectDaysToDelete));
        return [];
    }
}
