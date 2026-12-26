using System.Globalization;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512;

// The managed SHA-512 of netstandard2.0's hash chain (#477). Every .NET target runs these tests too: there they compare it with .NET's
// SHA-512 and with the .NET chain (IncrementalHash) in the same process.
public sealed partial class FusedSha512Test
{
    // NIST's CAVP SHA-512 byte-oriented vectors, a subset (Fixtures/SHA512-CAVP-subset.rsp, provenance in Fixtures/PROVENANCE.md):
    // message length in bits, message, digest.
    private static readonly Dictionary<int, (byte[] Message, string Digest)> CavpVectors = LoadCavpVectors();

    /// <summary>The message lengths in bits of the CAVP subset.</summary>
    public static TheoryData<int> CavpLengths()
    {
        var data = new TheoryData<int>();
        foreach (var length in CavpVectors.Keys.OrderBy(length => length))
            data.Add(length);
        return data;
    }

    private static byte[] Compute(byte[] message, int rounds)
    {
        var digest = new byte[WhiteListFlatFileHash.Size];
        FusedSha512.Compute(message, rounds, digest);
        return digest;
    }

    // Bytes that differ from position to position (and from the 0x80 padding byte), so a byte hashed twice or left out changes the digest.
    private static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
            bytes[i] = (byte)((i * 31) + 7);
        return bytes;
    }

    private static byte[] FromHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
        return bytes;
    }

    private static Dictionary<int, (byte[] Message, string Digest)> LoadCavpVectors()
    {
        var text = Encoding.ASCII.GetString(ArchiveFixtures.Bytes("SHA512-CAVP-subset.rsp"));
        var vectors = new Dictionary<int, (byte[], string)>();
        var length = -1;
        var message = string.Empty;
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("Len = ", StringComparison.Ordinal))
                length = int.Parse(line.Split(' ')[2], CultureInfo.InvariantCulture);
            else if (line.StartsWith("Msg = ", StringComparison.Ordinal))
                message = line.Substring(6);
            else if (line.StartsWith("MD = ", StringComparison.Ordinal))
                vectors.Add(length, (FromHex(message).Take(length / 8).ToArray(), line.Substring(5)));
        }

        return vectors;
    }
}
