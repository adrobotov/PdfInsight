namespace PdfInsight.Extract;

/// <summary>
/// Minimal Server-Sent Events parser: joins multi-line <c>data:</c> fields per event
/// and returns each event's payload. Other fields (<c>event:</c>, <c>id:</c>, comments)
/// are ignored, blank lines separate events.
/// </summary>
public static class SseParser
{
    public static IReadOnlyList<string> ParseEvents(string body)
    {
        var events = new List<string>();
        var dataLines = new List<string>();

        var normalized = body.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (var line in normalized.Split('\n'))
        {
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                var value = line["data:".Length..];
                if (value.StartsWith(' '))
                {
                    value = value[1..];
                }

                dataLines.Add(value);
            }
        }

        Flush();
        return events;

        void Flush()
        {
            if (dataLines.Count == 0)
            {
                return;
            }

            events.Add(string.Join("\n", dataLines));
            dataLines.Clear();
        }
    }
}