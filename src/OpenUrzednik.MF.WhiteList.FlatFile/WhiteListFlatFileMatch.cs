namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The answer of one lookup in a hot store (<see cref="IWhiteListFlatFileStore.FindAsync"/>, ADR-0027): the list that holds the lowest
/// matching candidate and its position among the candidates, or <see cref="None"/>.
/// </summary>
/// <remarks><see langword="default"/>(<see cref="WhiteListFlatFileMatch"/>) is <see cref="None"/>.</remarks>
public readonly struct WhiteListFlatFileMatch : IEquatable<WhiteListFlatFileMatch>
{
    private WhiteListFlatFileMatch(WhiteListFlatFileList list, int candidateIndex)
    {
        List = list;
        CandidateIndex = candidateIndex;
    }

    /// <summary>Gets the answer of a lookup that matched no candidate: <see cref="List"/> is <see cref="WhiteListFlatFileList.None"/>.</summary>
    public static WhiteListFlatFileMatch None => default;

    /// <summary>Gets the list that holds the matching candidate, or <see cref="WhiteListFlatFileList.None"/>.</summary>
    public WhiteListFlatFileList List { get; }

    /// <summary>Gets the position of the matching candidate in the lookup's list of hashes; 0 when nothing matched.</summary>
    public int CandidateIndex { get; }

    /// <summary>A match in the list of active VAT taxpayers.</summary>
    /// <param name="candidateIndex">The position of the matching candidate in the lookup's list of hashes.</param>
    /// <returns>The match.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="candidateIndex"/> is negative.</exception>
    public static WhiteListFlatFileMatch Active(int candidateIndex) => Create(WhiteListFlatFileList.Active, candidateIndex);

    /// <summary>A match in the list of VAT taxpayers exempt from VAT.</summary>
    /// <param name="candidateIndex">The position of the matching candidate in the lookup's list of hashes.</param>
    /// <returns>The match.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="candidateIndex"/> is negative.</exception>
    public static WhiteListFlatFileMatch Exempt(int candidateIndex) => Create(WhiteListFlatFileList.Exempt, candidateIndex);

    /// <summary>Indicates whether both answers have the same list and candidate.</summary>
    /// <param name="other">The answer to compare with.</param>
    /// <returns><see langword="true"/> when <see cref="List"/> and <see cref="CandidateIndex"/> are equal.</returns>
    public bool Equals(WhiteListFlatFileMatch other) => List == other.List && CandidateIndex == other.CandidateIndex;

    /// <inheritdoc />
    // A type check and a cast, not a pattern variable, so mutation testing can compile every mutant (ADR-0028, /stryker section 5).
    public override bool Equals(object? obj) => obj is WhiteListFlatFileMatch && Equals((WhiteListFlatFileMatch)obj);

    /// <inheritdoc />
    public override int GetHashCode() => (List, CandidateIndex).GetHashCode();

    /// <summary>Returns the list and the candidate's position, e.g. <c>Active (candidate 0)</c>.</summary>
    /// <returns>The answer as text; it holds no hash.</returns>
    public override string ToString()
        => List == WhiteListFlatFileList.None ? "None" : List + " (candidate " + CandidateIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";

    /// <summary>Indicates whether both answers have the same list and candidate.</summary>
    /// <param name="left">The first answer.</param>
    /// <param name="right">The second answer.</param>
    /// <returns><see langword="true"/> when both are equal.</returns>
    public static bool operator ==(WhiteListFlatFileMatch left, WhiteListFlatFileMatch right) => left.Equals(right);

    /// <summary>Indicates whether the answers differ in their list or candidate.</summary>
    /// <param name="left">The first answer.</param>
    /// <param name="right">The second answer.</param>
    /// <returns><see langword="true"/> when they differ.</returns>
    public static bool operator !=(WhiteListFlatFileMatch left, WhiteListFlatFileMatch right) => !left.Equals(right);

    private static WhiteListFlatFileMatch Create(WhiteListFlatFileList list, int candidateIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(candidateIndex);

        return new WhiteListFlatFileMatch(list, candidateIndex);
    }
}
