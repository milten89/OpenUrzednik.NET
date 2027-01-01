using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using SharpCompress.Archives;
using SharpCompress.Readers;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// The pipelined pass over the solid block (#487, <see cref="WhiteListFlatFileDecodeMethod.Pipelined"/>): the same bytes in the same
/// order as the single stream, with the work split over threads.
/// </summary>
/// <remarks>
/// <para>
/// A producer thread of its own (<see cref="TaskCreationOptions.LongRunning"/>) owns SharpCompress's reader: it reads the entries in
/// archive order, reads the <c>.sha512sum</c> itself, and cuts the JSON into blocks (<see cref="ChunkPipeline"/>). The calling flow is
/// the consumer: the JSON decoder reads the blocks through a <see cref="PipelineReadStream"/>, which adds each block to the JSON's
/// SHA-512 as it is taken, and writes the day file. A second consumer thread for the SHA-512 measured 1.4 % faster on both builds
/// (#487, docs/benchmarks/2026-12-28-pipelined-refresh), under the 2 % a thread of its own had to gain, so there is none.
/// </para>
/// <para>
/// Each archive gets the result the single stream gives it, with one exception: what the producer throws from SharpCompress or the
/// archive stream (<see cref="ArchiveReadException"/>, <see cref="IOException"/>) is thrown, the same instance, where the decoder reads
/// the end of the JSON, so an error in the JSON before that point wins, as it does when one flow decodes; the failure of an entry after
/// the JSON is returned once the JSON decoded. The exception: the producer reads 1 MiB at a time and the single stream's decoder 256 KiB,
/// and SharpCompress loses the bytes of a read that fails, so for damaged compressed data the bytes before the damage reach the decoder
/// at different places, and a JSON error among them can come first (a serialization error either way).
/// </para>
/// <para>
/// Whatever ends the pass (a result, an exception, the caller's cancellation), the pipeline is stopped and the producer thread has
/// ended before the method returns, so no thread runs on and the day file is deleted after the last write.
/// </para>
/// </remarks>
internal static partial class ArchiveDecoder
{
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeEntriesPipelinedAsync(IArchive sevenZip, string checksumKey, string outputPath,
        DateOnly expectedDate, DecoderSettings settings, ArchivePipelineSettings pipelineSettings, CancellationToken cancellationToken)
    {
        // A caller that cancelled already gets its cancellation without a thread started for nothing.
        cancellationToken.ThrowIfCancellationRequested();
        using var pipeline = new ChunkPipeline(pipelineSettings.BlockLength, pipelineSettings.Depth, cancellationToken);
        // Stryker disable once Statement : equivalent, IncrementalHash holds no file or lock; disposing it only frees its hash state early
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var state = new PipelineState(checksumKey, outputPath, expectedDate, settings);

        // A thread of its own: it waits for the consumer, which a pool thread shouldn't. Its end runs no continuation inline, so the
        // awaits on it below go on on the pool and the thread ends with the producer, not running the caller's code.
        var producer = Task.Factory.StartNew(() => Produce(sevenZip, pipeline, state), CancellationToken.None,
            TaskCreationOptions.LongRunning | TaskCreationOptions.RunContinuationsAsynchronously, TaskScheduler.Default);

        pipelineSettings.Started?.Invoke(producer);

        OpenUrzednikResult<BinaryDayInfo> result;
        try
        {
            result = await ConsumeAsync(pipeline, producer, sha, state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Wait for the producer without throwing: an exception in flight stays the one the caller gets (the producer's own
            // exception reaches the caller below, or is the one that was thrown).
            pipeline.Stop();
            await WaitAsync(Task.WhenAny(producer));

            // As in the single stream: a day decoded before its checksum failed, the archive broke or the caller cancelled isn't kept.
            if (state.Info is not null && !state.Kept)
                DeleteOutput(outputPath);
        }

        // The result is final; this surfaces an exception of the producer thread that nothing else reported (its own bug), as the single
        // stream would have thrown it.
        await WaitAsync(producer);
        return result;
    }

    // Every wait of the pass for the producer goes through here, so one test (the producer held in a read when the pass ends) shows that
    // none of them resumes on the caller's context: the producer's end isn't something a test can hold back at the other two waits.
    private static ConfiguredTaskAwaitable WaitAsync(Task producer) => producer.ConfigureAwait(false);

    // The calling flow's part: the JSON through the decoder, then the checks of what the producer found after it.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ConsumeAsync(ChunkPipeline pipeline, Task producer, IncrementalHash sha,
        PipelineState state, CancellationToken cancellationToken)
    {
        using var json = new PipelineReadStream(pipeline, sha);

        // A .sha512sum before the JSON that holds no checksum ends the pipeline before the JSON starts, as the single stream spares
        // decoding it; a producer that failed before the JSON throws here.
        var begun = json.TryBegin();
        if (begun)
        {
            var decoded = await JsonDayDecoder.DecodeAsync(json, state.OutputPath, state.ExpectedDate, state.Settings, cancellationToken).ConfigureAwait(false);
            if (decoded.IsFailure)
                return decoded;
            state.Info = decoded.Value;
        }

        // The producer goes on to the entry after the JSON, if it comes after it.
        await WaitAsync(producer);
        cancellationToken.ThrowIfCancellationRequested();
        pipeline.ThrowIfFailed();
        var failure = state.Failure;
        if (failure.HasValue)
            return failure.GetValueOrDefault();

        // The entries were checked: the producer went through both, so the checksum was read and the JSON decoded.
        var actual = sha.GetHashAndReset();
        var expected = state.Expected!;
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            return new(new WhiteListFlatFileChecksumMismatchError("The flat file's JSON doesn't match the checksum in its .sha512sum entry.",
                "SHA-512", Convert.ToHexStringLower(expected), Convert.ToHexStringLower(actual)));
        }

        state.Kept = true;
        return new OpenUrzednikResult<BinaryDayInfo>(state.Info!);
    }

    // The producer thread: the entries in archive order, the JSON as blocks and the .sha512sum into the state. Everything it throws
    // from SharpCompress or the archive stream goes to the consumer through the pipeline, an OperationCanceledException of the archive
    // stream's own included; the caller's cancellation and the stop of a pass that is over end it quietly, and the thread ends the
    // pipeline whatever else it throws (its own bug: the task's exception).
    private static void Produce(IArchive sevenZip, ChunkPipeline pipeline, PipelineState state)
    {
        try
        {
            using var reader = SharpCompressCalls.Call(sevenZip, static archive => archive.ExtractAllEntries());
            while (state.Failure is null && SharpCompressCalls.Call(reader, static entries => entries.MoveToNextEntry()))
                ReadEntry(reader, pipeline, state);
        }
        catch (ArchiveReadException exception)
        {
            pipeline.Fail(exception);
        }
        catch (IOException exception)
        {
            pipeline.Fail(exception);
        }
        catch (OperationCanceledException exception) when (!pipeline.IsStopped)
        {
            // Neither the caller nor the end of the pass: the archive stream's own, which the single stream lets through too.
            pipeline.Fail(exception);
        }
        catch (OperationCanceledException)
        {
            // The caller cancelled or the pass ended before the producer did: whoever did that returns or throws. Complete, below,
            // then ends the blocks cut short, so the consumer throws the cancellation instead of reading a cut JSON as its end.
        }
        finally
        {
            pipeline.Complete();
        }
    }

    // Reads the reader's current entry: the checksum into the state, the JSON into the pipeline's blocks.
    private static void ReadEntry(IReader reader, ChunkPipeline pipeline, PipelineState state)
    {
        using var entry = SharpCompressCalls.Call(reader, static entries => entries.OpenEntryStream());
        var finished = false;
        try
        {
            if (reader.Entry.Key == state.ChecksumKey)
            {
                // A valid checksum is read to its end, so the reader may go on; an invalid one ends the pass, as in the single stream.
                var expected = new byte[Sha512Sum.HashLength];
                var invalid = ReadChecksum(entry, expected);
                if (invalid is not null)
                    state.Failure = new(invalid);
                else
                    state.Expected = expected;
            }
            else
            {
                PublishBlocks(entry, pipeline);
            }

            // Only when the entry passed: ReadChecksum stops one byte past the limit, so an over-long .sha512sum is left before its end,
            // and a failed checksum cancels the reader below. (A reader cancelled after a passing entry would throw at the next one.)
            finished = state.Failure is null;
        }
        finally
        {
            // An entry left before its end (a failed checksum, the pass is over, the caller cancelled): SharpCompress's
            // EntryStream.Dispose (0.50.12 and 0.51.0), next, would decompress the rest of it, ignoring the token, unless the reader
            // is cancelled. No entry is read after it.
            if (!finished)
                reader.Cancel();
        }
    }

    // The entry as blocks, the first one even when the entry is empty (it tells the consumer that the JSON has begun); a short block
    // is the end.
    private static void PublishBlocks(Stream entry, ChunkPipeline pipeline)
    {
        int length;
        int capacity;
        do
        {
            var block = pipeline.Rent();
            capacity = block.Buffer.Length;
            length = FillBlock(entry, block.Buffer);
            pipeline.Publish(block, length);
        }
        while (length == capacity);

        pipeline.Complete();
    }

    // Reads until the buffer is full or the entry ends. Internal for the tests, which read it from an entry that returns a few bytes at
    // a time: SharpCompress's own entry always fills what it is asked.
    internal static int FillBlock(Stream entry, byte[] buffer)
    {
        var length = 0;
        int read;
        do
        {
            read = SharpCompressCalls.Call((entry, buffer, length), static state => state.entry.Read(state.buffer, state.length, state.buffer.Length - state.length));
            length += read;
        }
        while (read != 0 && length < buffer.Length);
        return length;
    }

    // What the pass is given, and what the producer finds and the calling flow reads once the producer's task has ended: the checksum
    // entry's key, then the checksum or the failure of its entry, and the decoded day. Kept: the decode succeeded, so the day file stays.
    private sealed class PipelineState(string checksumKey, string outputPath, DateOnly expectedDate, DecoderSettings settings)
    {
        internal string ChecksumKey { get; } = checksumKey;

        internal string OutputPath { get; } = outputPath;

        internal DateOnly ExpectedDate { get; } = expectedDate;

        internal DecoderSettings Settings { get; } = settings;

        internal byte[]? Expected { get; set; }

        internal OpenUrzednikResult<BinaryDayInfo>? Failure { get; set; }

        internal BinaryDayInfo? Info { get; set; }

        internal bool Kept { get; set; }
    }
}
