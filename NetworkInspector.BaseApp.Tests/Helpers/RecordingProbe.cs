// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>Recording <see cref="IFileProbe"/> for network-path tests: records every call and returns scripted drive
/// types, link facts, and folder listings without contacting any network host.</summary>
internal sealed class RecordingProbe : IFileProbe
{
    private readonly ConcurrentQueue<string> _Calls = new();
    private readonly Dictionary<string, DriveType> _Drives = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PathFact> _Facts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ProbeEntry[]> _Lists = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ExistingFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ExistingFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Scripted drives returned by <see cref="ListDrives"/>.</summary>
    private readonly List<ProbeDrive> _ListedDrives = [];

    /// <summary>Whether non-scripted local calls delegate to <see cref="SystemFileProbe.Instance"/>.</summary>
    public bool FallbackToSystem { get; init; }

    /// <summary>Whether Windows semantics apply (defaults to <see cref="OperatingSystem.IsWindows"/>).</summary>
    public bool IsWindows { get; init; } = OperatingSystem.IsWindows();

    /// <summary>Scripts a drive entry returned by <see cref="ListDrives"/>.</summary>
    public RecordingProbe WithListedDrive(string root, DriveType type, string? label = null)
    {
        _Drives[root] = type;
        _ListedDrives.Add(new ProbeDrive(root, type, label));
        return this;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ProbeDrive> ListDrives()
    {
        _Calls.Enqueue("ListDrives");
        if (_ListedDrives.Count > 0)
        {
            return [.. _ListedDrives];
        }

        return FallbackToSystem
            ? SystemFileProbe.Instance.ListDrives()
            : [];
    }

    /// <summary>All recorded calls as <c>Method:Path</c>.</summary>
    public IReadOnlyList<string> Calls => [.. _Calls];

    /// <summary>Clears recorded calls.</summary>
    public void ClearCalls()
    {
        while (_Calls.TryDequeue(out _))
        {
        }
    }

    /// <summary>Scripts the drive type for a Windows drive root (for example <c>Z:\</c>).</summary>
    public RecordingProbe WithDrive(string root, DriveType type)
    {
        _Drives[root] = type;
        return this;
    }

    /// <summary>Scripts a <see cref="PathFact"/> for an exact prefix path.</summary>
    public RecordingProbe WithFact(string path, PathFact fact)
    {
        _Facts[path] = fact;
        return this;
    }

    /// <summary>Scripts a virtual folder and its listed entries.</summary>
    public RecordingProbe WithFolder(string path, params ProbeEntry[] entries)
    {
        _ExistingFolders.Add(path);
        _Lists[path] = entries;
        return this;
    }

    /// <summary>Scripts an existing virtual file.</summary>
    public RecordingProbe WithFile(string path)
    {
        _ExistingFiles.Add(path);
        return this;
    }

    /// <inheritdoc/>
    public DriveType DriveTypeOf(string driveRoot)
    {
        _Calls.Enqueue("Drive:" + driveRoot);
        if (_Drives.TryGetValue(driveRoot, out DriveType type))
        {
            return type;
        }

        return FallbackToSystem
            ? SystemFileProbe.Instance.DriveTypeOf(driveRoot)
            : DriveType.Fixed;
    }

    /// <inheritdoc/>
    public PathFact Read(string path)
    {
        _Calls.Enqueue("Read:" + path);
        if (_Facts.TryGetValue(path, out PathFact fact))
        {
            return fact;
        }

        return FallbackToSystem
            ? SystemFileProbe.Instance.Read(path)
            : new PathFact(PathFactKind.Plain);
    }

    /// <inheritdoc/>
    public bool FileExists(string path)
    {
        _Calls.Enqueue("FileExists:" + path);
        if (_ExistingFiles.Contains(path))
        {
            return true;
        }

        return FallbackToSystem && SystemFileProbe.Instance.FileExists(path);
    }

    /// <inheritdoc/>
    public bool FolderExists(string path)
    {
        _Calls.Enqueue("FolderExists:" + path);
        if (_ExistingFolders.Contains(path))
        {
            return true;
        }

        return FallbackToSystem && SystemFileProbe.Instance.FolderExists(path);
    }

    /// <inheritdoc/>
    public IEnumerable<ProbeEntry> List(string folder)
    {
        _Calls.Enqueue("List:" + folder);
        if (_Lists.TryGetValue(folder, out ProbeEntry[]? entries))
        {
            return entries;
        }

        return FallbackToSystem
            ? SystemFileProbe.Instance.List(folder)
            : [];
    }

    /// <inheritdoc/>
    public DateTime FolderWrittenUtc(string folder)
    {
        _Calls.Enqueue("Written:" + folder);
        return FallbackToSystem && !_Lists.ContainsKey(folder)
            ? SystemFileProbe.Instance.FolderWrittenUtc(folder)
            : new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    }
}
