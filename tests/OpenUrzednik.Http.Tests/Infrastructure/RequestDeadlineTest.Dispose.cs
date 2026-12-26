using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Http.Infrastructure;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class RequestDeadlineTest
{
    [Fact]
    public void Dispose_ThenTheCallerCancels_DoesNotReachTheDisposedSource()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        CancellationToken token;

        // Act: disposed at the end of the block
        using (var deadline = new RequestDeadline(TimeSpan.FromSeconds(30), new FakeTimeProvider(), caller.Token))
            token = deadline.Token;

        // Assert: a registration left behind would cancel the disposed source, which throws from the caller's Cancel
        Should.NotThrow(caller.Cancel);
        token.IsCancellationRequested.ShouldBeFalse();
    }

    [Fact]
    public void Dispose_ThenTheDeadlinePasses_LeavesTheTokenUncancelled()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var timeout = TimeSpan.FromSeconds(30);
        CancellationToken token;

        // Act: disposed at the end of the block, before the deadline
        using (var deadline = new RequestDeadline(timeout, clock, TestContext.Current.CancellationToken))
            token = deadline.Token;
        clock.Advance(timeout);

        // Assert: the deadline stopped with the source
        token.IsCancellationRequested.ShouldBeFalse();
    }

    [Fact]
    public void Dispose_RequestEndsBeforeTheDeadline_DisposesTheTimer()
    {
        // Arrange
        var clock = new CountingTimeProvider();
        var timeout = TimeSpan.FromSeconds(30);
        CancellationToken token;

        // Act: disposed at the end of the block, before the deadline
        using (var deadline = new RequestDeadline(timeout, clock, TestContext.Current.CancellationToken))
            token = deadline.Token;

        // Assert: no timer is left waiting for the deadline
        clock.Created.ShouldBe(1);
        clock.Disposed.ShouldBe(1);
        token.IsCancellationRequested.ShouldBeFalse();
    }

    [Fact]
    public void Dispose_AfterTheDeadline_DisposesTheTimer()
    {
        // Arrange
        var clock = new CountingTimeProvider();
        var timeout = TimeSpan.FromSeconds(30);
        CancellationToken token;

        // Act: disposed at the end of the block, after the deadline cancelled the token
        using (var deadline = new RequestDeadline(timeout, clock, TestContext.Current.CancellationToken))
        {
            clock.Advance(timeout);
            token = deadline.Token;
        }

        // Assert
        token.IsCancellationRequested.ShouldBeTrue();
        clock.Disposed.ShouldBe(1);
    }

    [Fact]
    public void Dispose_WithATimeout_DisposesTheSource()
    {
        // Arrange
        CancellationToken token;

        // Act: disposed at the end of the block
        using (var deadline = new RequestDeadline(TimeSpan.FromSeconds(30), new FakeTimeProvider(), TestContext.Current.CancellationToken))
            token = deadline.Token;

        // Assert: only a disposed source refuses its wait handle
        Should.Throw<ObjectDisposedException>(() => token.WaitHandle);
    }

    [Fact]
    public void Dispose_NoTimeout_LeavesTheCallersTokenAlone()
    {
        // Arrange
        using var caller = new CancellationTokenSource();

        CancellationToken token;

        // Act: disposed at the end of the block
        using (var deadline = new RequestDeadline(null, new FakeTimeProvider(), caller.Token))
            token = deadline.Token;

        // Assert
        Should.NotThrow(caller.Cancel);
        token.IsCancellationRequested.ShouldBeTrue();
    }
}
