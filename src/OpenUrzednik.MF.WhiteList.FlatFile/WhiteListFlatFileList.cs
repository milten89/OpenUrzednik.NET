namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A list of the flat file (ADR-0027): the hashes of active VAT taxpayers or of those exempt from VAT.
/// </summary>
public enum WhiteListFlatFileList
{
    /// <summary>No list, e.g. a lookup that matched nothing. It is <see langword="default"/>(<see cref="WhiteListFlatFileList"/>).</summary>
    None = 0,

    /// <summary>The hashes of active VAT taxpayers (<c>skrotyPodatnikowCzynnych</c>).</summary>
    Active = 1,

    /// <summary>The hashes of VAT taxpayers exempt from VAT (<c>skrotyPodatnikowZwolnionych</c>).</summary>
    Exempt = 2,
}
