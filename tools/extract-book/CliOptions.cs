namespace PdfInsight.Extract;

/// <summary>Validated command-line options for the extract-book tool.</summary>
public sealed record CliOptions(
    string InputPdf,
    string OutputMd,
    string Endpoint = "http://localhost:5198/mcp",
    string Mode = "fast",
    int? Dpi = null,
    int StartPage = 1,
    int? EndPage = null,
    string? Instruction = null,
    string? ServerPath = null,
    string? ApiKey = null,
    int BatchSize = 50);

/// <summary>Result of parsing the command line: either options, an error, or a help request.</summary>
public sealed record CliParseResult(CliOptions? Options, string? Error, bool ShowHelp);

/// <summary>
/// Dependency-free argument parser for extract-book. Supports <c>--help</c>, validates
/// numeric ranges and reports a readable error for unknown options or missing values.
/// </summary>
public static class CliParser
{
    public const string Usage =
        """
        usage: extract-book <in.pdf> <out.md> [options]

        Options:
          --mode fast|hybrid|vlm Extraction mode (default: fast).
          --endpoint URL         MCP HTTP endpoint (default: http://localhost:5198/mcp).
          --dpi N                Render resolution for VLM mode.
          --start N              First page (1-based, default: 1).
          --end N                Last page (inclusive, default: last page).
          --batch N              Pages per request in fast/hybrid mode (default: 50).
          --instruction TEXT     Custom VLM instruction.
          --server-path PATH     Path as seen by the MCP server (for containers).
          --api-key KEY          Bearer token (or PDFINSIGHT_API_KEY env var).
          --help, -h             Show this help.

        An interrupted run resumes automatically: progress is kept in <out.md>.progress
        and already extracted pages are skipped on the next invocation.
        """;

    public static CliParseResult Parse(string[] args)
    {
        if (args.Any(a => a is "--help" or "-h"))
        {
            return new CliParseResult(null, null, ShowHelp: true);
        }

        var positional = new List<string>();
        string? endpoint = null;
        string? mode = null;
        int? dpi = null;
        int? start = null;
        int? end = null;
        string? instruction = null;
        string? serverPath = null;
        string? apiKey = null;
        int? batch = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positional.Add(arg);
                continue;
            }

            string? value = null;
            var hasValue = false;
            var eq = arg.IndexOf('=');
            if (eq >= 0)
            {
                value = arg[(eq + 1)..];
                arg = arg[..eq];
                hasValue = true;
            }

            string? NextValue()
            {
                if (hasValue)
                {
                    return value;
                }

                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    return null;
                }

                return args[++i];
            }

            switch (arg)
            {
                case "--endpoint":
                    endpoint = NextValue();
                    if (string.IsNullOrWhiteSpace(endpoint)) return Error("--endpoint requires a URL.");
                    break;
                case "--mode":
                    mode = NextValue();
                    if (string.IsNullOrWhiteSpace(mode)) return Error("--mode requires a value.");
                    break;
                case "--dpi":
                    if (!TryInt(NextValue(), "--dpi", out var dpiValue)) return Error("--dpi must be a positive integer.");
                    if (dpiValue <= 0) return Error("--dpi must be greater than 0.");
                    dpi = dpiValue;
                    break;
                case "--start":
                    if (!TryInt(NextValue(), "--start", out var startValue)) return Error("--start must be a positive integer.");
                    if (startValue < 1) return Error("--start must be at least 1.");
                    start = startValue;
                    break;
                case "--end":
                    if (!TryInt(NextValue(), "--end", out var endValue)) return Error("--end must be a positive integer.");
                    if (endValue < 1) return Error("--end must be at least 1.");
                    end = endValue;
                    break;
                case "--batch":
                    if (!TryInt(NextValue(), "--batch", out var batchValue)) return Error("--batch must be a positive integer.");
                    if (batchValue < 1) return Error("--batch must be at least 1.");
                    batch = batchValue;
                    break;
                case "--instruction":
                    instruction = NextValue();
                    if (instruction is null) return Error("--instruction requires a value.");
                    break;
                case "--server-path":
                    serverPath = NextValue();
                    if (string.IsNullOrWhiteSpace(serverPath)) return Error("--server-path requires a value.");
                    break;
                case "--api-key":
                    apiKey = NextValue();
                    if (string.IsNullOrWhiteSpace(apiKey)) return Error("--api-key requires a value.");
                    break;
                default:
                    return Error($"Unknown option '{arg}'.");
            }
        }

        if (positional.Count != 2)
        {
            return Error("Expected exactly two positional arguments: <in.pdf> and <out.md>.");
        }

        var effectiveMode = mode ?? "fast";
        if (effectiveMode is not ("fast" or "vlm" or "hybrid"))
        {
            return Error($"Unknown mode '{effectiveMode}'. Use 'fast', 'hybrid' or 'vlm'.");
        }

        var effectiveStart = start ?? 1;
        if (end is int endPage && endPage < effectiveStart)
        {
            return Error("--end must be greater than or equal to --start.");
        }

        var options = new CliOptions(
            InputPdf: positional[0],
            OutputMd: positional[1],
            Endpoint: endpoint ?? "http://localhost:5198/mcp",
            Mode: effectiveMode,
            Dpi: dpi,
            StartPage: effectiveStart,
            EndPage: end,
            Instruction: instruction,
            ServerPath: serverPath,
            ApiKey: apiKey ?? Environment.GetEnvironmentVariable("PDFINSIGHT_API_KEY"),
            BatchSize: batch ?? 50);

        return new CliParseResult(options, null, ShowHelp: false);

        static CliParseResult Error(string message) => new(null, message, ShowHelp: false);

        static bool TryInt(string? raw, string name, out int value)
        {
            if (int.TryParse(raw, out value))
            {
                return true;
            }

            value = 0;
            return false;
        }
    }
}