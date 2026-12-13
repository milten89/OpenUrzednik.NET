using System.Text;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class Sha512SumTest
{
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
}
