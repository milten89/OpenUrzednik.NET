using System.Security.Cryptography;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using SharpCompress.Archives.SevenZip;
using SharpCompress.Readers;

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// The ways from the ministry's 7z archive to a binary day file (#449): the package's streaming path (<see cref="ArchiveDecoder"/>:
/// LZMA straight into the JSON decoder, hashed with SHA-512 on the way), extracting the JSON to disk first and decoding the file, and
/// the LZMA decode alone. Only SharpCompress's read API, as the package uses it.
/// </summary>
internal static class ArchiveReading
{
    internal const int CopyBufferLength = 1 << 20;

    /// <summary>The package's path.</summary>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> StreamAsync(string archivePath, string outputPath, DateOnly day)
    {
        using var archive = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, WhiteListFlatFileDownloadClient.WorkFileBufferSize, FileOptions.Asynchronous);
        return await ArchiveDecoder.DecodeAsync(archive, outputPath, day, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>The JSON extracted to <paramref name="jsonPath"/> first (SHA-512 on the way, as the package checks it), then decoded.</summary>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> ExtractThenDecodeAsync(string archivePath, string jsonPath, string outputPath, DateOnly day)
    {
        ExtractJson(archivePath, jsonPath);

        using var json = new FileStream(jsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await JsonDayDecoder.DecodeAsync(json, outputPath, day, CancellationToken.None).ConfigureAwait(false);
    }

    // Synchronous on purpose: the benchmark compares this path with the streaming one, and the extraction is plain blocking reads and writes.
    private static void ExtractJson(string archivePath, string jsonPath)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var archive = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920);
        using var sevenZip = SevenZipArchive.OpenArchive(archive, new ReaderOptions { LeaveStreamOpen = true });
        using var reader = sevenZip.ExtractAllEntries();
        var buffer = new byte[CopyBufferLength];
        while (reader.MoveToNextEntry())
        {
            using var entry = reader.OpenEntryStream();
            if (reader.Entry.Key?.EndsWith(".json", StringComparison.Ordinal) != true)
            {
                // The .sha512sum entry: read to its end, so the reader moves on.
                while (entry.Read(buffer, 0, buffer.Length) != 0)
                {
                    // Nothing to keep: the loop only advances the entry to its end.
                }

                continue;
            }

            using var output = new FileStream(jsonPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
            int read;
            while ((read = entry.Read(buffer, 0, buffer.Length)) != 0)
            {
                sha.AppendData(buffer, 0, read);
                output.Write(buffer, 0, read);
            }
        }

        _ = sha.GetHashAndReset();
    }

    /// <summary>Decompresses every entry and drops the bytes: the LZMA decode alone. Returns the bytes decoded.</summary>
    internal static long DecompressOnly(string archivePath) => DecompressOnly(archivePath, 81_920, 0);

    /// <summary>As <see cref="DecompressOnly(string)"/>, with the archive file's buffer and SharpCompress's reader buffer (0: its default).</summary>
    internal static long DecompressOnly(string archivePath, int fileBufferSize, int readerBufferSize)
    {
        using var archive = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, fileBufferSize);
        var options = new ReaderOptions { LeaveStreamOpen = true };
        if (readerBufferSize > 0)
            options = new ReaderOptions { LeaveStreamOpen = true, BufferSize = readerBufferSize };
        using var sevenZip = SevenZipArchive.OpenArchive(archive, options);
        using var reader = sevenZip.ExtractAllEntries();
        var buffer = new byte[CopyBufferLength];
        long total = 0;
        while (reader.MoveToNextEntry())
        {
            using var entry = reader.OpenEntryStream();
            int read;
            while ((read = entry.Read(buffer, 0, buffer.Length)) != 0)
                total += read;
        }

        return total;
    }
}
