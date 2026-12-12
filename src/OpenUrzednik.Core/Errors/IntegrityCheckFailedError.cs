using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core.Errors;

/// <summary>
/// Represents an error indicating that downloaded or stored data failed an integrity check: a checksum or signature that doesn't match,
/// a missing checksum, or a size, count, date or order that isn't the one the data declares (ADR-0027). A provider returns a subclass
/// of it with its own details; <see cref="OpenUrzednikError.Code"/> stays <see cref="ErrorCode"/>.
/// </summary>
/// <remarks>
/// <see cref="Expected"/> and <see cref="Actual"/> hold checksums, dates or counts, never personal data.
/// </remarks>
public class IntegrityCheckFailedError : OpenUrzednikError
{
    /// <summary>The <see cref="OpenUrzednikError.Code"/> of this error.</summary>
    public const string ErrorCode = "integrityCheckFailed";

    /// <summary>
    /// The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Algorithm"/> (always present; <see langword="null"/> for a check
    /// without a hash).
    /// </summary>
    public const string AlgorithmMetadataKey = "algorithm";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Expected"/>, when it isn't <see langword="null"/>.</summary>
    public const string ExpectedMetadataKey = "expected";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Actual"/>, when it isn't <see langword="null"/>.</summary>
    public const string ActualMetadataKey = "actual";

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrityCheckFailedError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="algorithm">The hash algorithm of the check (e.g. <c>"SHA-512"</c>), or <see langword="null"/> for a check without a hash.</param>
    /// <param name="expected">The expected value (a checksum, a date or a count), if any.</param>
    /// <param name="actual">The value found (a checksum, a date or a count), if any.</param>
    public IntegrityCheckFailedError(string message, string? algorithm, string? expected = null, string? actual = null)
        : base(ErrorCode, message)
    {
        Algorithm = algorithm;
        Expected = expected;
        Actual = actual;
    }

    /// <summary>
    /// Gets the hash algorithm of the check (e.g. <c>"SHA-512"</c>, <c>"SHA-256"</c>), or <see langword="null"/> for a check without
    /// a hash (a size, count, date or order).
    /// </summary>
    public string? Algorithm { get; }

    /// <summary>
    /// Gets the expected value: the checksum the data declares, or the expected date or count; <see langword="null"/> when there is none.
    /// </summary>
    public string? Expected { get; }

    /// <summary>
    /// Gets the value found: the checksum computed over the data, or the date or count it holds; <see langword="null"/> when there is none.
    /// </summary>
    public string? Actual { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, OpenUrzednikError.CollectMetadata adds nothing; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[AlgorithmMetadataKey] = Algorithm;
        if (Expected is not null)
            metadata[ExpectedMetadataKey] = Expected;
        if (Actual is not null)
            metadata[ActualMetadataKey] = Actual;
    }

    /// <inheritdoc />
    protected override OpenUrzednikException CreateException()
        => new IntegrityCheckFailedException(Message);
}
