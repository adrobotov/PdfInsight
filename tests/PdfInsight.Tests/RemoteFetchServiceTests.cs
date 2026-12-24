using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Fetch;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for the URL download path: bounded size, timeout, private-address
/// rejection and redirect handling.
/// </summary>
public class RemoteFetchServiceTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"pdfinsight-fetch-{Guid.NewGuid():N}");

    public RemoteFetchServiceTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    private RemoteFetchService CreateService(
        HttpMessageHandler handler,
        FetchOptions? options = null) =>
        new(
            new HttpClient(handler),
            Options.Create(options ?? new FetchOptions { Directory = _root }),
            NullLogger<RemoteFetchService>.Instance);

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class DelayHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return Ok([1]);
        }
    }

    private static HttpResponseMessage Ok(byte[] payload) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };

    [Fact]
    public async Task Fetch_saves_the_payload_to_a_temp_file()
    {
        var payload = "PDF-1.4 fake content"u8.ToArray();
        var service = CreateService(
            new StubHandler(_ => Ok(payload)),
            new FetchOptions { Directory = _root });

        var path = await service.FetchAsync("https://example.com/book.pdf");

        Assert.True(File.Exists(path));
        Assert.Equal(payload, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Fetch_rejects_files_over_the_size_limit()
    {
        var service = CreateService(
            new StubHandler(_ => Ok(new byte[200])),
            new FetchOptions { Directory = _root, MaxSizeMb = 0 });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.FetchAsync("https://example.com/big.pdf"));
    }

    [Theory]
    [InlineData("http://127.0.0.1/x.pdf")]
    [InlineData("http://localhost/x.pdf")]
    [InlineData("http://10.0.0.5/x.pdf")]
    [InlineData("http://192.168.1.10/x.pdf")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    public async Task Fetch_rejects_private_addresses(string url)
    {
        var service = CreateService(new StubHandler(_ => Ok([1, 2, 3])));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.FetchAsync(url));
        Assert.Contains("private", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Fetch_allows_private_addresses_when_configured()
    {
        var payload = "local"u8.ToArray();
        var service = CreateService(
            new StubHandler(_ => Ok(payload)),
            new FetchOptions { Directory = _root, AllowPrivateNetworks = true });

        var path = await service.FetchAsync("http://127.0.0.1:8080/local.pdf");

        Assert.Equal(payload, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Fetch_follows_redirects_up_to_the_limit()
    {
        var payload = "final"u8.ToArray();
        var requests = 0;
        var service = CreateService(
            new StubHandler(request =>
            {
                requests++;
                return requests == 1
                    ? new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://example.com/final.pdf") } }
                    : Ok(payload);
            }),
            new FetchOptions { Directory = _root });

        var path = await service.FetchAsync("https://example.com/first.pdf");

        Assert.Equal(2, requests);
        Assert.Equal(payload, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Fetch_rejects_non_http_schemes()
    {
        var service = CreateService(new StubHandler(_ => Ok([1])));

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.FetchAsync("file:///etc/passwd"));
    }

    [Fact]
    public async Task Fetch_times_out_when_the_server_never_responds()
    {
        var service = CreateService(
            new DelayHandler(),
            new FetchOptions { Directory = _root, TimeoutSeconds = 1 });

        await Assert.ThrowsAsync<TimeoutException>(
            () => service.FetchAsync("https://example.com/slow.pdf"));
    }

    [Fact]
    public async Task Fetch_reuses_a_fresh_download_for_the_same_url()
    {
        var payload = "cached"u8.ToArray();
        var requests = 0;
        var service = CreateService(
            new StubHandler(_ =>
            {
                requests++;
                return Ok(payload);
            }),
            new FetchOptions { Directory = _root, TtlHours = 24 });

        var first = await service.FetchAsync("https://example.com/book.pdf");
        var second = await service.FetchAsync("https://example.com/book.pdf");

        Assert.Equal(first, second);
        Assert.Equal(1, requests);
        Assert.Equal(payload, await File.ReadAllBytesAsync(second));
    }

    [Fact]
    public async Task Fetch_redownloads_when_the_ttl_is_zero()
    {
        var requests = 0;
        var service = CreateService(
            new StubHandler(_ =>
            {
                requests++;
                return Ok([(byte)requests]);
            }),
            new FetchOptions { Directory = _root, TtlHours = 0 });

        var first = await service.FetchAsync("https://example.com/book.pdf");
        var second = await service.FetchAsync("https://example.com/book.pdf");

        Assert.Equal(first, second);
        Assert.Equal(2, requests);
        Assert.Equal([2], await File.ReadAllBytesAsync(second));
    }

    [Fact]
    public async Task Fetch_keeps_distinct_files_for_urls_with_the_same_last_segment()
    {
        var service = CreateService(
            new StubHandler(_ => Ok([1])),
            new FetchOptions { Directory = _root });

        var first = await service.FetchAsync("https://example.com/a/book.pdf");
        var second = await service.FetchAsync("https://example.com/b/book.pdf");

        Assert.NotEqual(first, second);
        Assert.StartsWith("book-", Path.GetFileName(first));
        Assert.EndsWith(".pdf", first);
    }
}
