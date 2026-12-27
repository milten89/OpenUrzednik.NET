using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Builds a block table from a day file's bytes as they stream by, from the active list's first byte on: one
/// <see cref="BlockTable.Hash"/> per <see cref="BinaryDayFormat.BlockSize"/> bytes, whatever the length of each chunk. The writer feeds
/// it the bytes it writes and the validator the bytes it reads, so the table costs no read of its own (#506).
/// </summary>
/// <param name="capacity">The number of blocks expected, or 0 when it isn't known yet.</param>
internal sealed class BlockTableBuilder(int capacity)
{
    private readonly byte[] _carry = new byte[BinaryDayFormat.BlockSize];
    private readonly List<ulong> _hashes = new(capacity);
    private int _carried;

    /// <summary>The number of whole blocks hashed so far.</summary>
    internal int Count => _hashes.Count;

    /// <summary>The checksum of block <paramref name="block"/>.</summary>
    internal ulong this[int block] => _hashes[block];

    /// <summary>Adds the next bytes; a block that they don't complete waits for the next call.</summary>
    internal void Append(ReadOnlySpan<byte> bytes)
    {
        if (_carried != 0)
        {
            var take = Math.Min(BinaryDayFormat.BlockSize - _carried, bytes.Length);
            bytes.Slice(0, take).CopyTo(_carry.AsSpan(_carried));
            _carried += take;
            bytes = bytes.Slice(take);
            if (_carried < BinaryDayFormat.BlockSize)
                return;

            _hashes.Add(BlockTable.Hash(_carry));
            _carried = 0;
        }

        while (bytes.Length >= BinaryDayFormat.BlockSize)
        {
            _hashes.Add(BlockTable.Hash(bytes.Slice(0, BinaryDayFormat.BlockSize)));
            bytes = bytes.Slice(BinaryDayFormat.BlockSize);
        }

        bytes.CopyTo(_carry);
        _carried = bytes.Length;
    }

    /// <summary>The table of the whole blocks hashed so far, as the file holds it.</summary>
    internal byte[] ToTable()
    {
        var table = new byte[_hashes.Count * BinaryDayFormat.BlockChecksumLength];
        for (var block = 0; block < _hashes.Count; block++)
            BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(block * BinaryDayFormat.BlockChecksumLength), _hashes[block]);
        return table;
    }
}
