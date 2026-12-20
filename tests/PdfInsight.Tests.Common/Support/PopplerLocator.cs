namespace PdfInsight.Tests.Support;

/// <summary>Locates the real pdftoppm so integration tests can skip cleanly when it is absent.</summary>
public static class PopplerLocator
{
    public static string? Find()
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

        return null;
    }
}