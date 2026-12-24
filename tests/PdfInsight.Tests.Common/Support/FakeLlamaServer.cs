using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PdfInsight.Tests.Support;

/// <summary>
/// Minimal stand-in for llama-server: serves <c>/health</c> and an OpenAI-compatible
/// <c>/v1/chat/completions</c>. Lets the VLM code path be tested without a model.
/// </summary>
public sealed class FakeLlamaServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    private FakeLlamaServer(int port)
    {
        Port = port;
        BaseUrl = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(BaseUrl + "/");
        _listener.Start();
        _loop = Task.Run(LoopAsync);
    }

    public int Port { get; }

    public string BaseUrl { get; }

    /// <summary>Text returned as the assistant message.</summary>
    public string Reply { get; set; } = "text";

    /// <summary>When false, <c>/health</c> answers 503.</summary>
    public bool Healthy { get; set; } = true;

    /// <summary>When set, <c>/v1/chat/completions</c> answers with this HTTP status instead of 200.</summary>
    public int? CompletionStatus { get; set; }

    /// <summary>
    /// When non-null, each chat-completion request consumes the next status from this queue.
    /// Once exhausted, the server falls back to <see cref="CompletionStatus"/> or 200.
    /// </summary>
    public Queue<int>? CompletionStatusSequence { get; set; }

    /// <summary>When positive, every response is delayed by this long before being sent.</summary>
    public TimeSpan ResponseDelay { get; set; } = TimeSpan.Zero;

    /// <summary>Value of the <c>finish_reason</c> field in the assistant response.</summary>
    public string FinishReason { get; set; } = "stop";

    /// <summary>
    /// When set, every completion carries this token logprob in
    /// <c>choices[0].logprobs.content</c> (CORE-15). Null omits logprobs.
    /// </summary>
    public double? Logprob { get; set; }

    /// <summary>When set, non-200 chat-completion responses carry this <c>Retry-After</c> seconds value.</summary>
    public int? RetryAfterSeconds { get; set; }

    /// <summary>Number of chat-completion requests served.</summary>
    public int Completions { get; private set; }

    /// <summary>Last request body, useful to assert the image was actually attached.</summary>
    public string LastBody { get; private set; } = string.Empty;

    public static FakeLlamaServer Start()
    {
        // Reserve a free loopback port, then hand it to HttpListener.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        return new FakeLlamaServer(port);
    }

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception) when (_stop.IsCancellationRequested || !_listener.IsListening)
            {
                return;
            }
            catch (HttpListenerException)
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(context));
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var request = context.Request;
            var response = context.Response;

            if (ResponseDelay > TimeSpan.Zero)
            {
                await Task.Delay(ResponseDelay);
            }

            if (request.Url?.AbsolutePath == "/health")
            {
                response.StatusCode = Healthy ? 200 : 503;
                await WriteAsync(response, Healthy ? "{\"status\":\"ok\"}" : "{\"status\":\"loading\"}");
                return;
            }

            if (request.Url?.AbsolutePath == "/v1/chat/completions")
            {
                using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
                LastBody = await reader.ReadToEndAsync();
                Completions++;

                // Determine the response status: sequence first, then fixed status, then 200.
                int? status = CompletionStatusSequence is { Count: > 0 } sequence
                    ? sequence.Dequeue()
                    : CompletionStatus;

                if (status is int statusCode && statusCode != 200)
                {
                    response.StatusCode = statusCode;
                    if (RetryAfterSeconds is int retryAfter)
                    {
                        response.Headers["Retry-After"] = retryAfter.ToString();
                    }

                    await WriteAsync(response, "{\"error\":\"injected\"}");
                    return;
                }

                var choice =
                    "{\"message\":{\"role\":\"assistant\",\"content\":" +
                    System.Text.Json.JsonSerializer.Serialize(Reply) +
                    "},\"finish_reason\":" + System.Text.Json.JsonSerializer.Serialize(FinishReason);

                if (Logprob is double logprob)
                {
                    choice += ",\"logprobs\":{\"content\":[{\"token\":\"" +
                        System.Text.Json.JsonSerializer.Serialize(Reply) +
                        "\",\"logprob\":" +
                        logprob.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                        "}]}";
                }

                choice += "}";
                var payload = "{\"choices\":[" + choice + "]}";
                await WriteAsync(response, payload);
                return;
            }

            response.StatusCode = 404;
            await WriteAsync(response, "{}");
        }
        catch (Exception)
        {
            // Client disconnected; nothing to report in a test double.
        }
    }

    private static async Task WriteAsync(HttpListenerResponse response, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        response.ContentType = "application/json";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
        response.Close();
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_listener.IsListening)
        {
            _listener.Stop();
        }

        _listener.Close();
        try
        {
            await _loop;
        }
        catch (Exception)
        {
            // Shutdown races are expected in a test double.
        }

        _stop.Dispose();
    }
}