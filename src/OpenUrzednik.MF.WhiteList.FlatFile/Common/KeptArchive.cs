using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// Receives the ministry's <c>.7z</c> a download verified, which <see cref="WhiteListFlatFileDownloadClient"/> otherwise deletes: the
/// refresher saves it to its archive stores (ADR-0027). It owns the archive's work file, which is deleted when it is disposed.
/// </summary>
internal sealed class KeptArchive : IDisposable
{
    private Stream? _archive;

    /// <summary>Gets the archive, from its start, or <see langword="null"/> when the download failed (nothing was kept).</summary>
    internal Stream? Archive => _archive;

    /// <summary>Takes the archive over; the download client calls it once, after a successful download.</summary>
    internal void Keep(Stream archive) => _archive = archive;

    /// <summary>Disposes the archive, which deletes its work file.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "Keep takes the archive over, as documented: the download client releases its own guard of the work file when it hands it here.")]
    public void Dispose() => _archive?.Dispose();
}
