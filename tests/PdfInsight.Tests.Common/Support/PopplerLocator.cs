namespace PdfInsight.Tests.Support;

/// <summary>Locates the real pdftoppm so integration tests can skip cleanly when it is absent.</summary>
public static class PopplerLocator
{
    /// <summary>
    /// Finds pdftoppm executable. Throws if not found and skipOnMissing=false.
    /// </summary>
    public static string? Find(bool skipOnMissing = false)
    {
        var fromEnv = Environment.GetEnvironmentVariable("PDFINSIGHT_TEST_POPPLER");
        if (!string.IsNullOrEmpty(fromEnv) && File.Exists(fromEnv))
        {
            return fromEnv;
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "pdftoppm.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // Malformed PATH entry; ignore.
            }
        }

        if (!skipOnMissing)
        {
            throw new InvalidOperationException(
                "pdftoppm not found. Install poppler-utils or set PDFINSIGHT_TEST_POPPLER environment variable.");
        }

        return null;
    }
}