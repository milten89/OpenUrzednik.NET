using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Formats;

/// <summary>
/// The decode both built-in archive formats share (ADR-0027): each recognizes its own bytes and the other's, by the binary day file's
/// magic number or the 7z signature, so archives kept before a change of the format stay readable.
/// </summary>
internal static class StoredArchive
{
    // The binary day file's magic number, the longer of the two signatures (the 7z signature has 6 bytes).
    private const int PrefixLength = 8;

    /// <summary>
    /// Reads the first bytes of <paramref name="stored"/> and returns a content of the kind they name, over those bytes and the rest of
    /// the stream; a <see cref="SerializationError"/> when they name neither.
    /// </summary>
    internal static async Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(Stream stored, CancellationToken cancellationToken)
    {
        var prefix = new byte[PrefixLength];
        try
        {
            await stored.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException)
        {
            // Shorter than either signature: neither a 7z archive nor a binary day file.
            return OpenUrzednikResult.Failure<WhiteListFlatFileArchiveContent>(Unrecognized());
        }

        var kind = Recognize(prefix);
        if (kind == default)
            return OpenUrzednikResult.Failure<WhiteListFlatFileArchiveContent>(Unrecognized());

        // The content owns the stream it is given and the result hands the content to the caller; the stored stream stays the
        // caller's (PrefixedReadStream doesn't dispose it). Nothing can throw between the creation and the hand-over (neither factory
        // throws for a stream, nor does Success), so no DisposeGuard: its Release would be a mutant no test can tell apart, since a
        // disposed PrefixedReadStream still reads.
#pragma warning disable CA2000, IDISP001 // Handed to the caller in the result, as above.
        var content = kind == WhiteListFlatFileArchiveKind.Binary
            ? WhiteListFlatFileArchiveContent.Binary(new PrefixedReadStream(prefix, PrefixLength, stored))
            : WhiteListFlatFileArchiveContent.MinistryArchive(new PrefixedReadStream(prefix, PrefixLength, stored));
#pragma warning restore CA2000, IDISP001
        return OpenUrzednikResult.Success(content);
    }

    /// <summary>The kind of archive a stored file's first bytes name, or <see langword="default"/> for neither.</summary>
    internal static WhiteListFlatFileArchiveKind Recognize(ReadOnlySpan<byte> prefix)
    {
        if (prefix.StartsWith(BinaryDayFormat.Magic))
            return WhiteListFlatFileArchiveKind.Binary;

        return prefix.StartsWith(SevenZipStartHeader.Signature) ? WhiteListFlatFileArchiveKind.MinistryArchive : default;
    }

    private static SerializationError Unrecognized()
        => new("The stored flat-file archive is neither the ministry's .7z archive nor the library's binary day file.");
}
