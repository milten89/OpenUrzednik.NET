namespace OpenUrzednik.TestCommon;

/// <summary>
/// Items one side produces and the test takes in order, without polling: a take waits for the next item, and a take of an item already
/// there completes at once. The waits complete asynchronously, so the producer never runs the test's code.
/// </summary>
public sealed class Signals<T>
{
    private readonly object _gate = new();
    private readonly Queue<T> _items = new();
    private readonly Queue<TaskCompletionSource<T>> _waiters = new();

    public int Count
    {
        get
        {
            lock (_gate)
                return _items.Count;
        }
    }

    public void Add(T item)
    {
        TaskCompletionSource<T>? waiter = null;
        lock (_gate)
        {
            if (_waiters.Count > 0)
                waiter = _waiters.Dequeue();
            else
                _items.Enqueue(item);
        }

        waiter?.SetResult(item);
    }

    public Task<T> TakeAsync()
    {
        lock (_gate)
        {
            if (_items.Count > 0)
                return Task.FromResult(_items.Dequeue());

            var waiter = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(waiter);
            return waiter.Task;
        }
    }
}
