namespace PdfInsight.Core.Vlm;

public sealed class VlmOptions
{
    /// <summary>
    /// Base URL of the llama-server instance (OpenAI-compatible API).
    /// Overridable via appsettings.json ("Vlm:BaseUrl") or the PDFINSIGHT_Vlm__BaseUrl
    /// environment variable; the appsettings value takes precedence over this default.
    /// </summary>
    public string BaseUrl { get; set; } = "http://127.0.0.1:8080";

    /// <summary>Model name passed through to llama-server; it ignores unknown names.</summary>
    public string Model { get; set; } = "qwen3-vl";

    public double Temperature { get; set; } = 0.1;
    public int MaxTokens { get; set; } = 2048;

    /// <summary>Per-request timeout; CPU inference on a full page can take minutes.</summary>
    public int TimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Total attempts for a transient failure (connection error or 5xx). 1 disables retries.
    /// 4xx responses, timeouts and caller cancellations are never retried.
    /// </summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Pause between retry attempts; keeps a briefly-restarting server from being hammered.</summary>
    public int RetryDelayMs { get; set; } = 500;

    /// <summary>Master switch: when false, 'hybrid' behaves like 'fast' and no VLM calls are made.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Maximum size of the response body to read; prevents OOM on a huge/malicious response.</summary>
    public long MaxResponseBodyBytes { get; set; } = 8 * 1024 * 1024; // 8 MiB
}