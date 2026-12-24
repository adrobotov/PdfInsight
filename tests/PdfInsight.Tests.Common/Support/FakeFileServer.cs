using System.Net;
using System.Net.Sockets;

namespace PdfInsight.Tests.Support;

/// <summary>
/// Minimal static file server: answers every request with the configured payload,
/// so URL-based tool tests can download a PDF without touching the network.
/// </summary>
public sealed class FakeFileServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    private FakeFileServer(int port)
    {
        Port = port;
        BaseUrl = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(BaseUrl + "/");
        _listener.Start();
        _loop = Task.Run(LoopAsync);
    }

    public int Port { get; }

    public string BaseUrl { get; }

    /// <summary>Bytes returned for every request.</summary>
    public byte[] Payload { get; set; } = [];

    /// <summary>Status code returned; 200 by default.</summary>
    public int Status { get; set; } = 200;

    /// <summary>When set, the response is a redirect to this location instead of <see cref="Payload"/>.</summary>
    public string? RedirectLocation { get; set; }

    /// <summary>Number of requests served.</summary>
    public int Requests { get; private set; }

    /// <summary>Path of the last request, useful to assert redirect handling.</summary>
    public string? LastPath { get; private set; }

    public static FakeFileServer Start()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        return new FakeFileServer(port);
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

            try
            {
                Requests++;
                LastPath = context.Request.Url?.AbsolutePath;

                var response = context.Response;
                if (RedirectLocation is string location)
                {
                    response.StatusCode = 302;
                    response.RedirectLocation = location;
                    response.Close();
                    continue;
                }

                response.StatusCode = Status;
                response.ContentType = "application/octet-stream";
                response.ContentLength64 = Payload.Length;
                await response.OutputStream.WriteAsync(Payload);
                response.Close();
            }
            catch (Exception)
            {
                // Client disconnected; nothing to report in a test double.
            }
        }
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