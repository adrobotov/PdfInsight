namespace PdfInsight.Core.Rendering;

/// <summary>
/// Global limiter for pdftoppm renders across all operations in the application.
/// Each render spawns an external process, so bounding concurrency prevents CPU/RAM
/// exhaustion when several pages or requests are processed in parallel (CORE-17).
/// </summary>
public sealed class RenderConcurrencyLimiter : IDisposable
{
    private readonly SemaphoreSlim _semaphore;
    private bool _disposed;

    /// <summary>Creates a limiter with the specified maximum concurrency.</summary>
    public RenderConcurrencyLimiter(int maxConcurrency)
    {
        if (maxConcurrency <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxConcurrency), "Max concurrency must be positive.");
        }

        _semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    /// <summary>Acquires a render slot, respecting cancellation.</summary>
    public async Task AcquireAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Releases a render slot.</summary>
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