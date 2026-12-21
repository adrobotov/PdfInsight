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
    public void AllowAll_policy_never_throws()
    {
        var policy = new AllowAllFileAccessPolicy();

        policy.Validate("/any/path/anywhere.pdf");
        policy.Validate("C:\\Windows\\System32\\config\\sam");
    }
}