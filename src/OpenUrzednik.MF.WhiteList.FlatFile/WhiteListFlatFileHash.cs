using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// One hash of the flat file: the 64 bytes of a SHA-512 digest, as the ministry's lists hold them in hex (ADR-0027). A store sees
/// only these values, never a NIP, an account or the hex text.
/// </summary>
/// <remarks>
/// <para>
/// Values compare by their bytes in order (big-endian), the order of the ministry's sorted lists, so a binary search over a list
/// sorted by <see cref="CompareTo"/> finds what the file holds. <see langword="default"/> is the hash of 64 zero bytes.
/// </para>
/// <para>
/// A hash of a date, a NIP and an account can be recomputed by anyone, so it is pseudonymous personal data: <see cref="ToString"/>
/// never returns it, and the library never logs it. Use <see cref="CopyTo"/> to store the bytes.
/// </para>
/// </remarks>
public readonly struct WhiteListFlatFileHash : IEquatable<WhiteListFlatFileHash>, IComparable<WhiteListFlatFileHash>
{
    /// <summary>The size of a hash in bytes.</summary>
    public const int Size = 64;

    /// <summary>The length of a hash in hex, as the ministry's lists and a hash chain's rounds write it: two digits per byte.</summary>
    internal const int HexLength = Size * 2;

    // The bytes as eight big-endian integers, so comparing the fields in order compares the bytes in order on every platform.
    private readonly ulong _h0;
    private readonly ulong _h1;
    private readonly ulong _h2;
    private readonly ulong _h3;
    private readonly ulong _h4;
    private readonly ulong _h5;
    private readonly ulong _h6;
    private readonly ulong _h7;

    private WhiteListFlatFileHash(ReadOnlySpan<byte> bytes)
    {
        _h0 = BinaryPrimitives.ReadUInt64BigEndian(bytes);
        _h1 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(8));
        _h2 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(16));
        _h3 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(24));
        _h4 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(32));
        _h5 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(40));
        _h6 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(48));
        _h7 = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(56));
    }

    /// <summary>
    /// Creates a hash from its 64 bytes.
    /// </summary>
    /// <param name="bytes">Exactly <see cref="Size"/> bytes.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> isn't <see cref="Size"/> bytes long.</exception>
    public static WhiteListFlatFileHash FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Size)
            throw new ArgumentException("A flat-file hash is exactly 64 bytes.", nameof(bytes));

        return new WhiteListFlatFileHash(bytes);
    }

    /// <summary>
    /// Copies the 64 bytes of the hash to <paramref name="destination"/>.
    /// </summary>
    /// <param name="destination">At least <see cref="Size"/> bytes; only the first <see cref="Size"/> are written.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="Size"/> bytes.</exception>
    public void CopyTo(Span<byte> destination)
    {
        if (destination.Length < Size)
            throw new ArgumentException("The destination is shorter than a flat-file hash (64 bytes).", nameof(destination));

        BinaryPrimitives.WriteUInt64BigEndian(destination, _h0);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(8), _h1);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(16), _h2);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(24), _h3);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(32), _h4);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(40), _h5);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(48), _h6);
        BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(56), _h7);
    }

    /// <summary>Indicates whether both hashes have the same bytes.</summary>
    /// <param name="other">The hash to compare with.</param>
    /// <returns><see langword="true"/> when all 64 bytes are equal.</returns>
    public bool Equals(WhiteListFlatFileHash other)
        => _h0 == other._h0 && _h1 == other._h1 && _h2 == other._h2 && _h3 == other._h3
            && _h4 == other._h4 && _h5 == other._h5 && _h6 == other._h6 && _h7 == other._h7;

    /// <inheritdoc />
    // A type check and a cast, not a pattern variable, so mutation testing can compile every mutant (ADR-0028, /stryker section 5).
    public override bool Equals(object? obj) => obj is WhiteListFlatFileHash && Equals((WhiteListFlatFileHash)obj);

    /// <inheritdoc />
    /// <remarks>The bytes are a digest, so their first eight are already evenly spread.</remarks>
    public override int GetHashCode() => _h0.GetHashCode();

    /// <summary>The first eight bytes as a big-endian number: hashes sort by it first, and it is evenly spread, so a lookup interpolates on it.</summary>
    internal ulong Key => _h0;

    /// <summary>
    /// Whether the first <see cref="Size"/> bytes of <paramref name="bytes"/> are this hash's: read as eight big-endian integers and
    /// compared with its fields, so a lookup in a day file's bytes needn't copy the hash out first (#547). The differences of all eight
    /// fields are combined without a branch: a lookup compares only the hashes whose first eight bytes match.
    /// </summary>
    /// <param name="bytes">At least <see cref="Size"/> bytes; the callers pass one hash's slice of a bucket.</param>
    // Stryker disable once Logical : the mutants that replace a ^ with == can't compile (a bool | a ulong), and Stryker rolls the killable
    // mutants of the whole expression back with them; the | to & and == 0 to != 0 mutants stay (ADR-0028)
    internal bool HasBytes(ReadOnlySpan<byte> bytes)
        => ((BinaryPrimitives.ReadUInt64BigEndian(bytes) ^ _h0)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(8)) ^ _h1)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(16)) ^ _h2)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(24)) ^ _h3)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(32)) ^ _h4)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(40)) ^ _h5)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(48)) ^ _h6)
            | (BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(56)) ^ _h7)) == 0;

    /// <summary>
    /// Compares the bytes of both hashes in order (big-endian), the sort order of the ministry's lists.
    /// </summary>
    /// <param name="other">The hash to compare with.</param>
    /// <returns>A negative number when this hash sorts before <paramref name="other"/>, 0 when they are equal, a positive number after.</returns>
    public int CompareTo(WhiteListFlatFileHash other)
    {
        if (_h0 != other._h0)
            return _h0.CompareTo(other._h0);
        if (_h1 != other._h1)
            return _h1.CompareTo(other._h1);
        if (_h2 != other._h2)
            return _h2.CompareTo(other._h2);
        if (_h3 != other._h3)
            return _h3.CompareTo(other._h3);
        if (_h4 != other._h4)
            return _h4.CompareTo(other._h4);
        if (_h5 != other._h5)
            return _h5.CompareTo(other._h5);
        if (_h6 != other._h6)
            return _h6.CompareTo(other._h6);
        return _h7.CompareTo(other._h7);
    }

    /// <summary>
    /// Returns the type's name, never the hash: a hash is pseudonymous personal data and must not reach a log by accident.
    /// </summary>
    /// <returns>A fixed text without the hash.</returns>
    public override string ToString() => "WhiteListFlatFileHash (64 bytes, value hidden)";

    /// <summary>Indicates whether both hashes have the same bytes.</summary>
    /// <param name="left">The first hash.</param>
    /// <param name="right">The second hash.</param>
    /// <returns><see langword="true"/> when all 64 bytes are equal.</returns>
    public static bool operator ==(WhiteListFlatFileHash left, WhiteListFlatFileHash right) => left.Equals(right);

    /// <summary>Indicates whether the hashes differ in any byte.</summary>
    /// <param name="left">The first hash.</param>
    /// <param name="right">The second hash.</param>
    /// <returns><see langword="true"/> when any byte differs.</returns>
    public static bool operator !=(WhiteListFlatFileHash left, WhiteListFlatFileHash right) => !left.Equals(right);

    /// <summary>Indicates whether <paramref name="left"/> sorts before <paramref name="right"/>.</summary>
    /// <param name="left">The first hash.</param>
    /// <param name="right">The second hash.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> sorts first.</returns>
    public static bool operator <(WhiteListFlatFileHash left, WhiteListFlatFileHash right) => left.CompareTo(right) < 0;

    /// <summary>Indicates whether <paramref name="left"/> sorts before <paramref name="right"/> or equals it.</summary>
    /// <param name="left">The first hash.</param>
    /// <param name="right">The second hash.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> sorts first or both are equal.</returns>
    public static bool operator <=(WhiteListFlatFileHash left, WhiteListFlatFileHash right) => left.CompareTo(right) <= 0;

    /// <summary>Indicates whether <paramref name="left"/> sorts after <paramref name="right"/>.</summary>
    /// <param name="left">The first hash.</param>
    /// <param name="right">The second hash.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> sorts last.</returns>
    public static bool operator >(WhiteListFlatFileHash left, WhiteListFlatFileHash right) => left.CompareTo(right) > 0;

    /// <summary>Indicates whether <paramref name="left"/> sorts after <paramref name="right"/> or equals it.</summary>
    /// <param name="left">The first hash.</param>
    /// <param name="right">The second hash.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> sorts last or both are equal.</returns>
    public static bool operator >=(WhiteListFlatFileHash left, WhiteListFlatFileHash right) => left.CompareTo(right) >= 0;
}
