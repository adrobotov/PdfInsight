using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PdfInsight.Core.Fetch;

/// <summary>Configuration for downloading PDFs by URL.</summary>
public sealed class FetchOptions
{
    public const string SectionName = "Fetch";

    /// <summary>Maximum downloaded file size in megabytes.</summary>
    public long MaxSizeMb { get; set; } = 100;

    /// <summary>Maximum total size of the download directory in megabytes; 0 disables the limit.</summary>
    public long MaxTotalMb { get; set; } = 512;

    /// <summary>Download timeout in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// How long a downloaded file is reused for the same URL. A fresh file is served
    /// from disk (no re-download), which also lets the parse cache hit.
    /// </summary>
    public int TtlHours { get; set; } = 24;

    /// <summary>
    /// Allow downloading from loopback, private, link-local and other non-public
    /// addresses. Off by default to prevent SSRF against internal services.
    /// </summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>Directory for downloaded files; <c>null</c> = a temp subdirectory.</summary>
    public string? Directory { get; set; }
}

/// <summary>
/// Downloads a PDF from an http(s) URL into a temporary file and returns its path,
/// so the regular parse pipeline can process it like any local file. Bounded by a
/// size limit and a timeout, and refuses private/loopback targets by default.
///
/// The file name is derived from the URL, so a repeated call for the same URL
/// reuses the fresh download instead of fetching again (and the parse cache can hit).
/// </summary>
public sealed class RemoteFetchService
{
    private const int MaxRedirects = 5;

    private readonly HttpClient _http;
    private readonly FetchOptions _options;
    private readonly ILogger<RemoteFetchService> _logger;

    public RemoteFetchService(
        HttpClient http,
        IOptions<FetchOptions> options,
        ILogger<RemoteFetchService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;

        RootDirectory = _options.Directory
            ?? Path.Combine(Path.GetTempPath(), "pdfinsight-fetch");
    }

    /// <summary>Directory the downloaded files live in.</summary>
    public string RootDirectory { get; }

    /// <summary>
    /// Returns the local path of <paramref name="url"/>, downloading it when the
    /// cached copy is missing or stale.
    /// </summary>
    /// <exception cref="ArgumentException">The URL is not an absolute http(s) URL.</exception>
    /// <exception cref="InvalidOperationException">
    /// The target is a private/loopback address, the file exceeds <see cref="FetchOptions.MaxSizeMb"/>,
    /// or there are too many redirects.
    /// </exception>
    /// <exception cref="TimeoutException">The download exceeded <see cref="FetchOptions.TimeoutSeconds"/>.</exception>
    public async Task<string> FetchAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("URL must be an absolute http or https URL.", nameof(url));
        }

        Directory.CreateDirectory(RootDirectory);

        var target = Path.Combine(RootDirectory, BuildFileName(uri));
        if (IsFresh(target))
        {
            _logger.LogInformation("Reusing downloaded {Uri} from {Path}", url, target);
            return target;
        }

        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        try
        {
            var maxBytes = _options.MaxSizeMb * 1024L * 1024L;
            var current = uri;

            for (var hop = 0; hop <= MaxRedirects; hop++)
            {
                await EnsureHostAllowedAsync(current, timeout.Token);

                using var response = await _http.GetAsync(
                    current,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token);

                if ((int)response.StatusCode is >= 300 and < 400 &&
                    response.Headers.Location is { } location)
                {
                    current = new Uri(current, location);
                    if (current.Scheme != Uri.UriSchemeHttp && current.Scheme != Uri.UriSchemeHttps)
                    {
                        throw new InvalidOperationException(
                            $"Redirect to unsupported scheme '{current.Scheme}'.");
                    }

                    continue;
                }

                response.EnsureSuccessStatusCode();
                await DownloadToFileAsync(response, temp, maxBytes, timeout.Token);
                File.Move(temp, target, overwrite: true);
                _logger.LogInformation(
                    "Downloaded {Uri} to {Path} ({Bytes} bytes)", current, target, new FileInfo(target).Length);
                EnforceTotalLimit();
                return target;
            }

            throw new InvalidOperationException($"Too many redirects while downloading '{url}'.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Download timed out after {_options.TimeoutSeconds} seconds.");
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>True when the file exists and is younger than <see cref="FetchOptions.TtlHours"/>.</summary>
    private bool IsFresh(string path)
    {
        if (!File.Exists(path) || _options.TtlHours <= 0)
        {
            return false;
        }

        return DateTime.UtcNow - File.GetLastWriteTimeUtc(path) <= TimeSpan.FromHours(_options.TtlHours);
    }

    /// <summary>
    /// Stable, collision-free file name for a URL: the last path segment (sanitised)
    /// plus a short hash of the full URL, so two URLs ending in the same name do not
    /// overwrite each other.
    /// </summary>
    internal static string BuildFileName(Uri uri)
    {
        var name = Path.GetFileName(uri.AbsolutePath);
        name = string.Concat(name.Select(character =>
            char.IsLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '_'));

        if (name.Length == 0 || name.All(character => character == '.'))
        {
            name = "download";
        }

        if (!name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            name += ".pdf";
        }

        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(uri.ToString())));
        return $"{Path.GetFileNameWithoutExtension(name)}-{hash[..8].ToLowerInvariant()}.pdf";
    }

    private void EnforceTotalLimit()
    {
        var maxTotalBytes = _options.MaxTotalMb <= 0 ? 0 : _options.MaxTotalMb * 1024L * 1024L;
        if (maxTotalBytes <= 0)
        {
            return;
        }

        try
        {
            var files = Directory.EnumerateFiles(RootDirectory, "*.pdf")
                .Select(file => new { File = file, Modified = File.GetLastWriteTimeUtc(file), Size = new FileInfo(file).Length })
                .OrderBy(item => item.Modified)
                .ToList();

            var total = files.Sum(item => item.Size);
            foreach (var item in files)
            {
                if (total <= maxTotalBytes)
                {
                    break;
                }

                TryDelete(item.File);
                total -= item.Size;
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Deletes a downloaded file, ignoring IO errors.</summary>
    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static async Task DownloadToFileAsync(
        HttpResponseMessage response,
        string temp,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = File.Create(temp);

        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new InvalidOperationException(
                    $"Remote file exceeds the {maxBytes / (1024 * 1024)} MB limit.");
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    private async Task EnsureHostAllowedAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (_options.AllowPrivateNetworks)
        {
            return;
        }

        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.Host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            addresses = await Dns.GetHostAddressesAsync(uri.Host, cancellationToken);
        }

        foreach (var address in addresses)
        {
            if (IsPrivate(address))
            {
                throw new InvalidOperationException(
                    $"Downloading from private or loopback address '{uri.Host}' is not allowed.");
            }
        }
    }

    /// <summary>
    /// True for addresses that must not be reachable through a user-supplied URL:
    /// loopback, private, link-local, CGNAT, multicast and unspecified ranges.
    /// </summary>
    internal static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 0
                || b[0] == 10
                || (b[0] == 100 && b[1] is >= 64 and <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || b[0] >= 224;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal
                || (b[0] & 0xfe) == 0xfc;
        }

        return false;
    }
}
