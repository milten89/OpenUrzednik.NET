using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    // The first byte of each of the eight fields, and the last byte of the hash.
    public static TheoryData<int> FieldBytes() => [0, 8, 16, 24, 32, 40, 48, 56, 63];

    private static WhiteListFlatFileHash Create(params (int Index, byte Value)[] bytes) => WhiteListFlatFileHash.FromBytes(HashOf(bytes));
}
