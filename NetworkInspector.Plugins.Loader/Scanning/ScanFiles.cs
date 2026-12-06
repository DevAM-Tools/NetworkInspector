// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>Internal file-system seam for <see cref="PluginScanner"/> so tests can record every call and prove no
/// refused path is ever touched.</summary>
internal interface IScanFiles
{
    /// <summary>Whether an existing folder is at <paramref name="path"/>.</summary>
    /// <param name="path">The full folder path.</param>
    /// <returns><see langword="true"/> when a folder exists.</returns>
    bool FolderExists(string path);

    /// <summary>Whether an existing file is at <paramref name="path"/>.</summary>
    /// <param name="path">The full file path.</param>
    /// <returns><see langword="true"/> when a file exists.</returns>
    bool FileExists(string path);

    /// <summary>Enumerates <c>*.dll</c> files directly inside <paramref name="folder"/> (non-recursive).</summary>
    /// <param name="folder">The full folder path.</param>
    /// <returns>Full paths of matching files.</returns>
    IEnumerable<string> DllFiles(string folder);

    /// <summary>Reads file length and last-write UTC ticks for cache comparison.</summary>
    /// <param name="path">The full file path.</param>
    /// <param name="length">File size in bytes.</param>
    /// <param name="lastWriteUtcTicks">Last write UTC ticks.</param>
    /// <returns><see langword="true"/> when the file exists.</returns>
    bool TryGetFileInfo(string path, out long length, out long lastWriteUtcTicks);
}

/// <summary>Default <see cref="IScanFiles"/> backed by the operating system's file APIs. Stateless;
/// thread-safe.</summary>
internal sealed class SystemScanFiles : IScanFiles
{
    /// <summary>Shared singleton instance.</summary>
    internal static SystemScanFiles Instance { get; } = new();

    /// <summary>Non-recursive enumeration options matching the scanner contract.</summary>
    private static readonly EnumerationOptions _Options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        MatchCasing = MatchCasing.CaseInsensitive,
    };

    /// <inheritdoc/>
    public bool FolderExists(string path) => Directory.Exists(path);

    /// <inheritdoc/>
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc/>
    public IEnumerable<string> DllFiles(string folder) =>
        new FileSystemEnumerable<string>(folder, static (ref FileSystemEntry file) => file.ToFullPath(), _Options)
        {
            ShouldIncludePredicate = static (ref FileSystemEntry file) =>
                !file.IsDirectory && file.FileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase),
        };

    /// <inheritdoc/>
    public bool TryGetFileInfo(string path, out long length, out long lastWriteUtcTicks)
    {
        FileInfo info = new(path);
        if (!info.Exists)
        {
            length = 0;
            lastWriteUtcTicks = 0;
            return false;
        }

        length = info.Length;
        lastWriteUtcTicks = info.LastWriteTimeUtc.Ticks;
        return true;
    }
}
