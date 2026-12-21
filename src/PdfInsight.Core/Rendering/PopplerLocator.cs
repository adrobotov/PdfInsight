namespace PdfInsight.Core.Rendering;

/// <summary>
/// Locates the <c>pdftoppm</c> executable (Poppler) on the current machine. Used by the
/// renderer at runtime and by integration tests to skip cleanly when it is absent.
/// </summary>
public static class PopplerLocator
{
    /// <summary>
    /// Finds the pdftoppm executable. Returns <c>null</c> when <paramref name="skipOnMissing"/>
    /// is true and it cannot be found; otherwise throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public static string? Find(bool skipOnMissing = false)
    {
        // An explicit override always wins (useful in CI and for non-standard installs).
        var fromEnv = Environment.GetEnvironmentVariable("PDFINSIGHT_TEST_POPPLER");
        if (!string.IsNullOrEmpty(fromEnv) && File.Exists(fromEnv))
        {
            return fromEnv;
        }

        var separator = Path.PathSeparator;
        var isWindows = OperatingSystem.IsWindows();
        var executableName = isWindows ? "pdftoppm.exe" : "pdftoppm";

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(separator))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), executableName);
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