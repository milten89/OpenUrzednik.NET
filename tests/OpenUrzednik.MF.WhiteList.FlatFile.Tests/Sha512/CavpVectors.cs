using System.Globalization;
using System.Text;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512;

/// <summary>
/// NIST's CAVP SHA-512 byte-oriented vectors, a subset (<c>Fixtures/SHA512-CAVP-subset.rsp</c>, provenance in
/// <c>Fixtures/PROVENANCE.md</c>), for the managed SHA-512 (<c>FusedSha512Test</c>) and the multi-buffer one
/// (<c>MultiBufferSha512Test</c>).
/// </summary>
internal static class CavpVectors
{
    /// <summary>The vectors whose message has at most <paramref name="maxBytes"/> bytes: message length in bits, message, digest.</summary>
    internal static Dictionary<int, (byte[] Message, string Digest)> Load(int maxBytes = int.MaxValue)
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
            else if (line.StartsWith("MD = ", StringComparison.Ordinal) && length / 8 <= maxBytes)
                vectors.Add(length, (FromHex(message).Take(length / 8).ToArray(), line.Substring(5)));
        }

        return vectors;
    }

    /// <summary>The bytes of a hex string.</summary>
    internal static byte[] FromHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
        return bytes;
    }
}
