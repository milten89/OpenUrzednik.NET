using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed class AccountFormatValidatorTest
{
    [Theory]
    [InlineData("17102055612150976534289857", "17102055612150976534289857")]
    [InlineData("PL17 1020 5561 2150 9765 3428 9857", "17102055612150976534289857")]
    [InlineData("61-1090-1014-0000-0712-1981-2874", "61109010140000071219812874")]
    public void Validate_TwentySixDigits_ReturnsSuccessWhateverTheCheckDigits(string value, string normalized)
    {
        // Arrange: the first is a ministry test account whose NRB check digits are invalid.
        var validator = new AccountFormatValidator("bankAccount", value);

        // Act
        var result = validator.Validate();

        // Assert
        result.IsSuccess.ShouldBeTrue();
        validator.Normalized.ShouldBe(normalized);
    }

    [Theory]
    [InlineData("1710205561215097653428985")]
    [InlineData("171020556121509765342898570")]
    [InlineData("1710205561215097653428985A")]
    public void Validate_NotTwentySixDigits_ReturnsAMaskedValidationError(string value)
    {
        // Act
        var result = new AccountFormatValidator("bankAccount", value).Validate();

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ValidationError<string>>();
        error.Message.ShouldBe("'bankAccount' must be a bank account number of 26 digits (NRB), optionally with the IBAN prefix PL.");
        error.Metadata[ValidationError.RuleNameMetadataKey].ShouldBe("nrb");
        error.Metadata[ValidationError.ValueMetadataKey].ShouldBe(string.Concat(new string('*', value.Length - 4), value.AsSpan(value.Length - 4)));
    }

    [Fact]
    public void Validate_ForeignPrefix_ReturnsAValidationError()
    {
        // Act
        var result = new AccountFormatValidator("bankAccount", "DE17102055612150976534289857").Validate();

        // Assert
        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("'bankAccount' must be a Polish number: the only accepted country prefix is PL.");
    }
}
