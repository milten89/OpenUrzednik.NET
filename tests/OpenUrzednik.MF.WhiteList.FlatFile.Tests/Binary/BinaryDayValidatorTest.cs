using System.Buffers.Binary;
using System.Security.Cryptography;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayValidatorTest
{
    // A valid file of the given lists and masks, as bytes.
    private static async Task<byte[]> FileAsync(byte[][] active, byte[][] exempt, params string[] masks)
    {
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        await DecodeAsync(MinistryJson(active, exempt, masks: Masks(masks)), path);
        return await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
    }

    private static async Task<byte[]> FileAsync(Faker faker, int active = 5, int exempt = 3)
        => await FileAsync(SortedHashes(faker, active), SortedHashes(faker, exempt), Mask, "XX10202525YYYYYYYYYYYYYYYY");

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateAsync(byte[] file, DateOnly? expected = null)
    {
        using var stream = new MemoryStream(file);
        return await BinaryDayValidator.ValidateAsync(stream, expected ?? SampleDay, TestContext.Current.CancellationToken);
    }

    // A file changed after it was written gets a new SHA-256, so the check after the checksum sees the change.
    private static void RewriteChecksum(byte[] file)
    {
        var data = new byte[file.Length - BinaryDayFormat.HeaderLength + BinaryDayFormat.ChecksumOffset];
        Array.Copy(file, BinaryDayFormat.HeaderLength, data, 0, file.Length - BinaryDayFormat.HeaderLength);
        Array.Copy(file, 0, data, file.Length - BinaryDayFormat.HeaderLength, BinaryDayFormat.ChecksumOffset);
        SHA256.HashData(data).CopyTo(file, BinaryDayFormat.ChecksumOffset);
    }

    private static long ReadInt64(byte[] file, int offset) => BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(offset));
}
