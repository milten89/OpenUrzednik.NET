using System.Globalization;
using System.Security.Cryptography;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Reads the ministry's 7z archive (ADR-0024, ADR-0027) and decodes its JSON into a binary day file in one pass: the start header is
/// checked first (<see cref="SevenZipStartHeader"/>), then the entries, exactly <c>yyyymmdd.json</c> and
/// <c>yyyymmdd.json.sha512sum</c> of the requested day, in either order, within the limits; then SharpCompress decompresses the solid
/// block once, front to back, while the JSON is decoded (<see cref="JsonDayDecoder"/>) and hashed with SHA-512, and the checksum is
/// compared at the end.
/// </summary>
/// <remarks>
/// <para>
/// 7-Zip stores the JSON before its <c>.sha512sum</c> (it sorts the entries by name), so the checksum is known only after the JSON
/// went by: whatever the order, the decoded file is kept only when both match, and deleted otherwise.
/// </para>
/// <para>
/// An archive that isn't a 7z archive, is damaged or truncated, holds other entries or breaks a limit is a
/// <see cref="SerializationError"/> (with SharpCompress's exception, when it threw one); an archive of another day a
/// <see cref="WhiteListFlatFileDateMismatchError"/>; no checksum a <see cref="WhiteListFlatFileChecksumMissingError"/>, and another one
/// a <see cref="WhiteListFlatFileChecksumMismatchError"/>; the JSON's own errors come from <see cref="JsonDayDecoder"/>. Only
/// SharpCompress's read API is used, never its writers or <c>WriteToDirectory</c>. I/O failures of the work directory propagate
/// (ADR-0027), as does the caller's cancellation.
/// </para>
/// </remarks>
internal static class ArchiveDecoder
{
    private const string JsonExtension = ".json";
    private const string ChecksumExtension = ".sha512sum";

    // "yyyymmdd.json"
    private const int DateLength = 8;
    private const int JsonNameLength = DateLength + 5;

    private const string EntriesMessage = "The flat file's archive doesn't hold exactly the day's JSON and its .sha512sum.";

    /// <summary>
    /// Decodes the archive into a new binary day file at <paramref name="outputPath"/>.
    /// </summary>
    /// <param name="archive">The whole archive: readable and seekable, at any position; it stays open.</param>
    /// <param name="outputPath">A file that doesn't exist yet, in the work directory.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    internal static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream archive, string outputPath, DateOnly expectedDate, CancellationToken cancellationToken)
        => DecodeAsync(archive, outputPath, expectedDate, new DecoderSettings(), cancellationToken);

    /// <summary>
    /// Decodes the archive into a new binary day file at <paramref name="outputPath"/>, with the given settings of the JSON decoder.
    /// </summary>
    /// <param name="archive">The whole archive: readable and seekable, at any position; it stays open.</param>
    /// <param name="outputPath">A file that doesn't exist yet, in the work directory.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="settings">The JSON decoder's buffer and limits (tests use small ones); <see cref="DecoderSettings.MaxLength"/> also
    /// bounds the JSON entry's size.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream archive, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, CancellationToken cancellationToken)
    {
        var result = await ReadAsync(archive, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
        // A day decoded before its checksum failed, or before the rest of the archive broke, isn't kept.
        if (result.IsFailure)
            File.Delete(outputPath);
        return result;
    }

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ReadAsync(Stream archive, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, CancellationToken cancellationToken)
    {
        var length = archive.Length;
        if (length > FlatFileLimits.MaxArchiveLength)
            return Corrupt("The flat file's archive is longer than the limit.");
        if (length < SevenZipStartHeader.Length)
            return Corrupt("The flat file's archive is shorter than a 7z start header.");

        var header = new byte[SevenZipStartHeader.Length];
        archive.Position = 0;
        await archive.ReadExactlyAsync(header.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (!SevenZipStartHeader.IsValid(header, length))
            return Corrupt("The flat file's archive has no valid 7z start header.");

        try
        {
            using var sevenZip = SevenZipArchive.OpenArchive(archive, new ReaderOptions { LeaveStreamOpen = true });
            return await ReadEntriesAsync(sevenZip, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
        }
        // What SharpCompress 0.50.12 throws on a damaged archive, besides its own exceptions: found and pinned by the fuzz tests
        // (ArchiveDecoderTest.DecodeAsync_Damaged…), each from its header parser or LZMA decoder. A type not listed here propagates.
        catch (SharpCompressException exception)
        {
            return Corrupt(exception);
        }
        catch (IndexOutOfRangeException exception)
        {
            return Corrupt(exception);
        }
        catch (NotSupportedException exception)
        {
            return Corrupt(exception);
        }
        catch (NullReferenceException exception)
        {
            return Corrupt(exception);
        }
        catch (OverflowException exception)
        {
            return Corrupt(exception);
        }
        catch (ArgumentNullException exception)
        {
            return Corrupt(exception);
        }
    }

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ReadEntriesAsync(IArchive sevenZip, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, CancellationToken cancellationToken)
    {
        IArchiveEntry? json = null;
        IArchiveEntry? checksum = null;
        var day = default(DateOnly);
        foreach (var entry in sevenZip.Entries)
        {
            if (json is null && TryGetDay(entry.Key, out day))
                json = entry;
            else if (checksum is null)
                checksum = entry;
            else
                return Corrupt(EntriesMessage);
        }

        if (json is null || (checksum is not null && checksum.Key != json.Key + ChecksumExtension))
            return Corrupt(EntriesMessage);
        if (day.DayNumber != expectedDate.DayNumber)
        {
            return new(new WhiteListFlatFileDateMismatchError("The flat file's archive holds another day than the one requested.",
                expectedDate.ToPublicDate(), day.ToPublicDate()));
        }

        if (json.Size > settings.MaxLength)
            return Corrupt("The flat file's JSON is longer than the limit.");
        if (checksum is null)
            return new(new WhiteListFlatFileChecksumMissingError("The flat file's archive has no .sha512sum entry."));
        if (checksum.Size > FlatFileLimits.MaxChecksumLength)
            return Corrupt("The flat file's .sha512sum entry is longer than the limit.");

        return await DecodeEntriesAsync(sevenZip, checksum.Key!, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
    }

    // One pass over the solid block: the JSON through the decoder and SHA-512, the .sha512sum into its checksum, in archive order.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeEntriesAsync(IArchive sevenZip, string checksumKey, string outputPath,
        DateOnly expectedDate, DecoderSettings settings, CancellationToken cancellationToken)
    {
        using var reader = sevenZip.ExtractAllEntries();
        // Stryker disable once Statement : equivalent, IncrementalHash holds no file or lock; disposing it only frees its hash state early
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        byte[]? expected = null;
        BinaryDayInfo? info = null;
        while (reader.MoveToNextEntry())
        {
            using var entry = reader.OpenEntryStream();
            if (reader.Entry.Key == checksumKey)
            {
                expected = ReadChecksum(entry);
                continue;
            }

            using var json = new HashingReadStream(entry, sha);
            var decoded = await JsonDayDecoder.DecodeAsync(json, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
            if (decoded.IsFailure)
                return decoded;
            info = decoded.Value;
        }

        if (expected is null)
            return new(new WhiteListFlatFileChecksumMissingError("The flat file's .sha512sum entry holds no SHA-512 checksum."));

        var actual = sha.GetHashAndReset();
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            return new(new WhiteListFlatFileChecksumMismatchError("The flat file's JSON doesn't match the checksum in its .sha512sum entry.",
                "SHA-512", LowerHex.ToString(expected), LowerHex.ToString(actual)));
        }

        // The entries were checked: the reader went through the JSON, so it was decoded.
        return new OpenUrzednikResult<BinaryDayInfo>(info!);
    }

    // Byte by byte (at most MaxChecksumLength bytes, checked against the entry's size; LZMA decodes into its own window). A read of
    // the rest of the buffer would leave an equivalent mutant of its count (ADR-0020).
    private static byte[]? ReadChecksum(Stream entry)
    {
        var buffer = new byte[FlatFileLimits.MaxChecksumLength];
        var length = 0;
        int value;
        while ((value = entry.ReadByte()) != -1)
            buffer[length++] = (byte)value;
        var checksum = new byte[Sha512Sum.HashLength];
        return Sha512Sum.TryParse(buffer.AsSpan(0, length), checksum) ? checksum : null;
    }

    // "yyyymmdd.json" with a valid date.
    private static bool TryGetDay(string? key, out DateOnly day)
    {
        day = default;
        var number = 0;
        return key is { Length: JsonNameLength }
            && key.EndsWith(JsonExtension, StringComparison.Ordinal)
            && int.TryParse(key.AsSpan(0, DateLength), NumberStyles.None, CultureInfo.InvariantCulture, out number)
            && DayDate.TryFromNumber(number, out day);
    }

    private static OpenUrzednikResult<BinaryDayInfo> Corrupt(string message) => new(new SerializationError(message));

    private static OpenUrzednikResult<BinaryDayInfo> Corrupt(Exception exception)
        => new(new SerializationError("The flat file's archive can't be read.", exception));
}
