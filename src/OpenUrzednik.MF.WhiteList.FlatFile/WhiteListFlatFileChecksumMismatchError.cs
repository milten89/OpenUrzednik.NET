using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A flat file doesn't match its checksum (ADR-0027): the ministry's JSON against the archive's <c>.sha512sum</c> entry
/// (<c>"SHA-512"</c>), or the header and the block table of the library's binary day file against the XXH128 in its header
/// (<c>"XXH128"</c>; a block that doesn't match its entry of the table is a <see cref="WhiteListFlatFileBlockDamagedError"/>). The data
/// was damaged or changed; download or restore the day again. It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as its
/// <see cref="OpenUrzednikError.Code"/>, and <see cref="ChecksumMismatchError"/> carries the algorithm and both checksums.
/// </summary>
public sealed class WhiteListFlatFileChecksumMismatchError : ChecksumMismatchError
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileChecksumMismatchError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="algorithm">The hash algorithm of the checksum: <c>"SHA-512"</c> or <c>"XXH128"</c>.</param>
    /// <param name="expected">The checksum the file declares, as lowercase hex.</param>
    /// <param name="actual">The checksum computed over the data, as lowercase hex.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="algorithm"/>, <paramref name="expected"/> or <paramref name="actual"/> is null.</exception>
    public WhiteListFlatFileChecksumMismatchError(string message, string algorithm, string expected, string actual)
        : base(message, algorithm, expected, actual) { }
}
