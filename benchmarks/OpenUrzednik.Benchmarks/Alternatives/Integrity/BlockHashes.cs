using System.Buffers.Binary;
using System.IO.Hashing;
#if NET
using System.Numerics;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.Integrity;

/// <summary>The checksum of one block of a day file (#505).</summary>
public enum BlockHash
{
    /// <summary>XXH3, 64 bits (<c>System.IO.Hashing</c>'s <see cref="XxHash3"/>): 8 bytes per block.</summary>
    XxHash3,

    /// <summary>CRC-32 with the IEEE 802.3 polynomial (<c>System.IO.Hashing</c>'s <see cref="System.IO.Hashing.Crc32"/>): 4 bytes per block.</summary>
    Crc32,

    /// <summary>
    /// CRC-32C (Castagnoli) through <c>BitOperations.Crc32C</c>, the CPU's CRC32 instruction where it has one (.NET only), 4 bytes per
    /// block. <c>System.IO.Hashing</c> 11.0 has it too (<c>Crc32ParameterSet.Crc32C</c>, on every target): #506 measures that in
    /// <see cref="BlockHashAlternatives.Crc32CLibrary"/>.
    /// </summary>
    Crc32C,
}

/// <summary>The block checksums (#505) over a span, as the table stores them: little-endian, 4 or 8 bytes.</summary>
internal static class BlockHashes
{
    /// <summary>The bytes one table entry takes.</summary>
    internal static int EntrySize(BlockHash hash) => hash == BlockHash.XxHash3 ? sizeof(ulong) : sizeof(uint);

    /// <summary>Whether this runtime has the checksum (CRC-32C needs .NET's <c>BitOperations.Crc32C</c>).</summary>
    internal static bool IsSupported(BlockHash hash)
    {
#if NET
        return true;
#else
        return hash != BlockHash.Crc32C;
#endif
    }

    /// <summary>The checksum of <paramref name="block"/>, widened to <see cref="ulong"/>.</summary>
    internal static ulong Compute(BlockHash hash, ReadOnlySpan<byte> block) => hash switch
    {
        BlockHash.XxHash3 => XxHash3.HashToUInt64(block),
        BlockHash.Crc32 => System.IO.Hashing.Crc32.HashToUInt32(block),
        _ => Crc32C(block),
    };

    /// <summary>Reads table entry <paramref name="index"/> from <paramref name="table"/>.</summary>
    internal static ulong Read(BlockHash hash, ReadOnlySpan<byte> table, long index)
    {
        var size = EntrySize(hash);
        var entry = table.Slice(checked((int)(index * size)), size);
        return size == sizeof(ulong) ? BinaryPrimitives.ReadUInt64LittleEndian(entry) : BinaryPrimitives.ReadUInt32LittleEndian(entry);
    }

    /// <summary>Writes table entry <paramref name="index"/> into <paramref name="table"/>.</summary>
    internal static void Write(BlockHash hash, Span<byte> table, long index, ulong value)
    {
        var size = EntrySize(hash);
        var entry = table.Slice(checked((int)(index * size)), size);
        if (size == sizeof(ulong))
            BinaryPrimitives.WriteUInt64LittleEndian(entry, value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(entry, (uint)value);
    }

    /// <summary>The short name used in file names and the benchmarks' output.</summary>
    internal static string Name(BlockHash hash) => hash switch
    {
        BlockHash.XxHash3 => "xxh3",
        BlockHash.Crc32 => "crc32",
        _ => "crc32c",
    };

    /// <summary>
    /// CRC-32C (initial value and final XOR 0xFFFFFFFF, reflected, as iSCSI and ext4 use it), 8 bytes per CRC32 instruction, one chain
    /// (no interleaving): what a library would write on .NET without <c>System.IO.Hashing</c> 11.
    /// </summary>
    internal static uint Crc32C(ReadOnlySpan<byte> data)
    {
#if NET
        var crc = uint.MaxValue;
        var words = data.Length / sizeof(ulong);
        for (var i = 0; i < words; i++)
            crc = BitOperations.Crc32C(crc, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(i * sizeof(ulong))));
        for (var i = words * sizeof(ulong); i < data.Length; i++)
            crc = BitOperations.Crc32C(crc, data[i]);
        return ~crc;
#else
        _ = data;
        throw new NotSupportedException("CRC-32C needs .NET (BitOperations.Crc32C).");
#endif
    }
}

/// <summary>
/// Builds a block table from a day file's bytes as they stream by (#505): one checksum per <c>blockSize</c> bytes from the first byte
/// it is given, the last block shorter. The import feeds it the same chunks its validating read hashes, so the table costs no extra
/// read.
/// </summary>
internal sealed class BlockTableBuilder
{
    private readonly BlockHash _hash;
    private readonly int _blockSize;
    private readonly byte[] _carry;
    private readonly byte[] _table;
    private int _carried;
    private long _blocks;

    internal BlockTableBuilder(BlockHash hash, int blockSize, long length)
    {
        _hash = hash;
        _blockSize = blockSize;
        _carry = new byte[blockSize];
        BlockCount = (length + blockSize - 1) / blockSize;
        _table = new byte[checked((int)(BlockCount * BlockHashes.EntrySize(hash)))];
    }

    /// <summary>The number of blocks the table holds once every byte arrived.</summary>
    internal long BlockCount { get; }

    /// <summary>Adds the next bytes.</summary>
    internal void Append(ReadOnlySpan<byte> bytes)
    {
        if (_carried != 0)
        {
            var take = Math.Min(_blockSize - _carried, bytes.Length);
            bytes.Slice(0, take).CopyTo(_carry.AsSpan(_carried));
            _carried += take;
            bytes = bytes.Slice(take);
            if (_carried < _blockSize)
                return;
            Add(_carry);
            _carried = 0;
        }

        while (bytes.Length >= _blockSize)
        {
            Add(bytes.Slice(0, _blockSize));
            bytes = bytes.Slice(_blockSize);
        }

        bytes.CopyTo(_carry);
        _carried = bytes.Length;
    }

    /// <summary>Hashes the short last block and returns the table.</summary>
    internal byte[] Finish()
    {
        if (_carried != 0)
        {
            Add(_carry.AsSpan(0, _carried));
            _carried = 0;
        }

        if (_blocks != BlockCount)
            throw new InvalidOperationException(FormattableString.Invariant($"The table got {_blocks} blocks, not {BlockCount}."));
        return _table;
    }

    private void Add(ReadOnlySpan<byte> block) => BlockHashes.Write(_hash, _table, _blocks++, BlockHashes.Compute(_hash, block));
}
