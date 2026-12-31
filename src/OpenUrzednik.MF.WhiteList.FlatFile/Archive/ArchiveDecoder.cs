using System.Globalization;
using System.Security.Cryptography;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Readers;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Reads the ministry's 7z archive (ADR-0024, ADR-0027) and decodes its JSON into a binary day file in one pass: the start header is
/// checked first (<see cref="SevenZipStartHeader"/>), then the entries, exactly <c>yyyymmdd.json</c> and
/// <c>yyyymmdd.json.sha512sum</c> of the requested day, in either order, within the limits; then SharpCompress decompresses the solid
/// block once, front to back, while the JSON is decoded (<see cref="JsonDayDecoder"/>) and hashed with SHA-512, and the checksum is
/// compared at the end. With <see cref="ArchivePipelineSettings"/> the decompression runs on a thread of its own (the pipelined pass,
/// <c>ArchiveDecoder.Pipelined.cs</c>); the checks, the entries' order and the results are the same, except for damaged compressed data,
/// where either pass may report the JSON's error before the archive's (see <c>ArchiveDecoder.Pipelined.cs</c>).
/// </summary>
/// <remarks>
/// <para>
/// 7-Zip stores the JSON before its <c>.sha512sum</c> (it sorts the entries by name), so the checksum is known only after the JSON
/// went by: whatever the order, the decoded file is kept only when both match, and deleted otherwise.
/// </para>
/// <para>
/// An archive that isn't a 7z archive, is damaged or truncated, holds other entries or breaks a limit is a
/// <see cref="SerializationError"/> (with SharpCompress's exception, when it threw one); an archive of another day a
/// <see cref="WhiteListFlatFileDateMismatchError"/>; no <c>.sha512sum</c> entry a <see cref="WhiteListFlatFileChecksumMissingError"/>,
/// one that is empty, over 1 KiB or holds no checksum a <see cref="WhiteListFlatFileChecksumInvalidError"/>, and another checksum a
/// <see cref="WhiteListFlatFileChecksumMismatchError"/>; the JSON's own errors come from <see cref="JsonDayDecoder"/>. Only
/// SharpCompress's read API is used, never its writers or <c>WriteToDirectory</c>. I/O failures of the work directory propagate
/// (ADR-0027), as does the caller's cancellation.
/// </para>
/// </remarks>
internal static partial class ArchiveDecoder
{
    // SharpCompress's read buffer; its default is smaller. With the 1 MiB archive file buffer of the download client it halves the
    // decode of the real day (12.3 s against 20.7 s on .NET 10, #462).
    private const int ReaderBufferSize = 256 * 1024;

    private const string JsonExtension = ".json";
    private const string ChecksumExtension = ".sha512sum";

    // "yyyymmdd.json"
    private const int JsonNameLength = DayDate.Length + 5;

    private const string NoChecksumMessage = "The flat file's .sha512sum entry holds no SHA-512 checksum.";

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
    internal static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream archive, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, CancellationToken cancellationToken)
        => DecodeAsync(archive, outputPath, expectedDate, settings, pipeline: null, cancellationToken);

    /// <summary>
    /// Decodes the archive into a new binary day file at <paramref name="outputPath"/>, with the given settings of the JSON decoder and
    /// of the pipeline (#487).
    /// </summary>
    /// <param name="archive">The whole archive: readable and seekable, at any position; it stays open.</param>
    /// <param name="outputPath">A file that doesn't exist yet, in the work directory.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="settings">The JSON decoder's buffer and limits (tests use small ones); <see cref="DecoderSettings.MaxLength"/> also
    /// bounds the JSON entry's size.</param>
    /// <param name="pipeline">How the pipelined decode runs, or <see langword="null"/> for the single stream: one flow decompresses,
    /// decodes, hashes and writes.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream archive, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, ArchivePipelineSettings? pipeline, CancellationToken cancellationToken)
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

        var nextHeader = new byte[Math.Min(SevenZipStartHeader.NextHeaderSize(header), SevenZipPackedHeader.PrefixLength)];
        archive.Position = SevenZipStartHeader.NextHeaderStart(header);
        await archive.ReadExactlyAsync(nextHeader.AsMemory(), cancellationToken).ConfigureAwait(false);
        var packedHeaderError = SevenZipPackedHeader.Check(nextHeader);
        if (packedHeaderError is not null)
            return Corrupt(packedHeaderError);

        // Only the calls into SharpCompress turn their exceptions into ArchiveReadException (SharpCompressCalls); the package's own
        // code, the JSON decoder and the day file included, throws as it is.
        try
        {
            using var sevenZip = SharpCompressCalls.Call(archive,
                static stream => SevenZipArchive.OpenArchive(stream, new ReaderOptions { LeaveStreamOpen = true, BufferSize = ReaderBufferSize }));
            return await ReadEntriesAsync(sevenZip, outputPath, expectedDate, settings, pipeline, cancellationToken).ConfigureAwait(false);
        }
        catch (ArchiveReadException exception)
        {
            return Corrupt(exception.InnerException!);
        }
    }

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ReadEntriesAsync(IArchive sevenZip, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, ArchivePipelineSettings? pipeline, CancellationToken cancellationToken)
    {
        IArchiveEntry? json = null;
        IArchiveEntry? checksum = null;
        var day = default(DateOnly);
        // Listing the entries reads and parses the archive's file list.
        foreach (var entry in SharpCompressCalls.Call(sevenZip, static archive => new List<IArchiveEntry>(archive.Entries)))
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
            return new(new WhiteListFlatFileChecksumInvalidError("The flat file's .sha512sum entry is longer than the limit."));

        // The listing, the header and the checks above are the same for both; only the pass over the solid block differs.
        if (pipeline is null)
            return await DecodeEntriesAsync(sevenZip, checksum.Key!, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);

        return await DecodeEntriesPipelinedAsync(sevenZip, checksum.Key!, outputPath, expectedDate, settings, pipeline, cancellationToken).ConfigureAwait(false);
    }

    // One pass over the solid block: the JSON through the decoder and SHA-512, the .sha512sum into its checksum, in archive order.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeEntriesAsync(IArchive sevenZip, string checksumKey, string outputPath,
        DateOnly expectedDate, DecoderSettings settings, CancellationToken cancellationToken)
    {
        using var reader = SharpCompressCalls.Call(sevenZip, static archive => archive.ExtractAllEntries());
        // Stryker disable once Statement : equivalent, IncrementalHash holds no file or lock; disposing it only frees its hash state early
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var pass = new EntryPass(checksumKey, sha);
        var succeeded = false;
        try
        {
            while (SharpCompressCalls.Call(reader, static entries => entries.MoveToNextEntry()))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var failure = await ReadEntryAsync(reader, pass, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
                if (failure is not null)
                    return failure.Value;
            }

            // The entries were checked: the reader went through both, so the checksum was read and the JSON decoded.
            var expected = pass.Expected!;
            var actual = sha.GetHashAndReset();
            if (!actual.AsSpan().SequenceEqual(expected))
            {
                return new(new WhiteListFlatFileChecksumMismatchError("The flat file's JSON doesn't match the checksum in its .sha512sum entry.",
                    "SHA-512", Convert.ToHexStringLower(expected), Convert.ToHexStringLower(actual)));
            }

            succeeded = true;
            return new OpenUrzednikResult<BinaryDayInfo>(pass.Info!);
        }
        finally
        {
            // The day file exists once the JSON decoder succeeded (before that, the decoder deletes what it wrote, and a file that was
            // there before stays): a day decoded before its checksum failed, the archive broke or the caller cancelled isn't kept.
            if (pass.Info is not null && !succeeded)
                DeleteOutput(outputPath);
        }
    }

    // Reads the reader's current entry into the pass; returns a failure, or null when the entry was read to its end.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>?> ReadEntryAsync(IReader reader, EntryPass pass, string outputPath,
        DateOnly expectedDate, DecoderSettings settings, CancellationToken cancellationToken)
    {
        using var entry = SharpCompressCalls.Call(reader, static entries => entries.OpenEntryStream());
        var finished = false;
        try
        {
            if (reader.Entry.Key == pass.ChecksumKey)
            {
                // Read to its end, so the reader may stop here; a .sha512sum before the JSON then spares decoding it.
                pass.Expected = ReadChecksum(entry);
                if (pass.Expected is null)
                    return new(new WhiteListFlatFileChecksumInvalidError(NoChecksumMessage));
            }
            else
            {
                var decoded = await DecodeJsonAsync(entry, pass.Sha, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
                if (decoded.IsFailure)
                    return decoded;
                pass.Info = decoded.Value;
            }

            finished = true;
            return null;
        }
        finally
        {
            // An entry left before its end (an error, the caller's cancellation): SharpCompress's EntryStream.Dispose (0.50.12 and
            // 0.51.0), next, would decompress the rest of it, ignoring the token, unless the reader is cancelled. No entry is read
            // after it.
            if (!finished)
                reader.Cancel();
        }
    }

    // What one pass over the entries needs and finds: the checksum entry's key and the JSON's hash, then the checksum and the day.
    private sealed class EntryPass(string checksumKey, IncrementalHash sha)
    {
        internal string ChecksumKey { get; } = checksumKey;

        internal IncrementalHash Sha { get; } = sha;

        internal byte[]? Expected { get; set; }

        internal BinaryDayInfo? Info { get; set; }
    }

    // The JSON entry, hashed as the decoder reads it.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeJsonAsync(Stream entry, IncrementalHash sha, string outputPath, DateOnly expectedDate,
        DecoderSettings settings, CancellationToken cancellationToken)
    {
        using var json = new HashingReadStream(entry, sha);
        return await JsonDayDecoder.DecodeAsync(json, outputPath, expectedDate, settings, cancellationToken).ConfigureAwait(false);
    }

    // Best effort, so the result or exception that ended the decode stays the one the caller gets. Also deletes the download client's
    // binary day file that failed its check.
    internal static void DeleteOutput(string outputPath)
    {
        try
        {
            File.Delete(outputPath);
        }
        catch (IOException)
        {
            // A file the operating system won't delete yet (another process opened it): it stays for a later clean-up of the work directory.
        }
        catch (UnauthorizedAccessException)
        {
            // A file the process may not delete: it stays for a later clean-up of the work directory.
        }
    }

    // Byte by byte (at most MaxChecksumLength bytes, checked against the entry's size; LZMA decodes into its own window). A read of
    // the rest of the buffer would leave an equivalent mutant of its count (ADR-0028).
    private static byte[]? ReadChecksum(Stream entry)
    {
        var buffer = new byte[FlatFileLimits.MaxChecksumLength];
        var length = 0;
        int value;
        while ((value = SharpCompressCalls.Call(entry, static stream => stream.ReadByte())) != -1)
            buffer[length++] = (byte)value;
        var checksum = new byte[Sha512Sum.HashLength];
        return Sha512Sum.TryParse(buffer.AsSpan(0, length), checksum) ? checksum : null;
    }

    // "yyyymmdd.json" with a valid date.
    private static bool TryGetDay(string? key, out DateOnly day)
    {
        day = default;
        if (key is not { Length: JsonNameLength } || !key.EndsWith(JsonExtension, StringComparison.Ordinal))
            return false;

        // The parse in its own statement: inside the condition, a mutant that skips it leaves number unassigned (/stryker section 5).
        var parsed = int.TryParse(key.AsSpan(0, DayDate.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        return parsed && DayDate.TryFromNumber(number, out day);
    }

    private static OpenUrzednikResult<BinaryDayInfo> Corrupt(string message) => new(new SerializationError(message));

    private static OpenUrzednikResult<BinaryDayInfo> Corrupt(Exception exception)
        => new(new SerializationError("The flat file's archive can't be read.", exception));
}
