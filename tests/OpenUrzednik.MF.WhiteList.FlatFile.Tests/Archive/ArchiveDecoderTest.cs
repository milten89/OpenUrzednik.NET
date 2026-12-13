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
        var validated = await BinaryDayValidator.ValidateAsync(file, ArchiveFixtures.Day, TestContext.Current.CancellationToken);
        validated.IsSuccess.ShouldBeTrue(validated.IsSuccess ? "" : validated.Errors[0].Message);
    }

    // Cancels the token on the first synchronous read, SharpCompress's: the start header is read asynchronously before it.
    private sealed class CancellingStream(byte[] bytes, CancellationTokenSource source) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            source.Cancel();
            return base.Read(buffer, offset, count);
        }

#if NET
        public override int Read(Span<byte> buffer)
        {
            source.Cancel();
            return base.Read(buffer);
        }
#endif
    }
}
