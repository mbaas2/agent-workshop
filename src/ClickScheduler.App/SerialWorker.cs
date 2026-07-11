using System.Collections.Concurrent;

namespace ClickScheduler.App;

internal sealed class SerialWorker<TService> : IAsyncDisposable
    where TService : IDisposable
{
    private readonly BlockingCollection<IWorkItem> _queue = new();
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private int _disposed;

    public SerialWorker(Func<TService> serviceFactory)
    {
        ArgumentNullException.ThrowIfNull(serviceFactory);

        _thread = new Thread(() => Run(serviceFactory))
        {
            IsBackground = true,
            Name = $"{typeof(TService).Name} worker",
        };
        _thread.Start();
    }

    public Task<TResult> Enqueue<TResult>(Func<TService, TResult> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var item = new WorkItem<TResult>(operation);
        try
        {
            _queue.Add(item);
        }
        catch (InvalidOperationException)
        {
            throw new ObjectDisposedException(GetType().Name);
        }

        return item.Task;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _queue.CompleteAdding();
        }

        try
        {
            await _completion.Task.ConfigureAwait(false);
        }
        finally
        {
            _queue.Dispose();
        }
    }

    private void Run(Func<TService> serviceFactory)
    {
        try
        {
            using var service = serviceFactory();
            foreach (var item in _queue.GetConsumingEnumerable())
            {
                item.Execute(service);
            }

            _completion.SetResult();
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _queue.CompleteAdding();
            }

            while (_queue.TryTake(out var item)) item.Fail(ex);
            _completion.SetException(ex);
        }
    }

    private interface IWorkItem
    {
        void Execute(TService service);
        void Fail(Exception exception);
    }

    private sealed class WorkItem<TResult> : IWorkItem
    {
        private readonly Func<TService, TResult> _operation;
        private readonly TaskCompletionSource<TResult> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public WorkItem(Func<TService, TResult> operation) => _operation = operation;

        public Task<TResult> Task => _completion.Task;

        public void Execute(TService service)
        {
            try
            {
                _completion.SetResult(_operation(service));
            }
            catch (Exception ex)
            {
                _completion.SetException(ex);
            }
        }

        public void Fail(Exception exception) => _completion.TrySetException(exception);
    }
}
