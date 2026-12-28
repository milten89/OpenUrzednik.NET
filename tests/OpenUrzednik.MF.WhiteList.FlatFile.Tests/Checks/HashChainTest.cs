using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

// Known answers of the hash chain (ADR-0027): the plain reference of StoreDays and the ministry's test pairs against its test day.
public sealed partial class HashChainTest
{
    private static byte[] Bytes(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        return bytes;
    }

    private static byte[] Ascii(string message) => Encoding.ASCII.GetBytes(message);

    // `count` messages of a pair's length, joined: bytes that differ from position to position and from message to message, so a
    // thread that hashes another run's messages, or writes another run's hashes, gives other hashes.
    private static byte[] PairMessages(int count)
    {
        var length = ChainInput.PairMessageLength;
        var bytes = new byte[count * length];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)((i * 31) + (i / length * 17) + 7);
        return bytes;
    }
}
