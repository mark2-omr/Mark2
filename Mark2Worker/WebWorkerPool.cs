using Microsoft.JSInterop;

namespace Mark2Worker;

// Runs [JSExport] methods on several web workers in parallel.
// Each call takes an idle worker, and waits for one when all of them are busy.
// The workers start in the background, and calls can be made as soon as the first one has started.
public sealed class WebWorkerPool : IAsyncDisposable
{
    // The number of workers that start at the same time after the first one
    private const int StartupParallelism = 2;

    // Blazor WebAssembly runs .NET on a single thread, so the collections need no lock
    private readonly IJSRuntime jsRuntime;
    private readonly Action? statusChanged;
    private readonly List<WebWorkerClient> workers = [];
    private readonly Queue<WebWorkerClient> idleWorkers = new();
    private readonly SemaphoreSlim available = new(0);
    private readonly CancellationTokenSource disposed = new();
    private readonly TaskCompletionSource firstWorkerStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IJSObjectReference? abortController;

    // The number of workers that have started. It may stay below RequestedSize when some of them fail to start.
    public int Size => workers.Count;
    public int RequestedSize { get; }

    // Whether workers are still being added
    public bool IsStarting { get; private set; } = true;

    // Completes when calls can be made, and fails when no worker can start
    public Task FirstWorkerStarted => firstWorkerStarted.Task;

    // Each worker starts its own .NET runtime, which takes time and memory.
    // statusChanged is called when Size or IsStarting has changed.
    public WebWorkerPool(IJSRuntime jsRuntime, int size, Action? statusChanged = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

        this.jsRuntime = jsRuntime;
        this.statusChanged = statusChanged;
        RequestedSize = size;
        _ = StartWorkersAsync();
    }

    // The number of logical processors of the device (navigator.hardwareConcurrency)
    public static async Task<int> GetHardwareConcurrencyAsync(IJSRuntime jsRuntime, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var module = await jsRuntime.InvokeAsync<IJSObjectReference>(
                "import", cancellationToken, "./_content/Mark2Worker/dotnet-web-worker-client.js");
            return await module.InvokeAsync<int>("hardwareConcurrency", cancellationToken);
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException($"Unable to get the number of logical processors: {ex.Message}", ex);
        }
    }

    private async Task StartWorkersAsync()
    {
        try
        {
            abortController = await jsRuntime.InvokeConstructorAsync("AbortController");

            // The first worker starts alone, so that the runtime files are in the cache before the
            // others need them. When it cannot start, the others would fail the same way.
            await AddWorkerAsync(await CreateWorkerAsync());
        }
        catch (Exception ex)
        {
            IsStarting = false;
            firstWorkerStarted.SetException(ex);
            statusChanged?.Invoke();
            return;
        }
        firstWorkerStarted.SetResult();

        // When the browser does not keep dotnet.native.wasm (tens of MB with AOT) in its cache, each of
        // the others downloads it again. Only a few start at the same time, so that they do not share a
        // slow connection until all of them time out.
        int remaining = RequestedSize - 1;
        async Task StartRemainingWorkers()
        {
            while (remaining > 0 && !disposed.IsCancellationRequested)
            {
                remaining--;
                await TryAddWorkerAsync();
            }
        }
        await Task.WhenAll(Enumerable.Range(0, StartupParallelism).Select(_ => StartRemainingWorkers()));

        IsStarting = false;
        statusChanged?.Invoke();
    }

    // Leaves out a worker that still fails after retrying, instead of failing the whole pool
    private async Task TryAddWorkerAsync()
    {
        try
        {
            await AddWorkerAsync(await CreateWorkerAsync());
        }
        catch (OperationCanceledException)
        {
            // The pool was disposed
        }
        catch (InvalidOperationException ex)
        {
            if (!disposed.IsCancellationRequested)
            {
                Console.WriteLine($"A worker failed to start and is left out of the pool: {ex.Message}");
            }
        }
    }

    private async Task AddWorkerAsync(WebWorkerClient worker)
    {
        // Do not leave a worker running when the pool was disposed while it was starting
        if (disposed.IsCancellationRequested)
        {
            await worker.DisposeAsync();
            throw new OperationCanceledException(disposed.Token);
        }

        workers.Add(worker);
        idleWorkers.Enqueue(worker);
        available.Release();
        statusChanged?.Invoke();
    }

    // The runtime retries a failed download only within about 100 ms, so retry the whole startup
    // after waiting long enough for a temporary network error or lack of resources to go away
    private async Task<WebWorkerClient> CreateWorkerAsync()
    {
        const int maxAttempts = 3;
        for (int attempt = 1; ; attempt++)
        {
            disposed.Token.ThrowIfCancellationRequested();
            try
            {
                return await WebWorkerClient.CreateAsync(jsRuntime, abortController: abortController);
            }
            catch (InvalidOperationException) when (attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt), disposed.Token);
            }
        }
    }

    public async Task<TResult> InvokeAsync<TResult>(string method, object[] args, CancellationToken cancellationToken = default)
    {
        // No worker becomes available after the pool is disposed
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, disposed.Token);
        await available.WaitAsync(waiting.Token);
        var worker = idleWorkers.Dequeue();
        try
        {
            return await worker.InvokeAsync<TResult>(method, args, cancellationToken: cancellationToken);
        }
        finally
        {
            idleWorkers.Enqueue(worker);
            available.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        disposed.Cancel();

        // Stop the workers that are still starting
        if (abortController != null)
        {
            try
            {
                await abortController.InvokeVoidAsync("abort");
            }
            catch (JSDisconnectedException)
            {
                // JS interop disconnected, the workers are already gone
            }
            await abortController.DisposeAsync();
        }

        foreach (var worker in workers)
        {
            await worker.DisposeAsync();
        }
    }
}
