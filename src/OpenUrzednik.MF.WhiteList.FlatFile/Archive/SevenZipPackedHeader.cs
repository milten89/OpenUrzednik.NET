namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Hardening: bounds the packed header (the archive's file list, packed with LZMA as 7-Zip's <c>-mhc=on</c> writes it) before
/// SharpCompress unpacks it. A next header that starts with <c>kEncodedHeader</c> must have 7-Zip's layout (one packed stream, one
/// folder of one simple coder) and declare an unpacked size of at most <see cref="MaxUnpackSize"/>; a plain header passes.
/// </summary>
/// <remarks>
/// The ministry's file list unpacks to a few hundred bytes. The parser reads only the fields before the unpacked size, each bounded
/// by the bytes it was given, and allocates nothing.
/// </remarks>
internal static class SevenZipPackedHeader
{
    /// <summary>The largest unpacked file list accepted: 1 MiB.</summary>
    internal const ulong MaxUnpackSize = 1 << 20;

    /// <summary>The first bytes of the next header the check needs: the fields before the unpacked size fit with room to spare.</summary>
    internal const int PrefixLength = 512;

    internal const string TooLargeMessage = "The flat file's archive has a packed file list larger than the limit.";
    internal const string InvalidMessage = "The flat file's archive has a packed file list it can't read.";

    private const byte End = 0x00;
    private const byte PackInfo = 0x06;
    private const byte UnpackInfo = 0x07;
    private const byte Size = 0x09;
    private const byte FolderId = 0x0B;
    private const byte CodersUnpackSize = 0x0C;
    private const byte EncodedHeader = 0x17;

    // A coder's flags: the length of its id (bits 0-3), a complex coder (bit 4), properties (bit 5); bits 6 and 7 must be clear.
    private const int IdLengthMask = 0x0F;
    private const int ComplexOrReserved = 0xD0;
    private const int HasProperties = 0x20;

    /// <summary>
    /// Checks the start of the next header; null when SharpCompress may read it, else the message of the
    /// <see cref="Core.Errors.SerializationError"/>.
    /// </summary>
    /// <param name="nextHeader">The next header's first bytes, at most <see cref="PrefixLength"/>, at least one.</param>
    internal static string? Check(ReadOnlySpan<byte> nextHeader)
    {
        if (nextHeader[0] != EncodedHeader)
            return null;

        var reader = new Reader(nextHeader.Slice(1));
        reader.Expect(PackInfo);
        reader.Number();            // the packed stream's position
        reader.Expect(1);           // one packed stream
        reader.Expect(Size);
        reader.Number();            // its packed size
        reader.Expect(End);
        reader.Expect(UnpackInfo);
        reader.Expect(FolderId);
        reader.Expect(1);           // one folder
        reader.Expect(0);           // in this header, not external
        reader.Expect(1);           // of one coder
        var flags = reader.Byte();
        if ((flags & ComplexOrReserved) != 0)
            reader.Fail();
        reader.Advance((ulong)(flags & IdLengthMask));
        if ((flags & HasProperties) != 0)
            reader.Advance(reader.Number());
        reader.Expect(CodersUnpackSize);
        var unpackSize = reader.Number();
        if (reader.Failed)
            return InvalidMessage;
        return unpackSize > MaxUnpackSize ? TooLargeMessage : null;
    }

    /// <summary>Reads the 7z header's bytes and numbers; reading past the end, or an unexpected byte, sets <see cref="Failed"/>.</summary>
    internal ref struct Reader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _data = data;

        internal bool Failed { get; private set; }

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

        internal void Advance(ulong count)
        {
            if (count > (ulong)_data.Length)
            {
                Fail();
                return;
            }

            _data = _data.Slice((int)count);
        }

        /// <summary>
        /// A 7z number: the first byte's leading 1 bits count the bytes that follow (little-endian, low bytes first), and its remaining
        /// bits are the value's highest ones.
        /// </summary>
        internal ulong Number()
        {
            // + and / rather than |= and >>=: the bytes never overlap and the mask stays positive, so ^= and >>>= would be equivalent
            // mutants (ADR-0020).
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
