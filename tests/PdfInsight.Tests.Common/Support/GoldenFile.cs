namespace PdfInsight.Tests.Support;

/// <summary>
/// TEST-6: helper for golden-file snapshot assertions. Golden files live in
/// <c>tests/fixtures/golden</c> and are copied to the test output. Run the tests with
/// <c>PDFINSIGHT_UPDATE_GOLDEN=1</c> to rewrite a golden file from the actual output.
/// </summary>
public static class GoldenFile
{
    public const string UpdateVariable = "PDFINSIGHT_UPDATE_GOLDEN";

    public static bool IsUpdateRequested =>
        Environment.GetEnvironmentVariable(UpdateVariable) == "1";

    /// <summary>Normalises line endings and the trailing newline so snapshots are platform-independent.</summary>
    public static string Normalise(string text) =>
        text.Replace("\r\n", "\n").TrimEnd('\n');

    public static string PathFor(string name) =>
        Path.Combine(AppContext.BaseDirectory, "fixtures", "golden", name);

    public static string Read(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Golden file missing: {path}. Re-run with {UpdateVariable}=1 to create it.",
                path);
        }

        return Normalise(File.ReadAllText(path));
    }

    public static void Update(string name, string actual)
    {
        var path = PathFor(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Normalise(actual));
    }

    /// <summary>
    /// Returns the expected snapshot: reads the golden file, or rewrites it from
    /// <paramref name="actual"/> when <see cref="IsUpdateRequested"/> is set.
    /// </summary>
    public static string Expected(string name, string actual)
    {
        if (IsUpdateRequested)
        {
            Update(name, actual);
        }

        return Read(name);
    }
}
