using Bogus;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Telemetry;

public partial class IOpenUrzednikSpanExtensionsTest
{
    [Fact]
    public void RecordError_NullSpan_ThrowsArgumentNullException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var error = Substitute.For<OpenUrzednikError>(faker.Random.String2(10), faker.Lorem.Sentence());

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => ((IOpenUrzednikSpan)null!).RecordError(error));

        // Assert
        exception.ParamName.ShouldBe("span");
    }

    [Fact]
    public void RecordError_NullErrorOnASpanNotRecording_ThrowsArgumentNullException()
    {
        // Arrange
        var span = Substitute.For<IOpenUrzednikSpan>();
        span.IsRecording.Returns(false);

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => span.RecordError(null!));

        // Assert
        exception.ParamName.ShouldBe("error");
    }

    [Fact]
    public void RecordError_WhenNotRecording_DoesNothing()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var span = Substitute.For<IOpenUrzednikSpan>();
        span.IsRecording.Returns(false);
        var error = Substitute.For<OpenUrzednikError>(faker.Random.String2(10), faker.Lorem.Sentence());

        // Act
        span.RecordError(error);

        // Assert
        _ = error.DidNotReceive().Code;
        _ = error.DidNotReceive().Message;
        span.DidNotReceiveWithAnyArgs().SetTag<string>(default!, default!);
        span.DidNotReceiveWithAnyArgs().SetStatus(default);
    }

    [Fact]
    public void RecordError_WhenRecording_SetsErrorCodeTagAndStatus()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var code = faker.Random.String2(10);
        var message = faker.Lorem.Sentence();
        var span = Substitute.For<IOpenUrzednikSpan>();
        span.IsRecording.Returns(true);
        var error = Substitute.For<OpenUrzednikError>(code, message);

        // Act
        span.RecordError(error);

        // Assert
        _ = error.Received(1).Code;
        _ = error.Received(1).Message;
        span.Received(1).SetTag("error.type", code);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, message);
    }
}
