using Microsoft.Extensions.Options;
using PdfInsight.Core.Security;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for the file access policy, covering prefix bypass, exact directory
/// matching, disabled policy, and multi-directory configuration.
/// </summary>
public class FileAccessPolicyTests
{
    private static DirectoryRestrictionFileAccessPolicy Policy(params string[] allowedDirs) =>
        new(Options.Create(new FileAccessOptions
        {
            Enabled = true,
            AllowedDirectories = [.. allowedDirs],
        }));

    [Fact]
    public void Disabled_policy_allows_everything()
    {
        var policy = new DirectoryRestrictionFileAccessPolicy(
            Options.Create(new FileAccessOptions { Enabled = false }));

        policy.Validate("/any/path/anywhere.pdf");
        policy.Validate("C:\\Windows\\System32\\config\\sam");
    }

    [Fact]
    public void Enabled_policy_without_allowed_directories_denies_all()
    {
        var policy = new DirectoryRestrictionFileAccessPolicy(
            Options.Create(new FileAccessOptions { Enabled = true, AllowedDirectories = [] }));

        var ex = Assert.Throws<UnauthorizedAccessException>(() => policy.Validate("/test/file.pdf"));
        Assert.Contains("no allowed directories are configured", ex.Message);
    }

    [Fact]
    public void Allowed_directory_permits_files_inside_it()
    {
        var policy = Policy("/data/pdfs");

        policy.Validate("/data/pdfs/document.pdf");
        policy.Validate("/data/pdfs/subdir/nested.pdf");
    }

    [Fact]
    public void Allowed_directory_denies_files_outside_it()
    {
        var policy = Policy("/data/pdfs");

        var ex = Assert.Throws<UnauthorizedAccessException>(() => policy.Validate("/etc/passwd"));
        Assert.Contains("denied by file access policy", ex.Message);
    }

    [Fact]
    public void Prefix_bypass_is_blocked()
    {
        // /allowed must not permit /allowed-evil: they share a prefix but differ by separator.
        var policy = Policy("/allowed");

        policy.Validate("/allowed/file.pdf");

        var ex = Assert.Throws<UnauthorizedAccessException>(() => policy.Validate("/allowed-evil/file.pdf"));
        Assert.Contains("denied by file access policy", ex.Message);
    }

    [Fact]
    public void Exact_directory_match_is_allowed()
    {
        var policy = Policy("/data/pdfs");

        policy.Validate("/data/pdfs");
    }

    [Fact]
    public void Multiple_allowed_directories_work()
    {
        var policy = Policy("/data/pdfs", "/tmp/uploads");

        policy.Validate("/data/pdfs/file.pdf");
        policy.Validate("/tmp/uploads/file.pdf");

        Assert.Throws<UnauthorizedAccessException>(() => policy.Validate("/etc/passwd"));
    }

    [Fact]
    public void Path_comparison_respects_platform_case_sensitivity()
    {
        var policy = Policy("/data/pdfs");

        if (OperatingSystem.IsWindows())
        {
            policy.Validate("/DATA/PDFS/file.pdf");
        }
        else
        {
            Assert.Throws<UnauthorizedAccessException>(() => policy.Validate("/DATA/PDFS/file.pdf"));
        }
    }

    [Fact]
    public void Directory_link_inside_allowed_directory_cannot_escape_it()
    {
        var root = Path.Combine(Path.GetTempPath(), $"pdfinsight-fa-{Guid.NewGuid():N}");
        var allowed = Path.Combine(root, "allowed");
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(allowed);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.pdf"), "secret");

        var link = Path.Combine(allowed, "link");
        try
        {
            Assert.True(TryCreateDirectoryLink(link, outside), "Could not create a directory link for the test.");

            var policy = Policy(allowed);
            policy.Validate(Path.Combine(allowed, "inside.pdf"));

            var ex = Assert.Throws<UnauthorizedAccessException>(
                () => policy.Validate(Path.Combine(link, "secret.pdf")));
            Assert.Contains("denied by file access policy", ex.Message);
        }
        finally
        {
            try
            {
                if (Directory.Exists(link))
                {
                    Directory.Delete(link);
                }
            }
            catch (IOException)
            {
                // Best-effort cleanup.
            }

            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // Best-effort cleanup.
            }
        }
    }

    private static bool TryCreateDirectoryLink(string link, string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var startInfo = new System.Diagnostics.ProcessStartInfo(
                    "cmd.exe",
                    $"/c mklink /J \"{link}\" \"{target}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using var process = System.Diagnostics.Process.Start(startInfo);
                if (process is null)
                {
                    return false;
                }

                process.WaitForExit();
                return process.ExitCode == 0 && Directory.Exists(link);
            }

            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    [Fact]
    public void AllowAll_policy_never_throws()
    {
        var policy = new AllowAllFileAccessPolicy();

        policy.Validate("/any/path/anywhere.pdf");
        policy.Validate("C:\\Windows\\System32\\config\\sam");
    }
}