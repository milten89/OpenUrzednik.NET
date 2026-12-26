using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Time.Testing;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class RequestDeadlineTest
{
    // A FakeTimeProvider that counts the timers it created and how many of them were disposed.
    private sealed class CountingTimeProvider : TimeProvider
    {
        private readonly FakeTimeProvider _clock = new();

        public int Created { get; private set; }

        public int Disposed { get; private set; }

        public void Advance(TimeSpan delta) => _clock.Advance(delta);

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The CountingTimer returned to the caller owns the fake clock's timer and disposes it.")]
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Created++;
            return new CountingTimer(_clock.CreateTimer(callback, state, dueTime, period), this);
        }

        private sealed class CountingTimer(ITimer inner, CountingTimeProvider owner) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(dueTime, period);

            [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "CreateTimer hands this wrapper the only reference to the fake clock's timer: the wrapper owns it.")]
            public void Dispose()
            {
                owner.Disposed++;
                inner.Dispose();
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return default;
            }
        }
    }
}
