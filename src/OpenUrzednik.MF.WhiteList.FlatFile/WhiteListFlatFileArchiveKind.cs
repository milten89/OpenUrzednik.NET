namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What a <see cref="WhiteListFlatFileArchiveContent"/> holds (ADR-0027). The values start at 1, so
/// <see langword="default"/>(<see cref="WhiteListFlatFileArchiveKind"/>) is no kind.
/// </summary>
public enum WhiteListFlatFileArchiveKind
{
    /// <summary>The ministry's <c>.7z</c> archive, as downloaded.</summary>
    MinistryArchive = 1,

    /// <summary>The library's binary day file, the format the download client decodes a day into.</summary>
    Binary = 2,
}
