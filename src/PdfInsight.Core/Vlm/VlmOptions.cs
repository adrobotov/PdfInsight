namespace PdfInsight.Core.Vlm;

public sealed class VlmOptions
{
    /// <summary>
    /// VLM backend provider: "llama-server" (default) or "ollama".
    /// Determines which engine implementation to use.
    /// </summary>
    public string Provider { get; set; } = "llama-server";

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
    /// Short deadline for the <c>/health</c> readiness probe. Kept separate from
    /// <see cref="TimeoutSeconds"/> so a hung server cannot stall health checks
    /// and the first parse for minutes.
    /// </summary>
    public int HealthTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// Total attempts for a transient failure (connection error or 5xx). 1 disables retries.
    /// 4xx responses, timeouts and caller cancellations are never retried.
    /// </summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Base pause between retry attempts; grows exponentially and is capped by <see cref="RetryMaxDelayMs"/>.</summary>
    public int RetryDelayMs { get; set; } = 500;

    /// <summary>Upper bound for one retry pause. A larger <c>Retry-After</c> is ignored in favour of this cap.</summary>
    public int RetryMaxDelayMs { get; set; } = 5000;

    /// <summary>
    /// Master switch: when false, 'hybrid' behaves like 'fast', parse_pdf mode 'vlm'
    /// is rejected and no VLM calls are made.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Maximum size of the response body to read; prevents OOM on a huge/malicious response.</summary>
    public long MaxResponseBodyBytes { get; set; } = 8 * 1024 * 1024; // 8 MiB

    /// <summary>
    /// Ask llama-server for token logprobs (CORE-15). When the response carries them,
    /// the average logprob is used to temper the confidence granted to a VLM-repaired
    /// block. Servers that do not support it simply omit the field.
    /// </summary>
    public bool RequestLogprobs { get; set; } = true;

    /// <summary>
    /// Average token logprob below which the model is considered unsure of its own
    /// reading; a repaired block is then not promoted above this confidence.
    /// </summary>
    public double LowLogprobThreshold { get; set; } = -2.5;
}