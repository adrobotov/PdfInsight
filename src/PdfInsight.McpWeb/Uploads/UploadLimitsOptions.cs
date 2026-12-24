using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace PdfInsight.McpWeb.Uploads;

/// <summary>
/// WEB-8: the HTTP body limits are derived from <see cref="UploadOptions"/> so the
/// upload endpoint and the transport limits stay in sync from a single source.
/// </summary>
public sealed class UploadFormOptions : IConfigureOptions<FormOptions>
{
    private readonly UploadOptions _upload;

    public UploadFormOptions(IOptions<UploadOptions> options)
    {
        _upload = options.Value;
    }

    public void Configure(FormOptions options)
    {
        // File plus multipart overhead.
        options.MultipartBodyLengthLimit = _upload.MaxFileSizeMb * 1024L * 1024L + 1024 * 1024;
    }
}

/// <summary>See <see cref="UploadFormOptions"/> for the Kestrel request-body limit.</summary>
public sealed class UploadKestrelOptions : IConfigureOptions<KestrelServerOptions>
{
    private readonly UploadOptions _upload;

    public UploadKestrelOptions(IOptions<UploadOptions> options)
    {
        _upload = options.Value;
    }

    public void Configure(KestrelServerOptions options)
    {
        // Limit concurrent connections to prevent resource exhaustion.
        options.Limits.MaxConcurrentConnections = 100;
        options.Limits.MaxRequestBodySize = _upload.MaxFileSizeMb * 1024L * 1024L + 1024 * 1024;
    }
}