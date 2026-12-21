using Microsoft.Extensions.Options;

namespace PdfInsight.Core.Security;

/// <summary>
/// Policy for accessing PDF files. Controls which paths are allowed to be parsed
/// to prevent directory traversal and arbitrary file access, especially for HTTP transport.
/// </summary>
public interface IFileAccessPolicy
{
    /// <summary>Validates that the given path is allowed to be accessed.</summary>
    /// <exception cref="UnauthorizedAccessException">Thrown when the path is not allowed.</exception>
    void Validate(string path);
}

/// <summary>Options for configuring file access restrictions.</summary>
public sealed class FileAccessOptions
{
    /// <summary>
    /// If true, restricts file access to the configured allowed directories.
    /// Default: false (no restrictions, for backward compatibility).
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// List of directory paths that are allowed as root directories for PDF access.
    /// Only paths under these directories (or exactly these directories) are allowed when Enabled=true.
    /// </summary>
    public List<string> AllowedDirectories { get; set; } = [];
}

/// <summary>
/// Default implementation of <see cref="IFileAccessPolicy"/> that enforces directory restrictions.
/// </summary>
public sealed class DirectoryRestrictionFileAccessPolicy : IFileAccessPolicy
{
    private readonly FileAccessOptions _options;

    public DirectoryRestrictionFileAccessPolicy(IOptions<FileAccessOptions> options)
    {
        _options = options.Value;
    }

    public void Validate(string path)
    {
        // If policy is disabled, allow everything.
        if (!_options.Enabled)
        {
            return;
        }

        // If no allowed directories are configured, deny all (fail-safe).
        if (_options.AllowedDirectories.Count == 0)
        {
            throw new UnauthorizedAccessException("File access policy is enabled but no allowed directories are configured.");
        }

        var fullPath = Path.GetFullPath(path);

        foreach (var allowedDir in _options.AllowedDirectories)
        {
            var allowedPath = Path.GetFullPath(allowedDir);
            
            // Check if the file path starts with one of the allowed directories.
            // Must compare with trailing separator to prevent prefix bypass (e.g., /allowed vs /allowed-evil).
            var separator = Path.DirectorySeparatorChar;
            var allowedWithSeparator = allowedPath.EndsWith(separator) ? allowedPath : allowedPath + separator;
            
            if (fullPath.StartsWith(allowedWithSeparator, StringComparison.OrdinalIgnoreCase) ||
                fullPath.Equals(allowedPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        throw new UnauthorizedAccessException($"Access to '{path}' is denied by file access policy. Allowed directories: {string.Join(", ", _options.AllowedDirectories)}");
    }
}

/// <summary>
/// A permissive file access policy that allows all access (default for backward compatibility).
/// </summary>
public sealed class AllowAllFileAccessPolicy : IFileAccessPolicy
{
    public void Validate(string path)
    {
        // No restrictions.
    }
}