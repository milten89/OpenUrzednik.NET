using Shouldly;

namespace OpenUrzednik.Http.Tests.DependencyInjection;

public sealed partial class OptionsValidationTest
{
    [Fact]
    public void Validate_CheckPasses_Succeeds()
    {
        // Arrange
        var options = new TestOptions();
        TestOptions? checkedOptions = null;
        var sut = new DelegateValidation(checking => checkedOptions = checking);

        // Act
        var result = sut.Validate(null, options);

        // Assert
        result.Succeeded.ShouldBeTrue();
        checkedOptions.ShouldBeSameAs(options);
    }

    [Fact]
    public void Validate_CheckThrowsArgumentException_FailsWithItsMessage()
    {
        // Arrange
        var sut = new DelegateValidation(_ => throw new ArgumentException("Invalid API url scheme.", "options"));

        // Act
        var result = sut.Validate("named", new TestOptions());

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldBe(new ArgumentException("Invalid API url scheme.", "options").Message);
    }

    [Fact]
    public void Validate_CheckThrowsArgumentOutOfRangeException_Fails()
    {
        // Arrange
        var sut = new DelegateValidation(_ => throw new ArgumentOutOfRangeException("options", "Timeout must be positive."));

        // Act
        var result = sut.Validate(null, new TestOptions());

        // Assert
        result.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Validate_CheckThrowsOtherException_LetsItThrough()
    {
        // Arrange
        var thrown = new InvalidOperationException("Not an invalid setting.");
        var sut = new DelegateValidation(_ => throw thrown);

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => sut.Validate(null, new TestOptions())).ShouldBeSameAs(thrown);
    }
}
