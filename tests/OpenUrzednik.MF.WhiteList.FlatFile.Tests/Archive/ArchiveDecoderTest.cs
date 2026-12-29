using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ArchiveDecoderTest
{
    private static Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(byte[] archive, TempDirectory directory, DecoderSettings? settings = null)
        => DecodeAsync(new MemoryStream(archive), directory, settings);

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The helper owns the archive stream: every caller passes a new one.")]
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(Stream archive, TempDirectory directory, DecoderSettings? settings = null)
    {
        using (archive)
        {
            return await ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day, settings ?? new DecoderSettings(),
                TestContext.Current.CancellationToken);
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
        var validated = await BinaryDayValidator.ValidateAsync(file, ArchiveFixtures.Day, false, TestContext.Current.CancellationToken);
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
