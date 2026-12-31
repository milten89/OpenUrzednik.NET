using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Hardening: checks the next header, the archive's file list packed with LZMA as 7-Zip's <c>-mhc=on</c> writes it, before anything
/// unpacks it (#576). The ministry's layout is exactly this: <c>kEncodedHeader</c>, one packed stream within the archive, one folder of
/// one LZMA coder (flags <c>0x23</c>, id <c>03 01 01</c>, 5 property bytes, a dictionary of at most <see cref="MaxDictionary"/>), an
/// unpacked size of at most <see cref="MaxUnpackSize"/>, then the file list's CRC and the two end markers, ending where the next header
/// ends.
/// </summary>
/// <remarks>
/// <para>
/// Two kinds of failure. An <see cref="PackedHeader.Error"/> always fails the archive: a next header that doesn't follow 7-Zip's
/// structure of a packed header (more streams, folders or coders, a complex coder, bytes cut off), an unpacked size over the limit, or
/// a packed stream outside the archive. A <see cref="PackedHeader.Refusal"/> is an archive of another layout than the ministry's (a
/// plain file list, another coder, a larger dictionary or packed stream, other fields after the unpacked size), which
/// <see cref="WhiteListFlatFileOptions.AcceptOtherArchiveLayouts"/> lets through to SharpCompress.
/// </para>
/// <para>
/// The ministry's file list unpacks to under 200 bytes (174 bytes on 14.12.2026), packed into 127 bytes with a 4 KiB dictionary. The
/// parser reads only the bytes it was given and allocates nothing.
/// </para>
/// </remarks>
internal static class SevenZipPackedHeader
{
    /// <summary>The largest unpacked file list accepted: 1 MiB.</summary>
    internal const ulong MaxUnpackSize = 1 << 20;

    /// <summary>The largest packed file list accepted, as it is read into memory to be unpacked: 1 MiB.</summary>
    internal const ulong MaxPackSize = 1 << 20;

    /// <summary>
    /// The largest LZMA dictionary of the packed file list accepted: 1 MiB. 7-Zip 26.06 shrinks it to fit a small list: 4 KiB in the
    /// ministry's archive of 14.12.2026 and in the fixtures.
    /// </summary>
    internal const uint MaxDictionary = 1 << 20;

    /// <summary>The first bytes of the next header the check reads: the ministry's packed header (36 bytes) fits with room to spare.</summary>
    internal const int PrefixLength = 512;

    internal const string TooLargeMessage = "The flat file's archive has a packed file list larger than the limit.";
    internal const string InvalidMessage = "The flat file's archive has a packed file list it can't read.";
    internal const string OutsideMessage = "The flat file's archive has a packed file list outside the archive.";
    internal const string PlainMessage = "The flat file's archive has a file list that isn't packed, unlike the ministry's.";
    internal const string MethodMessage = "The flat file's archive has a file list packed in another way than the ministry's.";
    internal const string DictionaryMessage = "The flat file's archive has a packed file list with a dictionary larger than the limit.";
    internal const string PackSizeMessage = "The flat file's archive has a packed file list that takes more than the limit.";

    /// <summary>LZMA's id in a 7z folder.</summary>
    internal static ReadOnlySpan<byte> LzmaId => [0x03, 0x01, 0x01];

    /// <summary>The flags of an LZMA coder: a 3-byte id with properties.</summary>
    internal const int LzmaFlags = 0x23;

    /// <summary>The length of LZMA's properties: the lc/lp/pb byte and the dictionary size (32 bits, little-endian).</summary>
    internal const int LzmaPropertiesLength = 5;

    /// <summary>The values of LZMA's first property byte: <c>(pb · 5 + lp) · 9 + lc</c> with <c>lc</c> &lt; 9, <c>lp</c> and <c>pb</c> &lt; 5.</summary>
    internal const int LzmaPropertyLimit = 9 * 5 * 5;

    internal const byte End = 0x00;
    internal const byte PackInfo = 0x06;
    internal const byte UnpackInfo = 0x07;
    internal const byte Size = 0x09;
    internal const byte Crc = 0x0A;
    internal const byte FolderId = 0x0B;
    internal const byte CodersUnpackSize = 0x0C;
    private const byte EncodedHeader = 0x17;

    // A coder's flags: the length of its id (bits 0-3), a complex coder (bit 4), properties (bit 5); bits 6 and 7 must be clear.
    internal const int IdLengthMask = 0x0F;
    internal const int ComplexOrReserved = 0xD0;
    internal const int HasProperties = 0x20;

    /// <summary>
    /// Checks the next header of an archive whose next header starts <paramref name="nextHeaderOffset"/> bytes after the start header.
    /// </summary>
    /// <param name="nextHeader">The next header's first bytes, at most <see cref="PrefixLength"/>, at least one.</param>
    /// <param name="nextHeaderSize">The next header's whole size, at least the length of <paramref name="nextHeader"/>.</param>
    /// <param name="nextHeaderOffset">Where the next header starts, after the start header: the packed stream must end there or before.</param>
    internal static PackedHeader Check(ReadOnlySpan<byte> nextHeader, int nextHeaderSize, ulong nextHeaderOffset)
    {
        if (nextHeader[0] != EncodedHeader)
            return new PackedHeader { Refusal = PlainMessage };

        var reader = new Reader(nextHeader.Slice(1));
        var folder = reader.Folder();
        if (reader.Failed)
            return new PackedHeader { Error = InvalidMessage };
        if (folder.UnpackSize > MaxUnpackSize)
            return new PackedHeader { Error = TooLargeMessage };
        if (!folder.EndsBy(nextHeaderOffset))
            return new PackedHeader { Error = OutsideMessage };

        // The ministry's layout from here on (#576): LZMA, then exactly the file list's CRC and the end markers.
        reader.Expect(Crc);
        reader.Expect(1);           // the CRC is defined
        var crc = reader.UInt32();
        reader.Expect(End);         // of the folder's information
        reader.Expect(End);         // of the streams' information
        if (!folder.IsLzma || reader.Failed || !reader.IsEmpty || nextHeader.Length != nextHeaderSize)
            return new PackedHeader { Refusal = MethodMessage };
        if (folder.LzmaDictionary > MaxDictionary)
            return new PackedHeader { Refusal = DictionaryMessage };
        if (folder.PackSize > MaxPackSize)
            return new PackedHeader { Refusal = PackSizeMessage };

        return new PackedHeader
        {
            PackPosition = folder.PackPosition,
            PackSize = (int)folder.PackSize,
            UnpackSize = (int)folder.UnpackSize,
            LzmaProperty = folder.Properties[0],
            Dictionary = folder.LzmaDictionary,
            ExpectedCrc = crc,
        };
    }

    /// <summary>
    /// The streams' information of a file list in 7-Zip's layout: one packed stream, and one folder of one simple coder, up to the
    /// folder's unpacked size (<see cref="Reader.Folder"/>).
    /// </summary>
    internal readonly ref struct SevenZipFolder(ulong packPosition, ulong packSize, int flags, ReadOnlySpan<byte> id, ReadOnlySpan<byte> properties,
        ulong unpackSize)
    {
        /// <summary>Where the packed stream starts, after the start header.</summary>
        internal ulong PackPosition { get; } = packPosition;

        internal ulong PackSize { get; } = packSize;

        /// <summary>The coder's flags: the id's length, and whether it has properties.</summary>
        internal int Flags { get; } = flags;

        internal ReadOnlySpan<byte> Id { get; } = id;

        internal ReadOnlySpan<byte> Properties { get; } = properties;

        internal ulong UnpackSize { get; } = unpackSize;

        /// <summary>Whether the coder is LZMA with valid properties: flags <c>0x23</c>, id <c>03 01 01</c>, 5 bytes, a valid first one.</summary>
        internal bool IsLzma => Flags == LzmaFlags && Id.SequenceEqual(LzmaId) && Properties.Length == LzmaPropertiesLength && Properties[0] < LzmaPropertyLimit;

        /// <summary>LZMA's dictionary size, in the properties' last 4 bytes; for a coder <see cref="IsLzma"/> accepted.</summary>
        internal uint LzmaDictionary => BinaryPrimitives.ReadUInt32LittleEndian(Properties.Slice(1));

        /// <summary>Whether the packed stream ends at <paramref name="limit"/> (after the start header) or before; overflow-safe.</summary>
        internal bool EndsBy(ulong limit) => PackPosition <= limit && PackSize <= limit - PackPosition;
    }

    /// <summary>
    /// What <see cref="Check"/> found: an <see cref="Error"/> that always fails the archive, a <see cref="Refusal"/> of another
    /// layout, or neither and the packed file list's place, size and coder.
    /// </summary>
    internal readonly struct PackedHeader
    {
        /// <summary>The message of the archive's <see cref="Core.Errors.SerializationError"/>, whatever the options; else null.</summary>
        internal string? Error { get; init; }

        /// <summary>The message of the refusal of another layout than the ministry's; else null.</summary>
        internal string? Refusal { get; init; }

        /// <summary>Where the packed file list starts, after the start header.</summary>
        internal ulong PackPosition { get; init; }

        /// <summary>The packed file list's length, at most <see cref="MaxPackSize"/>.</summary>
        internal int PackSize { get; init; }

        /// <summary>The unpacked file list's length, at most <see cref="MaxUnpackSize"/>.</summary>
        internal int UnpackSize { get; init; }

        /// <summary>LZMA's first property byte (lc, lp and pb), less than <see cref="LzmaPropertyLimit"/>.</summary>
        internal byte LzmaProperty { get; init; }

        /// <summary>LZMA's dictionary size, at most <see cref="MaxDictionary"/>.</summary>
        internal uint Dictionary { get; init; }

        /// <summary>The CRC-32 of the unpacked file list.</summary>
        internal uint ExpectedCrc { get; init; }
    }

    /// <summary>Reads the 7z header's bytes and numbers; reading past the end, or an unexpected byte, sets <see cref="Failed"/>.</summary>
    internal ref struct Reader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _data = data;

        internal bool Failed { get; private set; }

        /// <summary>Whether every byte was read.</summary>
        internal readonly bool IsEmpty => _data.IsEmpty;

        internal void Fail() => Failed = true;

        internal int Byte()
        {
            if (_data.IsEmpty)
            {
                Fail();
                return 0;
            }

            var value = _data[0];
            _data = _data.Slice(1);
            return value;
        }

        internal void Expect(int value)
        {
            if (Byte() != value)
                Fail();
        }

        /// <summary>The next <paramref name="count"/> bytes, or none (and <see cref="Failed"/>) when fewer are left.</summary>
        internal ReadOnlySpan<byte> Take(ulong count)
        {
            if (count > (ulong)_data.Length)
            {
                Fail();
                return default;
            }

            var taken = _data.Slice(0, (int)count);
            _data = _data.Slice((int)count);
            return taken;
        }

        /// <summary>
        /// The streams' information of a file list in 7-Zip's layout, from <c>kPackInfo</c> to the folder's unpacked size: one packed
        /// stream (its position and size), one folder in this header of one simple coder (its flags, id and properties). A complex or
        /// reserved coder, or any other byte, sets <see cref="Failed"/>.
        /// </summary>
        internal SevenZipFolder Folder()
        {
            Expect(PackInfo);
            var packPosition = Number();
            Expect(1);          // one packed stream
            Expect(Size);
            var packSize = Number();
            Expect(End);
            Expect(UnpackInfo);
            Expect(FolderId);
            Expect(1);          // one folder
            Expect(0);          // in this header, not external
            Expect(1);          // of one coder
            var flags = Byte();
            if ((flags & ComplexOrReserved) != 0)
                Fail();
            var id = Take((ulong)(flags & IdLengthMask));
            var properties = Take((flags & HasProperties) != 0 ? Number() : 0);
            Expect(CodersUnpackSize);
            return new SevenZipFolder(packPosition, packSize, flags, id, properties, Number());
        }

        /// <summary>A 32-bit little-endian number, such as a CRC; 0 (and <see cref="Failed"/>) when fewer than 4 bytes are left.</summary>
        internal uint UInt32()
        {
            var bytes = Take(sizeof(uint));
            return bytes.Length == sizeof(uint) ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : 0;
        }

        /// <summary>
        /// A 7z number: the first byte's leading 1 bits count the bytes that follow (little-endian, low bytes first), and its remaining
        /// bits are the value's highest ones.
        /// </summary>
        internal ulong Number()
        {
            // + and / rather than |= and >>=: the bytes never overlap and the mask stays positive, so ^= and >>>= would be equivalent
            // mutants (ADR-0028).
            var first = Byte();
            ulong value = 0;
            var mask = 0x80;
            for (var i = 0; i < 8; i++)
            {
                if ((first & mask) == 0)
                    return value | ((ulong)(first & (mask - 1)) << (8 * i));
                value += (ulong)Byte() << (8 * i);
                mask /= 2;
            }

            return value;
        }
    }
}
