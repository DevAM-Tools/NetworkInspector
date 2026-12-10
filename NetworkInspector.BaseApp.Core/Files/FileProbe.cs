// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Files;

/// <summary>What <see cref="IFileProbe.Read"/> observes about one path segment without following links.</summary>
internal enum PathFactKind : byte
{
    /// <summary>The path segment does not exist.</summary>
    Missing,

    /// <summary>The path segment exists and is a regular file or folder (not a link).</summary>
    Plain,

    /// <summary>The path segment is a symbolic link or junction whose raw target text is in
    /// <see cref="PathFact.LinkTarget"/>.</summary>
    Link,

    /// <summary>The segment could not be inspected (access denied, I/O error); callers fail closed.</summary>
    Unknown,
}

/// <summary>The inspection result of one path segment without following links.</summary>
/// <param name="Kind">What the probe observed.</param>
/// <param name="LinkTarget">The raw reparse target text when <paramref name="Kind"/> is
/// <see cref="PathFactKind.Link"/>; otherwise <see langword="null"/>.</param>
internal readonly record struct PathFact(PathFactKind Kind, string? LinkTarget = null);

/// <summary>One entry returned by <see cref="IFileProbe.List"/>.</summary>
/// <param name="Name">Entry name.</param>
/// <param name="Folder">Whether the entry is a folder.</param>
/// <param name="Size">File size in bytes, or <see langword="null"/> for folders.</param>
/// <param name="LastWriteUtc">Last write timestamp in UTC, or <see langword="null"/> when unavailable.</param>
internal readonly record struct ProbeEntry(string Name, bool Folder, long? Size, DateTimeOffset? LastWriteUtc);

/// <summary>One drive returned by <see cref="IFileProbe.ListDrives"/>.</summary>
/// <param name="Path">Drive root path (for example <c>C:\</c>).</param>
/// <param name="Kind">Operating-system drive classification.</param>
/// <param name="Label">Optional volume label; always <see langword="null"/> for network drives or unready
/// media.</param>
internal readonly record struct ProbeDrive(string Path, DriveType Kind, string? Label);

/// <summary>Internal file-system seam used by <see cref="NetworkPaths"/>, <see cref="FileListing"/>,
/// <see cref="DriveListing"/>, and <see cref="FileBrowserRules"/> so tests can record every call and prove no network
/// path is ever contacted.</summary>
internal interface IFileProbe
{
    /// <summary>Whether Windows path and drive semantics apply (defaults to
    /// <see cref="OperatingSystem.IsWindows"/>).</summary>
    bool IsWindows => OperatingSystem.IsWindows();

    /// <summary>Enumerates operating-system drives without probing network share readiness or volume labels; returns
    /// empty outside Windows.</summary>
    /// <returns>The discovered drives.</returns>
    IReadOnlyList<ProbeDrive> ListDrives();

    /// <summary>Returns the drive type of a Windows drive root (for example <c>C:\</c>).</summary>
    /// <param name="driveRoot">The drive root.</param>
    /// <returns>The drive type.</returns>
    DriveType DriveTypeOf(string driveRoot);

    /// <summary>Inspects one path segment without following symbolic links or junctions.</summary>
    /// <param name="path">The local path prefix to inspect.</param>
    /// <returns>The observed fact.</returns>
    PathFact Read(string path);

    /// <summary>Whether an existing file is at <paramref name="path"/>.</summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when a file exists.</returns>
    bool FileExists(string path);

    /// <summary>Whether an existing folder is at <paramref name="path"/>.</summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when a folder exists.</returns>
    bool FolderExists(string path);

    /// <summary>Enumerates entries directly inside <paramref name="folder"/> (skipping inaccessible entries).</summary>
    /// <param name="folder">The folder path.</param>
    /// <returns>The entries.</returns>
    IEnumerable<ProbeEntry> List(string folder);

    /// <summary>Returns the folder's last write timestamp in UTC.</summary>
    /// <param name="folder">The folder path.</param>
    /// <returns>The UTC timestamp.</returns>
    DateTime FolderWrittenUtc(string folder);
}

/// <summary>Default <see cref="IFileProbe"/> backed by the operating system's file APIs. Stateless;
/// thread-safe.</summary>
internal sealed class SystemFileProbe : IFileProbe
{
    /// <summary>Shared singleton instance.</summary>
    internal static SystemFileProbe Instance { get; } = new();

    /// <inheritdoc/>
    public bool IsWindows => OperatingSystem.IsWindows();

    /// <inheritdoc/>
    public IReadOnlyList<ProbeDrive> ListDrives()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        DriveInfo[] drives = DriveInfo.GetDrives();
        List<ProbeDrive> result = new(drives.Length);
        foreach (DriveInfo drive in drives)
        {
            DriveType kind;
            try
            {
                kind = drive.DriveType;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Fail closed: an unreadable drive root is treated as network (matches DriveTypeOf).
                kind = DriveType.Network;
            }

            // Security and responsiveness: read IsReady and VolumeLabel only for known local drive kinds so
            // DriveType.Network, Unknown, and NoRootDirectory roots are never probed over SMB.
            string? label = null;
            if (kind is DriveType.Fixed or DriveType.Removable or DriveType.CDRom or DriveType.Ram)
            {
                try
                {
                    if (drive.IsReady)
                    {
                        string rawLabel = drive.VolumeLabel;
                        label = string.IsNullOrEmpty(rawLabel) ? null : rawLabel;
                    }
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException
                    or DriveNotFoundException)
                {
                    label = null;
                }
            }

            result.Add(new ProbeDrive(drive.Name, kind, label));
        }

        return result;
    }

    /// <inheritdoc/>
    public DriveType DriveTypeOf(string driveRoot)
    {
        try
        {
            return new DriveInfo(driveRoot).DriveType;
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or UnauthorizedAccessException)
        {
            // Fail closed: an unreadable drive root is treated as network.
            return DriveType.Network;
        }
    }

    /// <inheritdoc/>
    public PathFact Read(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new PathFact(PathFactKind.Missing);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            return new PathFact(PathFactKind.Unknown);
        }

        if ((attributes & FileAttributes.ReparsePoint) == 0)
        {
            return new PathFact(PathFactKind.Plain);
        }

        try
        {
            FileSystemInfo info = (attributes & FileAttributes.Directory) != 0
                ? new DirectoryInfo(path)
                : new FileInfo(path);
            string? target = info.LinkTarget;
            return target is not null
                ? new PathFact(PathFactKind.Link, target)
                : new PathFact(PathFactKind.Plain);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new PathFact(PathFactKind.Missing);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            return new PathFact(PathFactKind.Unknown);
        }
    }

    /// <inheritdoc/>
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc/>
    public bool FolderExists(string path) => Directory.Exists(path);

    /// <inheritdoc/>
    public IEnumerable<ProbeEntry> List(string folder)
    {
        DirectoryInfo directory = new(folder);
        foreach (FileSystemInfo info in directory.EnumerateFileSystemInfos("*",
            new EnumerationOptions { IgnoreInaccessible = true }))
        {
            bool isFolder = info is DirectoryInfo;
            long? size = info is FileInfo file
                ? file.Length
                : null;
            DateTimeOffset? modified = _TryReadModifiedUtc(info);
            yield return new ProbeEntry(info.Name, isFolder, size, modified);
        }
    }

    /// <inheritdoc/>
    public DateTime FolderWrittenUtc(string folder) => new DirectoryInfo(folder).LastWriteTimeUtc;

    /// <summary>Reads <see cref="FileSystemInfo.LastWriteTimeUtc"/> safely, returning <see langword="null"/> when the
    /// timestamp is unavailable.</summary>
    /// <param name="info">The entry info.</param>
    /// <returns>The UTC timestamp, or <see langword="null"/>.</returns>
    private static DateTimeOffset? _TryReadModifiedUtc(FileSystemInfo info)
    {
        try
        {
            DateTime utc = info.LastWriteTimeUtc;
            if (utc == DateTime.MinValue)
            {
                return null;
            }

            return new DateTimeOffset(utc, TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
