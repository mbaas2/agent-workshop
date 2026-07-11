using System.Collections.Concurrent;
using Xunit;

namespace ClickScheduler.App.Tests;

public sealed class SerialWorkerTests
{
    [Fact]
    public async Task Enqueue_returns_before_a_blocking_operation_finishes()
    {
        using var release = new ManualResetEventSlim();
        await using var worker = new SerialWorker<ThreadRecordingService>(() => new ThreadRecordingService());
        var enqueueThreadId = 0;

        var enqueueCall = Task.Factory.StartNew(() =>
        {
            enqueueThreadId = Environment.CurrentManagedThreadId;
            return worker.Enqueue(service =>
            {
                service.OperationThreadId = Environment.CurrentManagedThreadId;
                release.Wait();
                return service.OperationThreadId;
            });
        });

        Task<int>? operation = null;
        try
        {
            var completed = await Task.WhenAny(enqueueCall, Task.Delay(TimeSpan.FromSeconds(2)));
            Assert.Same(enqueueCall, completed);

            operation = await enqueueCall;
            Assert.False(operation.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        var operationThreadId = await operation.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotEqual(enqueueThreadId, operationThreadId);
    }

    [Fact]
    public async Task Enqueue_runs_operations_one_at_a_time_in_submission_order()
    {
        using var firstStarted = new ManualResetEventSlim();
        using var releaseFirst = new ManualResetEventSlim();
        using var secondStarted = new ManualResetEventSlim();
        var events = new ConcurrentQueue<int>();
        await using var worker = new SerialWorker<ThreadRecordingService>(() => new ThreadRecordingService());

        var first = worker.Enqueue(service =>
        {
            events.Enqueue(1);
            firstStarted.Set();
            releaseFirst.Wait();
            events.Enqueue(2);
            return service;
        });
        Assert.True(firstStarted.Wait(TimeSpan.FromSeconds(2)));

        var second = worker.Enqueue(service =>
        {
            events.Enqueue(3);
            secondStarted.Set();
            return service;
        });

        Assert.False(secondStarted.Wait(TimeSpan.FromMilliseconds(100)));
        releaseFirst.Set();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(new[] { 1, 2, 3 }, events);
    }

    [Fact]
    public async Task Worker_creates_uses_and_disposes_its_service_on_one_background_thread()
    {
        var state = new ServiceThreadState();
        var callingThreadId = Environment.CurrentManagedThreadId;
        var worker = new SerialWorker<ThreadRecordingService>(() => new ThreadRecordingService(state));

        var operationThreadId = await worker.Enqueue(
            service => service.OperationThreadId = Environment.CurrentManagedThreadId);
        await worker.DisposeAsync();

        Assert.NotEqual(callingThreadId, operationThreadId);
        Assert.Equal(state.CreatedThreadId, operationThreadId);
        Assert.Equal(state.CreatedThreadId, state.DisposedThreadId);
    }

    private sealed class ServiceThreadState
    {
        public int CreatedThreadId { get; set; }
        public int DisposedThreadId { get; set; }
    }

    private sealed class ThreadRecordingService : IDisposable
    {
        private readonly ServiceThreadState? _state;

        public ThreadRecordingService(ServiceThreadState? state = null)
        {
            _state = state;
            if (_state is not null) _state.CreatedThreadId = Environment.CurrentManagedThreadId;
        }

        public int OperationThreadId { get; set; }

        public void Dispose()
        {
            if (_state is not null) _state.DisposedThreadId = Environment.CurrentManagedThreadId;
        }
    }
}
