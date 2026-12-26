using OpenUrzednik.Http.Infrastructure;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

// src/Http/Infrastructure/ResilienceRejection.cs, reached through OpenUrzednik.Http.TestHost: the providers compile it through Http.props and
// the DI packages, which mark the rejections, through src/Http/DependencyInjection/Common/Common.props; the same source, tested once here.
public sealed partial class ResilienceRejectionTest
{
    [Fact]
    public void Create_Rejection_ReturnsHttpRequestExceptionMarkedInData()
    {
        // Arrange
        var rejection = new InvalidOperationException("The circuit is now open.");

        // Act
        var exception = ResilienceRejection.Create(rejection.Message, rejection);

        // Assert
        exception.Message.ShouldBe(rejection.Message);
        exception.InnerException.ShouldBeSameAs(rejection);
        // The key and value are shared between package versions: keep them within a major.
        exception.Data["OpenUrzednik.ResilienceRejected"].ShouldBe(true);
        ResilienceRejection.IsRejection(exception).ShouldBeTrue();
    }
}
