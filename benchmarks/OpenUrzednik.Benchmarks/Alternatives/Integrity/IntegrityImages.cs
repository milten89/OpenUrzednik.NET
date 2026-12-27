using System.Buffers.Binary;
using System.Globalization;
using System.IO.Hashing;
#if NET
using System.Runtime.InteropServices;
#endif

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Integrity;

/// <summary>
/// The files of #505's prototypes, built once from the data set's <c>day.bin</c> into <c>&lt;data set&gt;/alternatives/integrity/</c>:
/// <list type="bullet">
/// <item>a format-2 day file per block size (candidate 1): <c>day.bin</c>'s bytes, then the block table at the next 4 KiB boundary
/// (the table of a two-level file is followed by its level 0: one XXH3 per 4 KiB page of the table). The header's version is 2 and its
/// reserved bytes hold the table's place (<see cref="InFileLayout"/>); the 32-byte checksum field holds an XXH128 of the header's
/// other bytes and the table (or level 0), so the table's check also covers the header.</item>
/// <item>a sidecar per block size and checksum (candidate 2): <c>day.bin.blocks-…</c> beside an unchanged <c>day.bin</c>
/// (<see cref="SidecarLayout"/>), with a copy of the day file's first 128 header bytes (its checksum included, so a replaced day file
/// shows as a stale sidecar) and an XXH128 of the sidecar's other bytes.</item>
/// <item><c>day.bin.xxh128</c>: the XXH128 #486 gives format 1 (over <c>[4096, end)</c>, then the header's first 96 bytes), which the
/// prototype of today's full check compares.</item>
/// <item><c>hot/yyyyMMdd.bin</c>: a copy of <c>day.bin</c> as the package's disk store keeps it, for its first lookup.</item>
/// </list>
/// The blocks of both tables cover <c>[4096, format-1 length)</c>: the header is covered by the table's own checksum.
/// </summary>
internal static class IntegrityImages
{
    internal const int Page = 4096;

    /// <summary>The block sizes measured: one page (a bucket of about 51 hashes is 3.3 KB), 16 and 64 KiB.</summary>
    internal static readonly int[] BlockSizes = [4096, 16384, 65536];

    internal static string Directory(DataSet data) => Path.Join(data.Directory, "alternatives", "integrity");

    internal static string InFilePath(DataSet data, int blockSize, BlockHash hash, bool twoLevel)
        => Path.Join(Directory(data), "day-v2" + (twoLevel ? "-2level" : "") + "-" + Kib(blockSize) + "-" + BlockHashes.Name(hash) + ".bin");

    internal static string SidecarPath(DataSet data, int blockSize, BlockHash hash)
        => Path.Join(Directory(data), "day.bin.blocks-" + Kib(blockSize) + "-" + BlockHashes.Name(hash));

    internal static string Xxh128Path(DataSet data) => Path.Join(Directory(data), "day.bin.xxh128");

    internal static string HotDirectory(DataSet data) => Path.Join(Directory(data), "hot");

    internal static string HotDayPath(string hotDirectory, DateOnly day)
        => Path.Join(hotDirectory, day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + BinaryDayFormat.FileExtension);

    internal static string Kib(int blockSize) => (blockSize / 1024).ToString(CultureInfo.InvariantCulture) + "k";

    /// <summary>Builds the file <paramref name="variant"/> reads, unless it exists.</summary>
    internal static void Ensure(DataSet data, IntegrityVariant variant)
    {
        System.IO.Directory.CreateDirectory(Directory(data));
        switch (variant.Mode)
        {
            case IntegrityMode.Library:
                EnsureHot(data);
                return;
            case IntegrityMode.FullXxh128:
                EnsureXxh128(data);
                return;
            case IntegrityMode.Unchecked:
                return;
        }

        if (variant.Placement == TablePlacement.Sidecar)
            EnsureSidecar(data, variant.BlockSize, variant.Hash);
        else
            EnsureInFile(data, variant.BlockSize, variant.Hash, variant.Placement == TablePlacement.TwoLevel);
    }

    /// <summary>The bytes the variant keeps beside the format-1 day file: its table (and level 0), or a sidecar's whole file.</summary>
    internal static long ExtraBytes(DataSet data, IntegrityVariant variant)
    {
        if (variant.Mode is IntegrityMode.Library or IntegrityMode.FullXxh128 or IntegrityMode.Unchecked)
            return 0;
        var dataLength = DataSet.SizeOf(data.BinaryPath) - BinaryDayFormat.HeaderLength;
        var table = (dataLength + variant.BlockSize - 1) / variant.BlockSize * BlockHashes.EntrySize(variant.Hash);
        return variant.Placement switch
        {
            TablePlacement.Sidecar => SidecarLayout.HeaderLength + table,
            TablePlacement.TwoLevel => table + ((table + Page - 1) / Page * sizeof(ulong)),
            _ => table,
        };
    }

    /// <summary>The block table of a format-1 day file's bytes <c>[4096, end)</c>, read once.</summary>
    internal static byte[] BuildTable(string dayPath, long dataEnd, int blockSize, BlockHash hash)
    {
        var builder = new BlockTableBuilder(hash, blockSize, dataEnd - BinaryDayFormat.HeaderLength);
        using var file = new FileStream(dayPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        file.Position = BinaryDayFormat.HeaderLength;
        var buffer = new byte[1 << 20];
        var remaining = dataEnd - BinaryDayFormat.HeaderLength;
        while (remaining != 0)
        {
            var length = (int)Math.Min(buffer.Length, remaining);
            DayFile.ReadExactly(file, buffer, length);
            builder.Append(buffer.AsSpan(0, length));
            remaining -= length;
        }

        return builder.Finish();
    }

    /// <summary>Level 0 of a two-level table: one XXH3 per 4 KiB page of the table.</summary>
    internal static byte[] BuildLevel0(byte[] table)
    {
        var pages = (table.Length + Page - 1) / Page;
        var level0 = new byte[pages * sizeof(ulong)];
        for (var page = 0; page < pages; page++)
        {
            var start = page * Page;
            BinaryPrimitives.WriteUInt64LittleEndian(level0.AsSpan(page * sizeof(ulong)),
                XxHash3.HashToUInt64(table.AsSpan(start, Math.Min(Page, table.Length - start))));
        }

        return level0;
    }

    /// <summary>Copies <paramref name="source"/> to <paramref name="destination"/> and XORs one byte at <paramref name="offset"/>.</summary>
    internal static void DamagedCopy(string source, string destination, long offset, byte mask = 0x10)
    {
        File.Copy(source, destination, overwrite: true);
        Damage(destination, offset, mask);
    }

    /// <summary>XORs one byte of <paramref name="path"/> at <paramref name="offset"/>, in place.</summary>
    internal static void Damage(string path, long offset, byte mask = 0x10)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        file.Position = offset;
        var value = file.ReadByte();
        if (value < 0)
            throw new InvalidOperationException("The damaged byte lies past the file's end.");
        file.Position = offset;
        file.WriteByte((byte)(value ^ mask));
    }

    /// <summary>
    /// Copies a file so that none of its pages is in the operating system's cache afterwards: on Windows with
    /// <c>FILE_FLAG_NO_BUFFERING</c> writes from an aligned buffer (.NET only), so the next process that maps the copy reads it from the
    /// disk; elsewhere a plain copy (drop the page cache after it).
    /// </summary>
    internal static void CopyUncached(string source, string destination)
    {
#if NET
        if (!OperatingSystem.IsWindows())
        {
            File.Copy(source, destination, overwrite: true);
            return;
        }

        CopyUncachedWindows(source, destination);
#else
        _ = source;
        _ = destination;
        throw new PlatformNotSupportedException("The uncached copy needs .NET (RandomAccess with an aligned native buffer).");
#endif
    }

#if NET
    private static unsafe void CopyUncachedWindows(string source, string destination)
    {
        const FileOptions noBuffering = (FileOptions)0x20000000;
        const int chunk = 1 << 20;
        var buffer = (byte*)NativeMemory.AlignedAlloc(chunk, Page);
        try
        {
            long length;
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
            {
                length = input.Length;
                using var output = File.OpenHandle(destination, FileMode.Create, FileAccess.Write, FileShare.None,
                    noBuffering | FileOptions.WriteThrough, AlignUp(length));
                var span = new Span<byte>(buffer, chunk);
                long offset = 0;
                while (offset < length)
                {
                    var count = (int)Math.Min(chunk, length - offset);
                    input.ReadExactly(span.Slice(0, count));
                    var aligned = (int)AlignUp(count);
                    span.Slice(count, aligned - count).Clear();
                    RandomAccess.Write(output, span.Slice(0, aligned), offset);
                    offset += count;
                }
            }

            // The last write was padded to a whole sector: cut the copy back to the source's length.
            using var trim = new FileStream(destination, FileMode.Open, FileAccess.Write, FileShare.None);
            trim.SetLength(length);
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
        }
    }
#endif

    private static long AlignUp(long value) => (value + Page - 1) / Page * Page;

    private static void EnsureHot(DataSet data)
    {
        var path = HotDayPath(HotDirectory(data), data.Day);
        if (File.Exists(path))
            return;
        System.IO.Directory.CreateDirectory(HotDirectory(data));
        Publish(path, temporary => File.Copy(data.BinaryPath, temporary, overwrite: true));
    }

    private static void EnsureXxh128(DataSet data)
    {
        var path = Xxh128Path(data);
        if (File.Exists(path))
            return;
        var day = DayFile.Open(data.BinaryPath);
        var hasher = new XxHash128();
        using (var file = new FileStream(data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
        {
            var header = new byte[BinaryDayFormat.HeaderLength];
            DayFile.ReadExactly(file, header, header.Length);
            var buffer = new byte[1 << 20];
            var remaining = day.Layout.FileLength - BinaryDayFormat.HeaderLength;
            while (remaining != 0)
            {
                var length = (int)Math.Min(buffer.Length, remaining);
                DayFile.ReadExactly(file, buffer, length);
                hasher.Append(buffer.AsSpan(0, length));
                remaining -= length;
            }

            hasher.Append(header.AsSpan(0, BinaryDayFormat.ChecksumOffset));
        }

        var checksum = hasher.GetHashAndReset();
        Publish(path, temporary => File.WriteAllBytes(temporary, checksum));
    }

    private static void EnsureSidecar(DataSet data, int blockSize, BlockHash hash)
    {
        var path = SidecarPath(data, blockSize, hash);
        if (File.Exists(path))
            return;
        var day = DayFile.Open(data.BinaryPath);
        var table = BuildTable(data.BinaryPath, day.Layout.FileLength, blockSize, hash);
        var header = new byte[SidecarLayout.DayHeaderLength];
        using (var file = new FileStream(data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            DayFile.ReadExactly(file, header, header.Length);
        var sidecar = SidecarLayout.Build(header, day.Layout.FileLength, blockSize, hash, table);
        Publish(path, temporary => File.WriteAllBytes(temporary, sidecar));
    }

    private static void EnsureInFile(DataSet data, int blockSize, BlockHash hash, bool twoLevel)
    {
        var path = InFilePath(data, blockSize, hash, twoLevel);
        if (File.Exists(path))
            return;
        var day = DayFile.Open(data.BinaryPath);
        var dataEnd = day.Layout.FileLength;
        var table = BuildTable(data.BinaryPath, dataEnd, blockSize, hash);
        var level0 = twoLevel ? BuildLevel0(table) : [];
        Publish(path, temporary =>
        {
            File.Copy(data.BinaryPath, temporary, overwrite: true);
            using var file = new FileStream(temporary, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var header = new byte[BinaryDayFormat.HeaderLength];
            DayFile.ReadExactly(file, header, header.Length);
            var tableOffset = AlignUp(dataEnd);
            InFileLayout.WriteFields(header, blockSize, hash, tableOffset, table.Length, twoLevel ? tableOffset + table.Length : 0, level0.Length);
            InFileLayout.WriteChecksum(header, twoLevel ? level0 : table);
            file.Position = 0;
            file.Write(header, 0, header.Length);
            file.SetLength(tableOffset);
            file.Position = tableOffset;
            file.Write(table, 0, table.Length);
            file.Write(level0, 0, level0.Length);
        });
    }

    // Writes through a temporary file renamed into place, so an interrupted build leaves no half file that a later run would trust.
    private static void Publish(string path, Action<string> write)
    {
        var temporary = path + ".tmp";
        PathUtil.DeleteQuietly(temporary);
        write(temporary);
        File.Move(temporary, path);
    }
}

/// <summary>
/// The fields a format-2 day file adds in format 1's reserved header bytes (#505, candidate 1), and the header checksum that covers
/// them: XXH128 of the header's bytes <c>[0, 96)</c> and <c>[128, 192)</c>, then the block table (a two-level file: its level 0).
/// </summary>
internal static class InFileLayout
{
    internal const uint Version = 2;
    internal const int BlockSizeOffset = 128;
    internal const int HashOffset = 132;
    internal const int TableOffsetOffset = 136;
    internal const int TableLengthOffset = 144;
    internal const int Level0OffsetOffset = 152;
    internal const int Level0LengthOffset = 160;
    internal const int FieldsEnd = 192;
    internal const int ChecksumLength = 16;

    internal static void WriteFields(Span<byte> header, int blockSize, BlockHash hash, long tableOffset, long tableLength, long level0Offset, long level0Length)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(BinaryDayFormat.VersionOffset), Version);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(BlockSizeOffset), blockSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(HashOffset), (int)hash);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(TableOffsetOffset), tableOffset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(TableLengthOffset), tableLength);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(Level0OffsetOffset), level0Offset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(Level0LengthOffset), level0Length);
    }

    /// <summary>Writes the checksum of the header and <paramref name="covered"/> into the header's checksum field (the rest of it zero).</summary>
    internal static void WriteChecksum(Span<byte> header, ReadOnlySpan<byte> covered)
    {
        var field = header.Slice(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength);
        field.Clear();
        Checksum(header, covered).CopyTo(field);
    }

    /// <summary>The header checksum of <paramref name="header"/> and <paramref name="covered"/>.</summary>
    internal static byte[] Checksum(ReadOnlySpan<byte> header, ReadOnlySpan<byte> covered)
    {
        var hasher = new XxHash128();
        hasher.Append(header.Slice(0, BinaryDayFormat.ChecksumOffset));
        hasher.Append(header.Slice(BlockSizeOffset, FieldsEnd - BlockSizeOffset));
        hasher.Append(covered);
        return hasher.GetHashAndReset();
    }

    /// <summary>
    /// A copy of a format-2 header that format 1's parser accepts (version 1, the added fields zeroed), so the prototypes check the
    /// shared fields with the package's own <see cref="BinaryDayHeader.TryRead"/>.
    /// </summary>
    internal static void AsVersion1(ReadOnlySpan<byte> header, Span<byte> copy)
    {
        header.CopyTo(copy);
        BinaryPrimitives.WriteUInt32LittleEndian(copy.Slice(BinaryDayFormat.VersionOffset), BinaryDayFormat.Version);
        copy.Slice(BlockSizeOffset, FieldsEnd - BlockSizeOffset).Clear();
    }
}

/// <summary>
/// A sidecar of the disk store (#505, candidate 2), <c>yyyyMMdd.bin.blocks</c>: a 64-byte header (magic, version, block size, checksum
/// kind, block count, the day file's length, an XXH128 of the sidecar's other bytes), the day file's first 128 header bytes, then the
/// block table.
/// </summary>
internal static class SidecarLayout
{
    internal const int OwnHeaderLength = 64;
    internal const int DayHeaderLength = 128;
    internal const int HeaderLength = OwnHeaderLength + DayHeaderLength;
    internal const uint Version = 1;
    internal const int VersionOffset = 8;
    internal const int BlockSizeOffset = 12;
    internal const int HashOffset = 16;
    internal const int BlockCountOffset = 24;
    internal const int DayLengthOffset = 32;
    internal const int ChecksumOffset = 40;
    internal const int ChecksumLength = 16;

    /// <summary><c>OUWLFBLK</c>.</summary>
    internal static ReadOnlySpan<byte> Magic => "OUWLFBLK"u8;

    internal static byte[] Build(ReadOnlySpan<byte> dayHeader, long dayLength, int blockSize, BlockHash hash, byte[] table)
    {
        var sidecar = new byte[HeaderLength + table.Length];
        var span = sidecar.AsSpan();
        Magic.CopyTo(span);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(VersionOffset), Version);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(BlockSizeOffset), blockSize);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(HashOffset), (int)hash);
        BinaryPrimitives.WriteInt64LittleEndian(span.Slice(BlockCountOffset), table.Length / BlockHashes.EntrySize(hash));
        BinaryPrimitives.WriteInt64LittleEndian(span.Slice(DayLengthOffset), dayLength);
        dayHeader.Slice(0, DayHeaderLength).CopyTo(span.Slice(OwnHeaderLength));
        table.CopyTo(span.Slice(HeaderLength));
        Checksum(span).CopyTo(span.Slice(ChecksumOffset));
        return sidecar;
    }

    /// <summary>XXH128 of the sidecar's bytes except its checksum field.</summary>
    internal static byte[] Checksum(ReadOnlySpan<byte> sidecar)
    {
        var hasher = new XxHash128();
        hasher.Append(sidecar.Slice(0, ChecksumOffset));
        hasher.Append(sidecar.Slice(ChecksumOffset + ChecksumLength));
        return hasher.GetHashAndReset();
    }
}
