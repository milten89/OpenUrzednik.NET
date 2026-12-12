using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayHeaderTest
{
    private static byte[] Written(long active = 3, long exempt = 2, int masks = 1, int rounds = 5000)
    {
        var header = new byte[BinaryDayFormat.HeaderLength];
        new BinaryDayHeader(FlatFileSamples.SampleDay, rounds, active, exempt, masks).Write(header);
        return header;
    }

    private static string? Read(byte[] header) => BinaryDayHeader.TryRead(header, out _);

    private static void SetInt32(byte[] header, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(offset), value);

    private static void SetInt64(byte[] header, int offset, long value) => BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(offset), value);
}
