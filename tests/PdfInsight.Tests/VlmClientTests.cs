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
    public async Task Extract_throws_when_server_returns_an_error_status()
    {
        _server.CompletionStatus = 500;

        await Assert.ThrowsAsync<VlmUnavailableException>(() => Client().ExtractAsync([1], "x"));
    }
}
