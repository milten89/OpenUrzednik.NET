using OpenUrzednik.Core;
using OpenUrzednik.Identifiers;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// Validates only the format of a bank account number for the flat file (ADR-0027): 26 digits after the shared normalization (spaces,
/// hyphens and the IBAN prefix <c>PL</c> removed), without the NRB check digits. The ministry's own test pairs and the sample accounts of
/// its specification fail the check digits but are on the list, so a mistyped account isn't an error here: it just isn't found.
/// </summary>
internal sealed class AccountFormatValidator(string propertyName, string value) : IdentifierValidator(propertyName, value, countryPrefix: "PL")
{
    /// <inheritdoc />
    public override string Name => "nrb";

    /// <inheritdoc />
    protected override string Format => "a bank account number of 26 digits (NRB), optionally with the IBAN prefix PL";

    /// <inheritdoc />
    protected override bool HasValidLength(int length) => length == 26;

    /// <inheritdoc />
    protected override OpenUrzednikResult ValidateDigits(string digits) => OpenUrzednikResult.Success();
}
