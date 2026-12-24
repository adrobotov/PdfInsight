using PdfInsight.Core.Vlm;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// Exercises <see cref="VlmClient"/> against a fake llama-server, covering the
/// health probe, the chat-completion round-trip (image + instruction actually sent)
/// and error surfacing.
/// </summary>
public class VlmClientTests : IAsyncLifetime
{
    private FakeLlamaServer _server = null!;

    public Task InitializeAsync()
    {
        _server = FakeLlamaServer.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _server.DisposeAsync();

    private VlmClient Client() =>
        new(new HttpClient { BaseAddress = new Uri(_server.BaseUrl) }, new VlmOptions { BaseUrl = _server.BaseUrl });

    [Fact]
    public async Task Is_available_true_when_health_is_ok()
    {
        _server.Healthy = true;

        Assert.True(await Client().IsAvailableAsync());
    }

    [Fact]
    public async Task Is_available_false_when_health_is_down()
    {
        _server.Healthy = false;

        Assert.False(await Client().IsAvailableAsync());
    }

    [Fact]
    public async Task Is_available_false_when_server_is_unreachable()
    {
        // Point at a port with nothing listening.
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var deadPort = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{deadPort}") },
            new VlmOptions { BaseUrl = $"http://127.0.0.1:{deadPort}" });

        Assert.False(await client.IsAvailableAsync());
    }

    [Fact]
    public async Task Is_available_gives_up_after_health_timeout()
    {
        // Wide margins on purpose: under a loaded CI runner the timer-queue can
        // delay the probe's deadline by seconds. The server delay must stay far
        // above the health timeout, and the outer guard far above both, so the
        // outcome does not depend on timer precision.
        _server.ResponseDelay = TimeSpan.FromSeconds(20);
        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, TimeoutSeconds = 600, HealthTimeoutSeconds = 1 });

        var probe = client.IsAvailableAsync();
        var completed = await Task.WhenAny(probe, Task.Delay(TimeSpan.FromSeconds(8)));

        Assert.Same(probe, completed);
        Assert.False(await probe);
    }

    [Fact]
    public async Task Extract_returns_the_assistant_message()
    {
        _server.Reply = "Recovered text from the scan.";

        var result = await Client().ExtractAsync([1, 2, 3], "Read this");

        Assert.Equal("Recovered text from the scan.", result);
    }

    [Fact]
    public async Task Extract_sends_the_png_and_instruction_to_the_model()
    {
        _server.Reply = "ok";
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47 }; // PNG signature + a byte

        await Client().ExtractAsync(png, "Extract the total");

        Assert.Equal(1, _server.Completions);
        Assert.Contains("data:image/png;base64,", _server.LastBody);
        Assert.Contains("Extract the total", _server.LastBody);
    }

    [Fact]
    public async Task Extract_sends_the_system_role_with_every_request()
    {
        _server.Reply = "ok";

        await Client().ExtractAsync([1, 2, 3], "Extract the total");

        Assert.Contains("\"role\":\"system\"", _server.LastBody);
        // The system role text is JSON-escaped (apostrophes become \u0027), so match a
        // fragment without special characters.
        Assert.Contains("You are a precise OCR engine", _server.LastBody);
    }

    [Fact]
    public async Task Extract_retries_on_transient_error()
    {
        // First request returns 503 (transient), second returns 200.
        // The client must retry and succeed on the second attempt.
        _server.Reply = "recovered after retry";
        _server.CompletionStatusSequence = new Queue<int>([503, 200]);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, MaxAttempts = 3, RetryDelayMs = 0 });

        var result = await client.ExtractAsync([1, 2, 3], "Read this");

        Assert.Equal("recovered after retry", result);
        Assert.Equal(2, _server.Completions);
    }

    [Fact]
    public async Task Extract_gives_up_after_max_attempts()
    {
        // All requests return 503; the client must exhaust MaxAttempts and throw.
        _server.CompletionStatusSequence = new Queue<int>([503, 503, 503]);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, MaxAttempts = 3, RetryDelayMs = 0 });

        await Assert.ThrowsAsync<VlmUnavailableException>(() => client.ExtractAsync([1], "x"));
        Assert.Equal(3, _server.Completions);
    }

    [Fact]
    public async Task Extract_does_not_retry_on_4xx()
    {
        // 4xx is a client error, not transient; the client must not retry.
        _server.CompletionStatusSequence = new Queue<int>([400, 200]);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, MaxAttempts = 3, RetryDelayMs = 0 });

        await Assert.ThrowsAsync<VlmUnavailableException>(() => client.ExtractAsync([1], "x"));
        Assert.Equal(1, _server.Completions);
    }

    [Fact]
    public async Task Extract_retries_with_exponential_backoff()
    {
        // All attempts return 503; the client must space them exponentially
        // (50 ms + 100 ms = 150 ms minimum, jitter only adds).
        _server.CompletionStatusSequence = new Queue<int>([503, 503, 503]);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions
            {
                BaseUrl = _server.BaseUrl,
                MaxAttempts = 3,
                RetryDelayMs = 50,
                RetryMaxDelayMs = 1000,
            });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAsync<VlmUnavailableException>(() => client.ExtractAsync([1], "x"));
        watch.Stop();

        Assert.True(
            watch.ElapsedMilliseconds >= 150,
            $"expected backoff >= 150 ms, got {watch.ElapsedMilliseconds} ms");
        Assert.Equal(3, _server.Completions);
    }

    [Fact]
    public async Task Extract_honors_retry_after_header()
    {
        // A 503 with Retry-After: 1 must be waited out even though RetryDelayMs is 0.
        _server.Reply = "recovered";
        _server.CompletionStatusSequence = new Queue<int>([503, 200]);
        _server.RetryAfterSeconds = 1;

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions
            {
                BaseUrl = _server.BaseUrl,
                MaxAttempts = 3,
                RetryDelayMs = 0,
                RetryMaxDelayMs = 5000,
            });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = await client.ExtractAsync([1], "x");
        watch.Stop();

        Assert.Equal("recovered", result);
        Assert.True(
            watch.ElapsedMilliseconds >= 900,
            $"expected Retry-After wait >= 900 ms, got {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Extract_fails_when_finish_reason_is_length()
    {
        // finish_reason=length means the answer was cut off by max_tokens; returning it
        // as a complete page would silently corrupt the result.
        _server.FinishReason = "length";

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, MaxTokens = 64 });

        var ex = await Assert.ThrowsAsync<VlmUnavailableException>(() => client.ExtractAsync([1], "x"));

        Assert.Contains("max_tokens", ex.Message);
        Assert.Equal(1, _server.Completions); // a truncated answer is not retried
    }

    [Fact]
    public async Task Extract_enforces_max_response_body_size()
    {
        // The client must reject responses larger than MaxResponseBodyBytes.
        _server.Reply = new string('x', 100);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, MaxResponseBodyBytes = 10 });

        await Assert.ThrowsAsync<VlmUnavailableException>(() => client.ExtractAsync([1], "x"));
    }

    [Fact]
    public void Client_applies_its_own_timeout_from_options()
    {
        // The timeout must live with the client so manual composition roots do not
        // silently fall back to the 100 s HttpClient default.
        using var http = new HttpClient();
        _ = new VlmClient(http, new VlmOptions { TimeoutSeconds = 42 });

        Assert.Equal(TimeSpan.FromSeconds(42), http.Timeout);
    }

    [Fact]
    public async Task Is_available_propagates_caller_cancellation()
    {
        _server.Healthy = true;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // A caller cancellation must surface as cancellation, not as "server down".
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Client().IsAvailableAsync(cts.Token));
    }

    [Fact]
    public async Task Extract_throws_timeout_when_server_is_slow()
    {
        _server.Reply = "too late";
        _server.ResponseDelay = TimeSpan.FromSeconds(3);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, TimeoutSeconds = 1 });

        await Assert.ThrowsAsync<TimeoutException>(() => client.ExtractAsync([1], "x"));
    }

    [Fact]
    public async Task Extract_propagates_caller_cancellation()
    {
        _server.Reply = "ok";
        _server.ResponseDelay = TimeSpan.FromSeconds(3);

        var client = new VlmClient(
            new HttpClient { BaseAddress = new Uri(_server.BaseUrl) },
            new VlmOptions { BaseUrl = _server.BaseUrl, TimeoutSeconds = 30 });

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        // Caller cancels before the slow server responds; this must surface as
        // cancellation, not as a timeout.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.ExtractAsync([1], "x", cts.Token));
    }
}
