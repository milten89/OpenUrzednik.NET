using System.Buffers.Binary;
using System.Text;

using SharpCompress.Compressors.LZMA;

namespace OpenUrzednik.Benchmarks.Alternatives.Archive;

/// <summary>
/// Where the one solid block of a 7z archive like the ministry's lies (#464, steps 8 and 9): one folder of one LZMA or LZMA2 coder,
/// its packed stream's offset and length, its properties, its unpacked length and the entries in it, in order. A compressed file
/// list (<c>-mhc=on</c>, as the ministry's) is decoded with SharpCompress's <see cref="LzmaStream"/>. A minimal reader for the
/// prototypes only: anything else (several folders, filters, encryption) is <see cref="NotSupportedException"/>.
/// </summary>
internal sealed class SevenZipLayout
{
    private const int StartHeaderLength = 32;

    private const byte End = 0x00;
    private const byte Header = 0x01;
    private const byte ArchiveProperties = 0x02;
    private const byte AdditionalStreamsInfo = 0x03;
    private const byte MainStreamsInfo = 0x04;
    private const byte FilesInfo = 0x05;
    private const byte PackInfo = 0x06;
    private const byte UnpackInfo = 0x07;
    private const byte SubStreamsInfo = 0x08;
    private const byte Size = 0x09;
    private const byte Crc = 0x0A;
    private const byte Folder = 0x0B;
    private const byte CodersUnpackSize = 0x0C;
    private const byte NumUnpackStream = 0x0D;
    private const byte Name = 0x11;
    private const byte EncodedHeader = 0x17;

    private SevenZipLayout(long packOffset, long packLength, byte[] properties, bool isLzma2, long unpackLength, IReadOnlyList<(string Name, long Length)> entries)
    {
        PackOffset = packOffset;
        PackLength = packLength;
        Properties = properties;
        IsLzma2 = isLzma2;
        UnpackLength = unpackLength;
        Entries = entries;
    }

    internal long PackOffset { get; }

    internal long PackLength { get; }

    internal byte[] Properties { get; }

    internal bool IsLzma2 { get; }

    internal long UnpackLength { get; }

    internal IReadOnlyList<(string Name, long Length)> Entries { get; }

    internal static SevenZipLayout Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        var header = ReadHeader(file);
        var main = new Reader(header, 0);
        main.Expect(Header);
        var id = main.Byte();
        if (id == ArchiveProperties)
            throw new NotSupportedException("Archive properties.");
        if (id == AdditionalStreamsInfo)
            throw new NotSupportedException("Additional streams.");
        if (id != MainStreamsInfo)
            throw new NotSupportedException("An archive without streams.");
        var info = ReadStreamsInfo(ref main);
        var names = ReadNames(ref main, header);
        var entries = new List<(string, long)>();
        for (var i = 0; i < info.StreamLengths.Count; i++)
            entries.Add((i < names.Count ? names[i] : "", info.StreamLengths[i]));
        return new SevenZipLayout(StartHeaderLength + info.PackPosition, info.PackLength, info.Properties, info.IsLzma2, info.UnpackLength, entries);
    }

    // The header's bytes, decoded while it is an encoded header.
    private static byte[] ReadHeader(FileStream file)
    {
        var start = new byte[StartHeaderLength];
        ReadExactly(file, start, 0, start.Length);
        if (start[0] != '7' || start[1] != 'z')
            throw new InvalidDataException("Not a 7z archive.");
        var nextOffset = BinaryPrimitives.ReadInt64LittleEndian(start.AsSpan(12));
        var nextLength = BinaryPrimitives.ReadInt64LittleEndian(start.AsSpan(20));
        var header = new byte[nextLength];
        file.Position = StartHeaderLength + nextOffset;
        ReadExactly(file, header, 0, header.Length);
        while (header[0] == EncodedHeader)
        {
            var reader = new Reader(header, 1);
            var streams = ReadStreamsInfo(ref reader);
            header = Decode(file, streams);
        }

        return header;
    }

    // The files record's names, in the order of the streams (none when the header has no files record).
    private static List<string> ReadNames(ref Reader main, byte[] header)
    {
        var names = new List<string>();
        if (main.Byte() != FilesInfo)
            return names;
        var count = (int)main.Number();
        while (true)
        {
            var property = main.Byte();
            if (property == End)
                break;
            var length = (int)main.Number();
            if (property != Name)
            {
                main.Skip(length);
                continue;
            }

            main.Expect(0);
            var text = Encoding.Unicode.GetString(header, main.Position, length - 1);
            main.Skip(length - 1);
            names.AddRange(text.Split('\0').Take(count));
        }

        main.Expect(End);
        return names;
    }

    /// <summary>The solid block decoded by SharpCompress's <see cref="LzmaStream"/>, straight from the packed stream.</summary>
    internal Stream OpenDecoder(Stream archive)
    {
        archive.Position = PackOffset;
        return LzmaStream.Create(Properties, archive, PackLength, UnpackLength, null, IsLzma2, true);
    }

    private static byte[] Decode(Stream file, StreamsInfo streams)
    {
        file.Position = StartHeaderLength + streams.PackPosition;
        using var decoder = LzmaStream.Create(streams.Properties, file, streams.PackLength, streams.UnpackLength, null, streams.IsLzma2, true);
        var bytes = new byte[streams.UnpackLength];
        ReadExactly(decoder, bytes, 0, bytes.Length);
        return bytes;
    }

    private static StreamsInfo ReadStreamsInfo(ref Reader reader)
    {
        var info = new StreamsInfo();
        ReadPackInfo(ref reader, info);
        ReadFolder(ref reader, info);
        info.StreamLengths.Add(info.UnpackLength);
        var id = reader.Byte();
        if (id == SubStreamsInfo)
        {
            ReadSubStreams(ref reader, info);
            id = reader.Byte();
        }

        if (id != End)
            throw new InvalidDataException("A streams record without its end.");
        return info;
    }

    private static void ReadPackInfo(ref Reader reader, StreamsInfo info)
    {
        reader.Expect(PackInfo);
        info.PackPosition = (long)reader.Number();
        if (reader.Number() != 1)
            throw new NotSupportedException("More than one packed stream.");
        var id = reader.Byte();
        if (id == Size)
        {
            info.PackLength = (long)reader.Number();
            id = reader.Byte();
        }

        ExpectEnd(ref reader, id, 1, "A packed-stream record without its end.");
    }

    private static void ReadFolder(ref Reader reader, StreamsInfo info)
    {
        reader.Expect(UnpackInfo);
        reader.Expect(Folder);
        if (reader.Number() != 1)
            throw new NotSupportedException("More than one folder.");
        reader.Expect(0);
        if (reader.Number() != 1)
            throw new NotSupportedException("A folder of more than one coder.");
        var flags = reader.Byte();
        if ((flags & 0xD0) != 0)
            throw new NotSupportedException("A complex coder.");
        var coder = reader.Bytes(flags & 0x0F);
        info.IsLzma2 = coder.Length == 1 && coder[0] == 0x21;
        if (!info.IsLzma2 && !IsLzma(coder))
            throw new NotSupportedException("A coder other than LZMA or LZMA2.");
        info.Properties = (flags & 0x20) != 0 ? reader.Bytes((int)reader.Number()) : [];
        reader.Expect(CodersUnpackSize);
        info.UnpackLength = (long)reader.Number();
        ExpectEnd(ref reader, reader.Byte(), 1, "A folder record without its end.");
    }

    private static bool IsLzma(byte[] coder) => coder.Length == 3 && coder[0] == 3 && coder[1] == 1 && coder[2] == 1;

    // After the sub-streams id: how many streams, the lengths of all but the last, the optional digests and the end.
    private static void ReadSubStreams(ref Reader reader, StreamsInfo info)
    {
        var streams = 1;
        var id = reader.Byte();
        if (id == NumUnpackStream)
        {
            streams = (int)reader.Number();
            id = reader.Byte();
        }

        info.StreamLengths.Clear();
        long sum = 0;
        if (id == Size)
        {
            for (var i = 0; i < streams - 1; i++)
            {
                var length = (long)reader.Number();
                info.StreamLengths.Add(length);
                sum += length;
            }

            id = reader.Byte();
        }

        info.StreamLengths.Add(info.UnpackLength - sum);
        ExpectEnd(ref reader, id, streams, "A sub-stream record without its end.");
    }

    // The record's end, after its optional digests (the first byte already read is <paramref name="id"/>).
    private static void ExpectEnd(ref Reader reader, int id, int digestCount, string message)
    {
        var end = id;
        if (id == Crc)
        {
            SkipDigests(ref reader, digestCount);
            end = reader.Byte();
        }

        if (end != End)
            throw new InvalidDataException(message);
    }

    private static void SkipDigests(ref Reader reader, int count)
    {
        var defined = count;
        if (reader.Byte() == 0)
        {
            defined = 0;
            var bits = reader.Bytes((count + 7) / 8);
            for (var i = 0; i < count; i++)
                defined += (bits[i / 8] >> (7 - (i % 8))) & 1;
        }

        reader.Skip(4 * defined);
    }

    private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
    {
        while (count > 0)
        {
            var read = stream.Read(buffer, offset, count);
            if (read == 0)
                throw new EndOfStreamException();
            offset += read;
            count -= read;
        }
    }

    private sealed class StreamsInfo
    {
        internal long PackPosition { get; set; }

        internal long PackLength { get; set; }

        internal byte[] Properties { get; set; } = [];

        internal bool IsLzma2 { get; set; }

        internal long UnpackLength { get; set; }

        internal List<long> StreamLengths { get; } = [];
    }

    private struct Reader(byte[] data, int position)
    {
        internal int Position { get; private set; } = position;

        internal int Byte()
        {
            if (Position >= data.Length)
                throw new InvalidDataException("The 7z file list ends early.");
            return data[Position++];
        }

        internal void Expect(int value)
        {
            if (Byte() != value)
                throw new InvalidDataException("The 7z file list has an unexpected record.");
        }

        internal void Skip(int count)
        {
            if (count < 0 || Position + count > data.Length)
                throw new InvalidDataException("The 7z file list ends early.");
            Position += count;
        }

        internal byte[] Bytes(int count)
        {
            Skip(count);
            var bytes = new byte[count];
            Buffer.BlockCopy(data, Position - count, bytes, 0, count);
            return bytes;
        }

        // 7z's variable-length number: the first byte's leading ones count the bytes that follow.
        internal ulong Number()
        {
            var first = Byte();
            var mask = 0x80;
            ulong value = 0;
            for (var i = 0; i < 8; i++)
            {
                if ((first & mask) == 0)
                    return value | ((ulong)(first & (mask - 1)) << (8 * i));
                value |= (ulong)Byte() << (8 * i);
                mask >>= 1;
            }

            return value;
        }
    }
}
