using Kalgee.Application.Files;

using Microsoft.Extensions.Options;

namespace Kalgee.Infrastructure.Files;

/// <summary>Configuration section <c>FileStorage</c>.</summary>
public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary>Folder outside the web root; empty means <c>Kalgee/storage</c> in the local application data folder.</summary>
    public string RootPath { get; set; } = string.Empty;
}

/// <summary>
/// Files on the local disk. shortcut(BE-015): one machine's disk, not shared and not backed up by the application; upgrade to the
/// provider storage of WB-1.2.4 when hosting is decided (SD-010).
/// </summary>
public sealed class LocalDiskFileStorage : IFileStorage
{
    private readonly string _root;

    public LocalDiskFileStorage(IOptions<FileStorageOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var root = options.Value.RootPath;
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kalgee", "storage")
            : root);
    }

    public async Task SaveAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await stream.WriteAsync(content, cancellationToken);
    }

    public Stream? OpenRead(string key)
    {
        var path = PathOf(key);
        return File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
    }

    public void Delete(string key)
    {
        var path = PathOf(key);
        // A key that was never written may have no folder either, which File.Delete refuses.
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string PathOf(string key)
    {
        var path = Path.GetFullPath(Path.Combine(_root, key));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new InvalidOperationException("The storage key leaves the storage folder.");
    }
}
