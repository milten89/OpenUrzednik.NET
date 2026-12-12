using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

public sealed partial class JsonDayDecoderTest
{
    // Small enough that hashes straddle the buffer's end, large enough for one hash token (130 bytes with its quotes).
    private const int SmallBuffer = 200;

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(string json, TempDirectory directory, int bufferLength = SmallBuffer,
        long maxLength = long.MaxValue, long maxListCount = FlatFileLimits.MaxListCount, int chunk = int.MaxValue)
    {
        using var stream = new TrickleStream(System.Text.Encoding.UTF8.GetBytes(json), chunk);
        var settings = new DecoderSettings { BufferLength = bufferLength, MaxLength = maxLength, MaxListCount = maxListCount };
        return await JsonDayDecoder.DecodeAsync(stream, directory.File("day.bin"), SampleDay, settings, TestContext.Current.CancellationToken);
    }

    // The decode failed with a SerializationError and left nothing in the work directory.
    private static void ShouldFailToParse(OpenUrzednikResult<BinaryDayInfo> result, TempDirectory directory)
    {
        result.IsFailure.ShouldBeTrue();
        result.Errors.Single().ShouldBeOfType<SerializationError>();
        directory.Files().ShouldBeEmpty();
    }

    // Validates the written file and reads both lists back.
    private static async Task<(BinaryDayInfo Info, List<byte[]> Active, List<byte[]> Exempt)> ReadBackAsync(TempDirectory directory)
    {
        BinaryDayInfo info;
        using (var file = File.OpenRead(directory.File("day.bin")))
        {
            var validated = await BinaryDayValidator.ValidateAsync(file, SampleDay, TestContext.Current.CancellationToken);
            validated.IsSuccess.ShouldBeTrue(validated.IsSuccess ? "" : validated.Errors[0].Message);
            info = validated.Value;
        }

        using var day = new WhiteListFlatFileDay(directory.File("day.bin"), info);
        using var active = day.OpenActive();
        using var exempt = day.OpenExempt();
        return (info, await ReadAllAsync(active, 333), await ReadAllAsync(exempt, 333));
    }
}
