namespace OpenUrzednik.Core.Errors;

/// <summary>
/// An <see cref="IntegrityCheckFailedError"/> whose data doesn't match its checksum: it carries the algorithm and both checksums
/// (ADR-0027). It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/>, and
/// <see cref="OpenUrzednikError.ToException"/> returns an <see cref="Exceptions.IntegrityCheckFailedException"/>. A provider may derive
/// its own details from it.
/// </summary>
/// <remarks>The checksums are hex strings of hashes, never personal data.</remarks>
public class ChecksumMismatchError : IntegrityCheckFailedError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Algorithm"/> (always present).</summary>
    public const string AlgorithmMetadataKey = "algorithm";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Expected"/> (always present).</summary>
    public const string ExpectedMetadataKey = "expected";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Actual"/> (always present).</summary>
    public const string ActualMetadataKey = "actual";

    /// <summary>
    /// Initializes a new instance of the <see cref="ChecksumMismatchError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="algorithm">The hash algorithm of the checksum, e.g. <c>"SHA-512"</c>.</param>
    /// <param name="expected">The checksum the data declares, as hex.</param>
    /// <param name="actual">The checksum computed over the data, as hex.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="algorithm"/>, <paramref name="expected"/> or <paramref name="actual"/> is null.</exception>
    public ChecksumMismatchError(string message, string algorithm, string expected, string actual)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(algorithm);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        Algorithm = algorithm;
        Expected = expected;
        Actual = actual;
    }

    /// <summary>Gets the hash algorithm of the checksum, e.g. <c>"SHA-512"</c> or <c>"SHA-256"</c>.</summary>
    public string Algorithm { get; }

    /// <summary>Gets the checksum the data declares, as hex.</summary>
    public string Expected { get; }

    /// <summary>Gets the checksum computed over the data, as hex.</summary>
    public string Actual { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, IntegrityCheckFailedError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[AlgorithmMetadataKey] = Algorithm;
        metadata[ExpectedMetadataKey] = Expected;
        metadata[ActualMetadataKey] = Actual;
    }
}
