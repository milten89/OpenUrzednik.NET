using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What a <see cref="WhiteListFlatFileArchiveContent"/> holds (ADR-0027). The values start at 1, so
/// <see langword="default"/>(<see cref="WhiteListFlatFileArchiveKind"/>) is no kind.
/// </summary>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "The values start at 1 on purpose, as the summary says: default(WhiteListFlatFileArchiveKind) is no kind, and a None member would be a kind no archive has.")]
public enum WhiteListFlatFileArchiveKind
{
    /// <summary>The ministry's <c>.7z</c> archive, as downloaded.</summary>
    MinistryArchive = 1,

    /// <summary>The library's binary day file, the format the download client decodes a day into.</summary>
    Binary = 2,
}
