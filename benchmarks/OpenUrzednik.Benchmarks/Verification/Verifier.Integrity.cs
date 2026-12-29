using System.IO.Hashing;

using OpenUrzednik.Benchmarks.Alternatives.Integrity;

namespace OpenUrzednik.Benchmarks.Verification;

/// <summary>
/// <c>verify</c>'s check of #505's block checksums (<c>Alternatives/Integrity</c>): the known answers, and a streamed table against one
/// built block by block. The integrity prototypes (a table in the file, a sidecar, two levels, full blocks) were removed after #506
/// put the table in the format; #505's report holds their numbers.
/// </summary>
internal sealed partial class Verifier
{
    private static readonly int[] BlockSizes = [4096, 16384, 65536];

    private static string CheckBlockHashes()
    {
        var check = "123456789"u8;
        Expect(BlockHashes.Compute(BlockHash.Crc32, check) == 0xCBF43926, "CRC-32 of 123456789 isn't CBF43926");
        if (BlockHashes.IsSupported(BlockHash.Crc32C))
            Expect(BlockHashes.Compute(BlockHash.Crc32C, check) == 0xE3069283, "CRC-32C of 123456789 isn't E3069283");
        Expect(Crc32.HashToUInt32(Crc32ParameterSet.Crc32C, check) == 0xE3069283,
            "System.IO.Hashing's CRC-32C of 123456789 isn't E3069283");
        Expect(BlockHashes.Compute(BlockHash.XxHash3, check) == XxHash3.HashToUInt64(check), "XXH3 differs from System.IO.Hashing's");

        // 1 MiB and 1,000 bytes of pseudo-random data, streamed in chunks of uneven sizes, against each block hashed alone.
        var random = new Random(505);
        var bytes = new byte[(1 << 20) + 1000];
        random.NextBytes(bytes);
        foreach (var hash in Enum.GetValues<BlockHash>().Where(BlockHashes.IsSupported))
        {
            foreach (var blockSize in BlockSizes)
            {
                var builder = new Alternatives.Integrity.BlockTableBuilder(hash, blockSize, bytes.Length);
                var offset = 0;
                var chunk = 1;
                while (offset < bytes.Length)
                {
                    var length = Math.Min(chunk, bytes.Length - offset);
                    builder.Append(bytes.AsSpan(offset, length));
                    offset += length;
                    chunk = (chunk * 7) + 3;
                }

                var table = builder.Finish();
                for (var block = 0L; block < builder.BlockCount; block++)
                {
                    var start = (int)(block * blockSize);
                    var expected = BlockHashes.Compute(hash, bytes.AsSpan(start, Math.Min(blockSize, bytes.Length - start)));
                    Expect(BlockHashes.Read(hash, table, block) == expected, FormattableString.Invariant($"{hash} {blockSize}: block {block} differs"));
                }
            }
        }

        return "CRC-32, CRC-32C" + (BlockHashes.IsSupported(BlockHash.Crc32C) ? "" : " (skipped)") + ", XXH3";
    }
}
