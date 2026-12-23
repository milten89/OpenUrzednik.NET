namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What a hot store keeps with a day besides its hashes (ADR-0027): the date, the number of rounds, the masks and the counts. The
/// verifier reads it from the store before a check, so a check in another process gets it from the store too.
/// </summary>
/// <param name="Date">The day of the file (midnight, <see cref="DateTimeKind.Unspecified"/> in the built-in stores).</param>
/// <param name="TransformationCount">The number of SHA-512 rounds of each hash chain (<c>liczbaTransformacji</c>).</param>
/// <param name="Masks">The masks of virtual accounts, 26 characters each (digits, <c>X</c> and <c>Y</c>), in the file's order; not
/// personal data.</param>
/// <param name="ActiveCount">The number of hashes of active VAT taxpayers.</param>
/// <param name="ExemptCount">The number of hashes of VAT taxpayers exempt from VAT.</param>
/// <remarks>Two infos are equal when their values and their masks, in order, are equal.</remarks>
public sealed record WhiteListFlatFileDayInfo(DateTime Date, int TransformationCount, IReadOnlyList<string> Masks, long ActiveCount, long ExemptCount)
{
    /// <summary>Gets the masks of virtual accounts, in the file's order.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public IReadOnlyList<string> Masks { get; init; } = Masks ?? throw new ArgumentNullException(nameof(Masks));

    /// <summary>Indicates whether both infos have the same values and the same masks in the same order.</summary>
    /// <param name="other">The info to compare with.</param>
    /// <returns><see langword="true"/> when every value and every mask is equal.</returns>
    public bool Equals(WhiteListFlatFileDayInfo? other)
        => other is not null
           && Date == other.Date
           && TransformationCount == other.TransformationCount
           && ActiveCount == other.ActiveCount
           && ExemptCount == other.ExemptCount
           && Masks.SequenceEqual(other.Masks, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => (Date, TransformationCount, ActiveCount, ExemptCount, Masks.Count).GetHashCode();
}
