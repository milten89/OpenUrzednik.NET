using Bogus;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Reader;

public sealed partial class WhiteListFlatFileHashReaderTest
{
    // Bytes before and after the list, as in a day file, so a reader that ignored the offset or ran past the list would return them.
    private const int Offset = 100;

    private static (byte[][] Hashes, byte[] File) List(Faker faker, int count)
    {
        var hashes = SortedHashes(faker, count);
        var file = new byte[Offset + (count * 64) + 64];
        file.AsSpan().Fill(0xEE);
        for (var i = 0; i < count; i++)
            hashes[i].CopyTo(file, Offset + (i * 64));
        return (hashes, file);
    }

    // A reader over a TrickleStream; bufferLength is the reader's own read-ahead buffer.
    private static WhiteListFlatFileHashReader Reader(TrickleStream stream, int count, long startIndex = 0, int bufferLength = 128)
        => new(() => stream, Offset, count, startIndex, bufferLength);
}
