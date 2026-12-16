using System.Collections.Concurrent;

namespace Orb;

internal sealed class UiDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private Action? _wake;

    public void Attach(Action wake) => _wake = wake;

    public bool IsUiThread => Environment.CurrentManagedThreadId == _threadId;

    public void Post(Action action)
    {
        _queue.Enqueue(action);
        _wake?.Invoke();
    }

    public void Drain()
    {
        while (_queue.TryDequeue(out var action))
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error("dispatch", ex);
            }
        }
    }
}
