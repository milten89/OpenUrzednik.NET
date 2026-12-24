using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using OpenUrzednik.Benchmarks.Alternatives.JsonDecode;
using OpenUrzednik.Benchmarks.Prepare;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using SharpCompress.Archives.SevenZip;
using SharpCompress.Readers;

namespace OpenUrzednik.Benchmarks.Alternatives.Archive;

/// <summary>Where the archive's solid block is decoded.</summary>
public enum ArchiveSource
{
    /// <summary>SharpCompress's archive API, entry by entry, as the package reads it.</summary>
    SharpCompressArchive,

    /// <summary>SharpCompress's <c>LzmaStream</c> straight over the packed stream (<see cref="SevenZipLayout"/>), without the archive layer.</summary>
    SharpCompressRaw,

    /// <summary>7-Zip's own decoder: <c>7z e -so</c> in a child process, read from its output (a reference line, needs 7-Zip).</summary>
    NativeSevenZip,
}

/// <summary>Where the JSON's SHA-512 (checked against the <c>.sha512sum</c> entry) is computed.</summary>
public enum ArchiveChecksum
{
    /// <summary>On the decoder's reads (the package's <c>HashingReadStream</c>).</summary>
    Inline,

    /// <summary>The JSON extracted to a work file first, then hashed in a pass of its own, then decoded from the file.</summary>
    SeparatePass,

    /// <summary>On a thread of its own, from the pipeline's buffers (needs <see cref="RefreshOptions.Pipelined"/>).</summary>
    Thread,

    /// <summary>Not checked: the lower bound.</summary>
    None,
}

/// <summary>One way from the 7z archive to the binary day file.</summary>
internal sealed record RefreshOptions(
    ArchiveSource Source,
    ArchiveChecksum Checksum,
    bool Pipelined = false,
    int BlockLength = 1 << 20,
    int Depth = 8,
    int DecoderBuffer = 64 * 1024,
    bool Scanner = false,
    bool WriteBehind = false,
    int ArchiveBuffer = 81_920);

/// <summary>
/// Prototypes of the archive path (#464, steps 8 to 10): the 7z's solid block (the JSON, then its <c>.sha512sum</c>, or the other way
/// round) decoded by one of three decoders, the SHA-512 inline, in a separate pass or on its own thread, the decode on the caller's
/// thread or behind a bounded pipeline, into the package's JSON decoder or the scanner prototype, and the day file written directly or
/// behind a bounded write-behind queue. Every path checks the JSON against its <c>.sha512sum</c> (unless <see cref="ArchiveChecksum.None"/>)
/// and writes the same day file.
/// </summary>
internal static class ArchiveRefresh
{
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> RunAsync(string archivePath, string outputPath, DateOnly day, RefreshOptions options,
        string workDirectory)
    {
        if (options.Checksum == ArchiveChecksum.Thread && !options.Pipelined)
            throw new ArgumentException("A checksum on its own thread needs the pipeline.", nameof(options));

        var layout = SevenZipLayout.Read(archivePath);
        var json = FindJsonEntry(layout);
        var jsonStart = json == 0 ? 0 : layout.Entries[0].Length;
        var jsonLength = layout.Entries[json].Length;

        using var source = Open(archivePath, layout, options);
        using var pipeline = CreatePipeline(source.Stream, options);
        using var pipelineStream = pipeline is null ? null : new PipelineReadStream(pipeline, 0);
#pragma warning disable IDISP001 // solid is pipelineStream or source.Stream, which their own using declarations dispose.
        var solid = (Stream?)pipelineStream ?? source.Stream;
#pragma warning restore IDISP001
#pragma warning disable CA2025 // The hash task is awaited (below) before the pipeline, which the using declaration disposes at the method's end, goes away.
        var hashTask = StartHashTask(pipeline, options, jsonStart, jsonLength);
#pragma warning restore CA2025

        byte[]? expected = null;
        byte[]? actual = null;
        OpenUrzednikResult<BinaryDayInfo> result = default;
        for (var i = 0; i < layout.Entries.Count; i++)
        {
#pragma warning disable CA2000 // The using declaration disposes it at the end of each iteration; the analyzer loses it across the switch's using blocks and the early returns.
            using var entry = new LimitedReadStream(solid, layout.Entries[i].Length);
#pragma warning restore CA2000
            if (i != json)
            {
                expected = ReadChecksum(entry);
                continue;
            }

            (result, var entryHash) = options.Checksum switch
            {
                ArchiveChecksum.Inline => await DecodeHashingAsync(entry, outputPath, day, options).ConfigureAwait(false),
                ArchiveChecksum.SeparatePass => await DecodeSeparatePassAsync(entry, outputPath, day, options, workDirectory).ConfigureAwait(false),
                _ => (await DecodeAsync(entry, outputPath, day, options).ConfigureAwait(false), null),
            };
            actual = entryHash ?? actual;
            if (result.IsFailure)
                return result;
            // The decoder stops at the JSON's end; whatever the entry still holds (nothing, for a valid file) is skipped.
            Copy(entry, Stream.Null, 4096);
        }

        source.Finish();
        if (hashTask is not null)
            actual = await hashTask.ConfigureAwait(false);
        return Verdict(options, result, expected, actual, outputPath);
    }

    private static ChunkPipeline? CreatePipeline(Stream source, RefreshOptions options)
        => options.Pipelined ? new ChunkPipeline(source, options.BlockLength, options.Depth, options.Checksum == ArchiveChecksum.Thread ? 2 : 1) : null;

    // The JSON's SHA-512 on a thread of its own, from the pipeline's buffers (only for ArchiveChecksum.Thread).
    private static Task<byte[]>? StartHashTask(ChunkPipeline? pipeline, RefreshOptions options, long jsonStart, long jsonLength)
        => pipeline is not null && options.Checksum == ArchiveChecksum.Thread
            ? Task.Factory.StartNew(() => HashRange(pipeline, 1, jsonStart, jsonLength), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
            : null;

    // The decoder's result, or a checksum mismatch when the JSON's SHA-512 isn't the one in the .sha512sum entry.
    private static OpenUrzednikResult<BinaryDayInfo> Verdict(RefreshOptions options, OpenUrzednikResult<BinaryDayInfo> result, byte[]? expected, byte[]? actual, string outputPath)
    {
        if (options.Checksum == ArchiveChecksum.None)
            return result;
        return expected is not null && actual is not null && actual.AsSpan().SequenceEqual(expected) ? result : ChecksumMismatch(outputPath, expected, actual);
    }

    private static int FindJsonEntry(SevenZipLayout layout)
    {
        var json = -1;
        for (var i = 0; i < layout.Entries.Count; i++)
        {
            if (layout.Entries[i].Name.EndsWith(".json", StringComparison.Ordinal))
                json = i;
        }

        if (json < 0 || layout.Entries.Count != 2)
            throw new InvalidDataException("The archive doesn't hold the day's JSON and its .sha512sum.");
        return json;
    }

    private static OpenUrzednikResult<BinaryDayInfo> ChecksumMismatch(string outputPath, byte[]? expected, byte[]? actual)
    {
        File.Delete(outputPath);
        return new OpenUrzednikResult<BinaryDayInfo>(new WhiteListFlatFileChecksumMismatchError(
            "The flat file's JSON doesn't match the checksum in its .sha512sum entry.", "SHA-512",
            LowerHex.ToString(expected ?? []), LowerHex.ToString(actual ?? [])));
    }

    // The SHA-512 inline on the decoder's reads.
    private static async Task<(OpenUrzednikResult<BinaryDayInfo> Result, byte[]? Hash)> DecodeHashingAsync(
        Stream entry, string outputPath, DateOnly day, RefreshOptions options)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        OpenUrzednikResult<BinaryDayInfo> result;
        using (var hashing = new HashingReadStream(entry, sha))
            result = await DecodeAsync(hashing, outputPath, day, options).ConfigureAwait(false);
        return (result, sha.GetHashAndReset());
    }

    // The JSON extracted to a work file, hashed in a pass of its own, then decoded from the file.
    private static async Task<(OpenUrzednikResult<BinaryDayInfo> Result, byte[]? Hash)> DecodeSeparatePassAsync(
        Stream entry, string outputPath, DateOnly day, RefreshOptions options, string workDirectory)
    {
        var jsonPath = Path.Combine(workDirectory, Path.GetFileName(outputPath) + ".json");
        try
        {
            using (var file = new FileStream(jsonPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
                Copy(entry, file, options.BlockLength);
            var hash = HashFile(jsonPath, options.BlockLength);
            using var input = new FileStream(jsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return (await DecodeAsync(input, outputPath, day, options).ConfigureAwait(false), hash);
        }
        finally
        {
            File.Delete(jsonPath);
        }
    }

    /// <summary>Decodes the solid block and drops the bytes: the decoder alone. Returns the bytes decoded.</summary>
    internal static long DecompressOnly(string archivePath, ArchiveSource sourceKind, int blockLength = 1 << 20)
    {
        var layout = SevenZipLayout.Read(archivePath);
        using var source = Open(archivePath, layout, new RefreshOptions(sourceKind, ArchiveChecksum.None));
        var buffer = new byte[blockLength];
        long total = 0;
        int read;
        while ((read = source.Stream.Read(buffer, 0, buffer.Length)) != 0)
            total += read;
        source.Finish();
        return total;
    }

    /// <summary>As <see cref="DecompressOnly"/>, through <c>ReadAsync</c> (SharpCompress's async decoder path, as the package's decoder reads).</summary>
    internal static async Task<long> DecompressOnlyAsync(string archivePath, ArchiveSource sourceKind, int blockLength = 64 * 1024)
    {
        var layout = SevenZipLayout.Read(archivePath);
        using var source = Open(archivePath, layout, new RefreshOptions(sourceKind, ArchiveChecksum.None));
        var buffer = new byte[blockLength];
        long total = 0;
        int read;
        while ((read = await source.Stream.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false)) != 0)
            total += read;
        source.Finish();
        return total;
    }

    private static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream json, string outputPath, DateOnly day, RefreshOptions options)
    {
        Func<Stream, Stream>? wrap = options.WriteBehind ? static file => new WriteBehindStream(file, 1 << 20, 4) : null;
        if (options.Scanner)
            return ScannerDayDecoder.DecodeAsync(json, outputPath, day, options.DecoderBuffer, HexDecoderKind.Simd, CancellationToken.None, wrap);
        var settings = new DecoderSettings { BufferLength = options.DecoderBuffer, WrapFile = wrap ?? (static file => file) };
        return JsonDayDecoder.DecodeAsync(json, outputPath, day, settings, CancellationToken.None);
    }

    private static byte[]? ReadChecksum(Stream entry)
    {
        using var memory = new MemoryStream();
        Copy(entry, memory, 4096);
        var hash = new byte[Sha512Sum.HashLength];
        return Sha512Sum.TryParse(memory.ToArray(), hash) ? hash : null;
    }

    private static byte[] HashRange(ChunkPipeline pipeline, int consumer, long start, long length)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        long offset = 0;
        var end = start + length;
        while (pipeline.Take(consumer) is { } chunk)
        {
            var from = Math.Max(start, offset);
            var to = Math.Min(end, offset + chunk.Length);
            if (to > from)
                sha.AppendData(chunk.Buffer, (int)(from - offset), (int)(to - from));
            offset += chunk.Length;
            pipeline.Release(chunk);
        }

        return sha.GetHashAndReset();
    }

    private static byte[] HashFile(string path, int bufferLength)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        var buffer = new byte[bufferLength];
        int read;
        while ((read = file.Read(buffer, 0, buffer.Length)) != 0)
            sha.AppendData(buffer, 0, read);
        return sha.GetHashAndReset();
    }

    private static void Copy(Stream from, Stream to, int bufferLength)
    {
        var buffer = new byte[bufferLength];
        int read;
        while ((read = from.Read(buffer, 0, buffer.Length)) != 0)
            to.Write(buffer, 0, read);
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "What it opens goes to the returned SolidSource; each DisposeGuard disposes its object if a step throws first.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "What it opens goes to the returned SolidSource; each DisposeGuard disposes its object if a step throws first.")]
    private static SolidSource Open(string archivePath, SevenZipLayout layout, RefreshOptions options)
    {
        switch (options.Source)
        {
            case ArchiveSource.SharpCompressArchive:
                return SolidSource.FromArchive(archivePath, options.ArchiveBuffer);
            case ArchiveSource.SharpCompressRaw:
                {
                    using var fileGuard = new DisposeGuard<FileStream>(
                        new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, options.ArchiveBuffer, FileOptions.SequentialScan));
                    using var decoderGuard = new DisposeGuard<Stream>(layout.OpenDecoder(fileGuard.Value));
                    var raw = new SolidSource(decoderGuard.Value, fileGuard.Value, null);
                    decoderGuard.Release();
                    fileGuard.Release();
                    return raw;
                }
            default:
                {
                    var sevenZip = SevenZip.Find() ?? throw new NotSupportedException("7-Zip wasn't found (set OUN_BENCH_7Z or put 7z on PATH).");
                    var start = new ProcessStartInfo(sevenZip, "e -so -bd -- \"" + archivePath + "\"")
                    {
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                    };
                    using var processGuard = new DisposeGuard<Process>(Process.Start(start) ?? throw new InvalidOperationException("7-Zip didn't start."));
                    var process = processGuard.Value;
                    process.ErrorDataReceived += static (_, _) => { };
                    process.BeginErrorReadLine();
                    var sevenZipSource = new SolidSource(process.StandardOutput.BaseStream, null, process);
                    processGuard.Release();
                    return sevenZipSource;
                }
        }
    }

    /// <summary>The solid block as one stream, and what has to be closed with it.</summary>
    private sealed class SolidSource(Stream stream, IDisposable? owner, Process? process) : IDisposable
    {
        internal Stream Stream { get; } = stream;

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "What it opens goes to the returned SolidSource; each DisposeGuard disposes its object if a step throws first.")]
        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "What it opens goes to the returned SolidSource; each DisposeGuard disposes its object if a step throws first.")]
        internal static SolidSource FromArchive(string archivePath, int archiveBuffer)
        {
            // Each guard disposes its object if a later step throws; Release hands them all to the SolidSource once it exists.
            var file = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, archiveBuffer);
            using var fileGuard = new DisposeGuard<FileStream>(file);
            var archive = SevenZipArchive.OpenArchive(file, new ReaderOptions { LeaveStreamOpen = true });
            using var archiveGuard = new DisposeGuard<IDisposable>(archive);
            var reader = archive.ExtractAllEntries();
            using var readerGuard = new DisposeGuard<IDisposable>(reader);
            using var entriesGuard = new DisposeGuard<EntriesStream>(new EntriesStream(reader));
            using var ownersGuard = new DisposeGuard<Owners>(new Owners(reader, archive, file));
            var source = new SolidSource(entriesGuard.Value, ownersGuard.Value, null);
            ownersGuard.Release();
            entriesGuard.Release();
            readerGuard.Release();
            archiveGuard.Release();
            fileGuard.Release();
            return source;
        }

        // Waits for 7-Zip's exit and checks its code.
        internal void Finish()
        {
            if (process is null)
                return;
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException("7-Zip failed with exit code " + process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        }

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "SolidSource owns the stream, the owner and the process passed to its constructor.")]
        public void Dispose()
        {
            Stream.Dispose();
            owner?.Dispose();
            if (process is not null)
            {
                if (!process.HasExited)
                    process.Kill();
                process.Dispose();
            }
        }
    }

    private sealed class Owners(params IDisposable[] owners) : IDisposable
    {
        public void Dispose()
        {
            foreach (var owner in owners)
                owner.Dispose();
        }
    }

    /// <summary>SharpCompress's entries one after another, as one stream (the solid block's order).</summary>
    private sealed class EntriesStream(IReader reader) : Stream
    {
        private Stream? _entry;
        private bool _ended;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            while (!_ended)
            {
                if (_entry is null)
                {
                    if (!reader.MoveToNextEntry())
                    {
                        _ended = true;
                        break;
                    }

                    _entry = reader.OpenEntryStream();
                }

                var read = _entry.Read(buffer, offset, count);
                if (read != 0)
                    return read;
                // codeql[cs/dispose-not-called-on-throw] _entry is a field of this stream: when a read or MoveToNextEntry throws, Dispose(bool) disposes the entry still open.
                _entry.Dispose();
                _entry = null;
            }

            return 0;
        }

#if NET
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ReadCoreAsync(buffer, cancellationToken);
#endif

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadCoreAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        // The entries' own ReadAsync (SharpCompress's async decoder), as the package's decoder reaches it.
        private async ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            while (!_ended)
            {
                if (_entry is null)
                {
                    if (!reader.MoveToNextEntry())
                    {
                        _ended = true;
                        break;
                    }

                    _entry = reader.OpenEntryStream();
                }

                var read = await _entry.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read != 0)
                    return read;
#if NET
                // codeql[cs/dispose-not-called-on-throw] _entry is a field of this stream: when a read or MoveToNextEntry throws, Dispose(bool) disposes the entry still open.
                await _entry.DisposeAsync().ConfigureAwait(false);
#else
                // codeql[cs/dispose-not-called-on-throw] _entry is a field of this stream: when a read or MoveToNextEntry throws, Dispose(bool) disposes the entry still open.
                _entry.Dispose();
#endif
                _entry = null;
            }

            return 0;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _entry?.Dispose();
            base.Dispose(disposing);
        }
    }
}
