using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Validation;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Validation;

public sealed class WhiteListFlatFileDateValidatorTest
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    [Theory]
    [InlineData(2026, 12, 14)]
    [InlineData(2026, 12, 13)]
    [InlineData(2026, 11, 1)]
    [InlineData(2001, 1, 1)]
    public void Validate_UpToTomorrow_Succeeds(int year, int month, int day)
    {
        // Arrange
        var sut = new WhiteListFlatFileDateValidator("date", new DateOnly(year, month, day), Today);

        // Act
        var result = sut.Validate();

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Validate_DayAfterTomorrow_ReturnsValidationErrorOfDateTime()
    {
        // Arrange
        var sut = new WhiteListFlatFileDateValidator("date", new DateOnly(2026, 12, 15), Today);

        // Act
        var result = sut.Validate();

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ValidationError<DateTime>>();
        error.Message.ShouldBe("'date' should not be later than tomorrow (2026-12-14, Europe/Warsaw): the ministry publishes a day's flat file the evening before.");
        error.RuleName.ShouldBe("whiteListFlatFileDate");
        error.Name.ShouldBe("date");
        error.Value.ShouldBe(new DateTime(2026, 12, 15));
        error.Value.Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public void Name_Always_IsTheRuleName()
    {
        // Act
        var name = new WhiteListFlatFileDateValidator("date", Today, Today).Name;

        // Assert
        name.ShouldBe("whiteListFlatFileDate");
    }
}
