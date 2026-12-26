using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Http.Infrastructure;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class RequestDeadlineTest
{
    [Fact]
    public void Ctor_NoTimeout_RunsOnTheCallersToken()
    {
        // Arrange
        using var caller = new CancellationTokenSource();

        // Act
        using var deadline = new RequestDeadline(null, new FakeTimeProvider(), caller.Token);

        // Assert
        deadline.Token.ShouldBe(caller.Token);
    }

    [Fact]
    public void Ctor_Timeout_CancelsWhenTheDeadlinePassesOnTheClock()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var timeout = TimeSpan.FromSeconds(30);

        // Act
        using var deadline = new RequestDeadline(timeout, clock, TestContext.Current.CancellationToken);
        clock.Advance(timeout - TimeSpan.FromTicks(1));
        var beforeTheDeadline = deadline.Token.IsCancellationRequested;
        clock.Advance(TimeSpan.FromTicks(1));

        // Assert
        beforeTheDeadline.ShouldBeFalse();
        deadline.Token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public async Task Ctor_Timeout_CancelsWhenTheCallerCancels()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        using var deadline = new RequestDeadline(TimeSpan.FromSeconds(30), new FakeTimeProvider(), caller.Token);

        // Act
        await caller.CancelAsync();

        // Assert
        deadline.Token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public void Ctor_TimeoutAndCancelledCaller_StartsCancelled()
    {
        // Act
        using var deadline = new RequestDeadline(TimeSpan.FromSeconds(30), new FakeTimeProvider(), new CancellationToken(canceled: true));

        // Assert
        deadline.Token.IsCancellationRequested.ShouldBeTrue();
    }
}
