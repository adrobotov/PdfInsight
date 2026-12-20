namespace PdfInsight.Core.Vlm;

/// <summary>
/// Global limiter for VLM requests across all operations in the application.
/// Prevents CPU/RAM exhaustion by limiting concurrent VLM requests.
/// </summary>
public sealed class VlmConcurrencyLimiter : IDisposable
{
    private readonly SemaphoreSlim _semaphore;
    private bool _disposed;

    /// <summary>
    /// Creates a new limiter with the specified maximum concurrency.
    /// </summary>
    /// <param name="maxConcurrency">Maximum number of concurrent VLM requests.</param>
    public VlmConcurrencyLimiter(int maxConcurrency)
    {
        if (maxConcurrency <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxConcurrency), "Max concurrency must be positive.");
        }

        _semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    /// <summary>
    /// Acquires the limiter asynchronously, respecting cancellation.
    /// </summary>
    public async Task AcquireAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases the limiter.
    /// </summary>
    public void Release()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _semaphore.Release();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _semaphore.Dispose();
        }
    }
}