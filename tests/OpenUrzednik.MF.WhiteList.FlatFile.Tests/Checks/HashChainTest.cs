using System.Text;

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
}
