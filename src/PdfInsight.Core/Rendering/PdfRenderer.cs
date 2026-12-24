using System.Diagnostics;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Rendering;

/// <summary>
/// Rasterises PDF pages through the external <c>pdftoppm</c> (Poppler) process.
/// Crop rectangles are given in PDF points (origin bottom-left) and converted
/// to the pixel coordinates pdftoppm expects (origin top-left).
/// </summary>
public sealed class PdfRenderer(RenderingOptions options, RenderConcurrencyLimiter? limiter = null)
{
    private const double PointsPerInch = 72.0;

    // One renderer instance may be shared by the whole application (DI singleton);
    // the limiter bounds concurrent pdftoppm processes across all callers.
    private readonly RenderConcurrencyLimiter _limiter = limiter ?? new RenderConcurrencyLimiter(options.MaxParallelRender);

    /// <summary>The options this renderer was created with (DPI, timeouts, paths).</summary>
    public RenderingOptions Options => options;

    /// <summary>
    /// Renders one page to a PNG. When <paramref name="crop"/> is supplied, only
    /// that region is rendered, using pdftoppm's <c>-x -y -W -H</c> options.
    /// </summary>
    public async Task<byte[]> RenderPageAsync(
        string pdfPath,
        int page,
        double pageHeight,
        int? dpi = null,
        PdfRect? crop = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveDpi = dpi ?? options.Dpi;
        var scale = effectiveDpi / PointsPerInch;
        var directory = options.TempDirectory ?? Path.GetTempPath();
        var outputRoot = Path.Combine(directory, $"pdfinsight-{Guid.NewGuid():N}");
        var outputFile = outputRoot + ".png";

        var args = new List<string>
        {
            "-png",
            "-singlefile",
            "-r", effectiveDpi.ToString(),
            "-f", page.ToString(),
            "-l", page.ToString(),
        };

        if (crop is { } region)
        {
            var left = (int)Math.Floor(region.Left * scale);
            var top = (int)Math.Floor((pageHeight - region.Top) * scale);
            var width = (int)Math.Ceiling(region.Width * scale);
            var height = (int)Math.Ceiling(region.Height * scale);

            args.AddRange(["-x", Math.Max(0, left).ToString(), "-y", Math.Max(0, top).ToString()]);
            args.AddRange(["-W", Math.Max(1, width).ToString(), "-H", Math.Max(1, height).ToString()]);
        }

        args.Add(pdfPath);
        args.Add(outputRoot);

        try
        {
            await _limiter.AcquireAsync(cancellationToken);
            try
            {
                await RunAsync(options.PopplerPath, args, options.TimeoutSeconds, cancellationToken);
                return await File.ReadAllBytesAsync(outputFile, cancellationToken);
            }
            finally
            {
                _limiter.Release();
            }
        }
        finally
        {
            TryDelete(outputFile);
        }
    }

    private static async Task RunAsync(
        string exe,
        IReadOnlyList<string> args,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(exe)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException($"Failed to start '{exe}'.");
        }

        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            if (cancellationToken.IsCancellationRequested)
            {
                // Caller cancelled: propagate so the pipeline's cancellation contract holds.
                throw;
            }

            throw new TimeoutException($"'{exe}' did not finish within the configured timeout.");
        }

        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"'{exe}' exited with code {process.ExitCode}: {stderr.Trim()}");
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Process already gone.
        }
    }

    private static void TryDelete(string path)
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
            // Temporary file is disposable; ignoring keeps the render result intact.
        }
    }
}