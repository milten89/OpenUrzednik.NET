using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ArchiveDecoderTest
{
    // The pipelined paths the helpers run besides the single stream: small blocks and a shallow pool, so the pipeline hands over many
    // blocks, with the SHA-512 inline and on a thread of its own (#487).
    internal static readonly ArchivePipelineSettings[] SmallPipelines =
    [
        new() { BlockLength = 64, Depth = 2, Sha512 = Sha512Placement.Inline },
        new() { BlockLength = 64, Depth = 2, Sha512 = Sha512Placement.Thread },
    ];

    // The same placements with the production block size and depth: a block holds the whole test JSON.
    internal static readonly ArchivePipelineSettings[] DefaultPipelines =
    [
        new() { Sha512 = Sha512Placement.Inline },
        new() { Sha512 = Sha512Placement.Thread },
    ];

    // The single stream (null) and the pipelined paths.
    private static readonly ArchivePipelineSettings?[] AllPaths = [null, .. SmallPipelines];

    private static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(byte[] archive, TempDirectory directory, DecoderSettings? settings = null,
        ArchivePipelineSettings[]? pipelines = null)
        => DecodeAsync(new MemoryStream(archive), directory, settings, pipelines);

    // Decodes the archive on the single stream into `directory` and on each of the pipelined paths into a directory of its own, and
    // checks that they all end the same way: the same day file, byte for byte, or the same errors, and the same files left. Returns the
    // single stream's result, which the test checks against its expectation.
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The helper owns the archive stream: every caller passes a new one.")]
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream archive, TempDirectory directory, DecoderSettings? settings = null,
        ArchivePipelineSettings[]? pipelines = null)
    {
        using (archive)
        {
            var single = await DecodeOneAsync(archive, directory, pipeline: null, settings);
            foreach (var pipeline in pipelines ?? SmallPipelines)
            {
                using var other = new TempDirectory();
                var result = await DecodeOneAsync(archive, other, pipeline, settings);
                await ShouldMatchAsync(single, directory, result, other, Invariant($"{pipeline.Sha512}, {pipeline.BlockLength}-byte blocks"));
            }

            return single;
        }
    }

    private static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeOneAsync(Stream archive, TempDirectory directory, ArchivePipelineSettings? pipeline,
        DecoderSettings? settings = null)
        => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day, settings ?? new DecoderSettings(), pipeline,
            TestContext.Current.CancellationToken);

    // The pipelined decode ended as the single stream's did: both succeeded with the same day file, or both failed with the same errors
    // (type, message, details, the exception SharpCompress threw), and each left the same files.
    private static async Task ShouldMatchAsync(OpenUrzednikResult<BinaryDayInfo> expected, TempDirectory expectedDirectory,
        OpenUrzednikResult<BinaryDayInfo> actual, TempDirectory actualDirectory, string path)
    {
        actual.IsSuccess.ShouldBe(expected.IsSuccess, path);
        actualDirectory.Files().Select(Path.GetFileName).ShouldBe(expectedDirectory.Files().Select(Path.GetFileName), path);
        if (expected.IsSuccess)
        {
            actual.Value.Date.ShouldBe(expected.Value.Date, path);
            actual.Value.TransformationCount.ShouldBe(expected.Value.TransformationCount, path);
            actual.Value.ActiveCount.ShouldBe(expected.Value.ActiveCount, path);
            actual.Value.ExemptCount.ShouldBe(expected.Value.ExemptCount, path);
            actual.Value.Masks.ShouldBe(expected.Value.Masks, path);
            (await File.ReadAllBytesAsync(actualDirectory.File("day.bin"), TestContext.Current.CancellationToken))
                .ShouldBe(await File.ReadAllBytesAsync(expectedDirectory.File("day.bin"), TestContext.Current.CancellationToken), path);
            return;
        }

        actual.Errors.Count.ShouldBe(expected.Errors.Count, path);
        for (var index = 0; index < expected.Errors.Count; index++)
        {
            var (want, got) = (expected.Errors[index], actual.Errors[index]);
            got.GetType().ShouldBe(want.GetType(), path);
            got.Message.ShouldBe(want.Message, path);
            got.Code.ShouldBe(want.Code, path);
            got.Metadata.Select(pair => pair.Key + "=" + pair.Value).ShouldBe(want.Metadata.Select(pair => pair.Key + "=" + pair.Value), path);
            var (wantInner, gotInner) = ((want as SerializationError)?.Exception, (got as SerializationError)?.Exception);
            gotInner?.GetType().ShouldBe(wantInner?.GetType(), path);
            gotInner?.Message.ShouldBe(wantInner?.Message, path);
            (gotInner is null).ShouldBe(wantInner is null, path);
        }
    }

    // The decode failed with the given error type and left nothing in the work directory.
    private static TError ShouldFailWith<TError>(OpenUrzednikResult<BinaryDayInfo> result, TempDirectory directory)
        where TError : OpenUrzednikError
    {
        result.IsFailure.ShouldBeTrue();
        directory.Files().ShouldBeEmpty();
        return result.Errors.ShouldHaveSingleItem().ShouldBeOfType<TError>();
    }

    private static SerializationError ShouldFailToRead(OpenUrzednikResult<BinaryDayInfo> result, TempDirectory directory, string message)
    {
        var error = ShouldFailWith<SerializationError>(result, directory);
        error.Message.ShouldBe(message);
        return error;
    }

    // The decode succeeded with the ministry's test data, and the validator accepts the file.
    private static async Task ShouldDecodeTheTestDayAsync(OpenUrzednikResult<BinaryDayInfo> result, TempDirectory directory)
    {
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        result.Value.Date.ShouldBe(ArchiveFixtures.Day);
        result.Value.TransformationCount.ShouldBe(5000);
        result.Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        result.Value.ExemptCount.ShouldBe(ArchiveFixtures.ExemptCount);
        result.Value.Masks.ShouldBe([ArchiveFixtures.Mask]);
        directory.Files().ShouldBe([directory.File("day.bin")]);
        using var file = File.OpenRead(directory.File("day.bin"));
        var validated = await BinaryDayValidator.ValidateAsync(file, ArchiveFixtures.Day, TestContext.Current.CancellationToken);
        validated.IsSuccess.ShouldBeTrue(validated.IsSuccess ? "" : validated.Errors[0].Message);
    }

    // The archive, counting the bytes SharpCompress reads (its reads are synchronous; the start header is read asynchronously before
    // them); optionally it cancels the token once that count reaches cancelAt.
    private sealed class CountingStream(byte[] bytes, CancellationTokenSource? source = null, long cancelAt = long.MaxValue) : MemoryStream(bytes)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count) => Count(base.Read(buffer, offset, count));

#if NET
        public override int Read(Span<byte> buffer) => Count(base.Read(buffer));
#endif

        private int Count(int read)
        {
            BytesRead += read;
            if (BytesRead >= cancelAt)
                source?.Cancel();
            return read;
        }
    }

    // A day file's stream that cancels the token when the writer disposes it, after the JSON was decoded.
    private sealed class CancelOnDisposeStream(Stream inner, CancellationTokenSource source) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The wrapper owns the stream passed to its constructor.")]
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                source.Cancel();
            }

            base.Dispose(disposing);
        }
    }
}
