using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A day's kept archive turned back into something the download client can open (ADR-0027): what an archive format's decode returns
/// on a restore. It owns <see cref="Stream"/>: disposing the content disposes the stream.
/// </summary>
/// <remarks>
/// A content only carries the bytes; the download client checks them when it opens the day (the ministry's checksum for
/// <see cref="WhiteListFlatFileArchiveKind.MinistryArchive"/>; the header, the checksums, the counts, the sort order, the indexes and
/// the masks for <see cref="WhiteListFlatFileArchiveKind.Binary"/>), so an archive format never builds a <see cref="WhiteListFlatFileDay"/> itself.
/// </remarks>
public sealed class WhiteListFlatFileArchiveContent : IDisposable
{
    private WhiteListFlatFileArchiveContent(WhiteListFlatFileArchiveKind kind, Stream stream)
    {
        Kind = kind;
        Stream = stream;
    }

    /// <summary>Gets what <see cref="Stream"/> holds.</summary>
    public WhiteListFlatFileArchiveKind Kind { get; }

    /// <summary>Gets the stream of the archive or file; it need not support seeking (the download client copies it first).</summary>
    public Stream Stream { get; }

    /// <summary>
    /// Creates a content that holds the ministry's <c>.7z</c> archive.
    /// </summary>
    /// <param name="archive">The archive's bytes; the content takes ownership of the stream.</param>
    /// <returns>The content, with <see cref="Kind"/> <see cref="WhiteListFlatFileArchiveKind.MinistryArchive"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> is <see langword="null"/>.</exception>
    public static WhiteListFlatFileArchiveContent MinistryArchive(Stream archive)
    {
        ArgumentNullException.ThrowIfNull(archive);

        return new WhiteListFlatFileArchiveContent(WhiteListFlatFileArchiveKind.MinistryArchive, archive);
    }

    /// <summary>
    /// Creates a content that holds the library's binary day file.
    /// </summary>
    /// <param name="file">The file's bytes; the content takes ownership of the stream.</param>
    /// <returns>The content, with <see cref="Kind"/> <see cref="WhiteListFlatFileArchiveKind.Binary"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
    public static WhiteListFlatFileArchiveContent Binary(Stream file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return new WhiteListFlatFileArchiveContent(WhiteListFlatFileArchiveKind.Binary, file);
    }

    /// <summary>Disposes <see cref="Stream"/>.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The content takes ownership of the stream passed to MinistryArchive or Binary, as documented.")]
    public void Dispose() => Stream.Dispose();
}
