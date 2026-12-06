// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Testing.TestRun;

/// <summary>The temporary folders of a test process: one run folder per process below
/// <c>%TEMP%/NetworkInspector.TestRun/runs/</c>, held by a lock file while the process lives, and removed by the next
/// run when it
/// could not be removed at the end. Thread-safe: the run folder is claimed once (<see cref="System.Lazy{T}"/>), and
/// folder names
/// come from an <see cref="System.Threading.Interlocked"/> counter.</summary>
/// <remarks>Why: a test that deletes its folder at the end fails on Windows while a plugin assembly of the folder is
/// still loaded
/// or a child process still holds a file; before this type every run left several hundred folders in <c>%TEMP%</c>, and
/// the
/// operating system never removes them (2026-11-19: 22,566 folders, about 10 GB). Now a failed delete costs nothing:
/// the folder
/// sits below the run folder, and the first session of a later run deletes every run folder whose lock no process
/// holds.
/// The lock is a file opened with <see cref="System.IO.FileShare.None"/> (an exclusive <c>flock</c> on Linux and
/// macOS), so it ends
/// with the process, also after a crash. The lock file is created before its folder, so a folder without a lock file
/// belongs to
/// no live process. Compiled into every test project through <c>Directory.Build.targets</c>, so names are written in
/// full.
/// Sync: custom_instructions.md § Test runs (temporary folders only through this type); README.md § Build From Source;
/// NetworkInspector.BaseApp.Tests/TestRun/TestCodeHygieneTests.cs (the calls this type replaces).</remarks>
public static class TestRunTemp
{
    #region Run folder of this process

    /// <summary>The folder that holds the run folders of every test process of this user.</summary>
    internal static string RunsFolder { get; } = System.IO.Path.Combine(TestRunBudget.SlotFolder, "runs");

    /// <summary>The lock that marks this process's run folder as live; never disposed, so it lasts until the process
    /// ends.</summary>
    private static System.IO.FileStream? _Lock;

    /// <summary>This process's run folder, claimed on first use.</summary>
    private static readonly System.Lazy<string> _Root = new(_ClaimOwn, System.Threading.LazyThreadSafetyMode
        .ExecutionAndPublication);

    /// <summary>The last number given to a folder of <see cref="CreateFolder"/>.</summary>
    private static long _Next;

    /// <summary>The run folder of this test process; created on first use. Use it where a test needed
    /// <c>Path.GetTempPath()</c>.</summary>
    public static string Root => _Root.Value;

    /// <summary>Whether this process holds the lock of its run folder (claimed by the first use of
    /// <see cref="Root"/>).</summary>
    public static bool HoldsLock => System.Threading.Volatile.Read(ref _Lock) is not null;

    /// <summary>Creates a new, empty folder below <see cref="Root"/>; replaces
    /// <c>Directory.CreateTempSubdirectory</c>.</summary>
    /// <param name="prefix">The start of the folder name, for example <c>ni-cli-</c>; empty for none. No path
    /// separator.</param>
    /// <returns>The new folder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> holds a path separator or a character a file name
    /// cannot hold.</exception>
    public static System.IO.DirectoryInfo CreateFolder(string prefix = "")
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix.AsSpan().IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("The prefix must be part of a file name.", nameof(prefix));
        }

        // Only this process writes below its run folder, so the counter alone makes the name new.
        long number = System.Threading.Interlocked.Increment(ref _Next);
        string name = prefix + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Root, name));
    }

    /// <summary>Claims this process's run folder and keeps its lock.</summary>
    /// <returns>The run folder.</returns>
    private static string _ClaimOwn()
    {
        RunFolderClaim claim = Claim(RunsFolder);
        _Lock = claim.Lock;
        return claim.Path;
    }

    #endregion

    #region Claim and sweep

    /// <summary>Creates a run folder in <paramref name="runsFolder"/> with its lock file <c>&lt;folder&gt;.lock</c>,
    /// opened
    /// exclusively.</summary>
    /// <param name="runsFolder">The folder of the run folders; created when missing.</param>
    /// <returns>The run folder and its lock; the folder counts as live while the lock is open.</returns>
    /// <exception cref="ArgumentException"><paramref name="runsFolder"/> is null, empty, or white space.</exception>
    /// <exception cref="System.IO.IOException">The folder cannot be created.</exception>
    public static RunFolderClaim Claim(string runsFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runsFolder);
        _ = System.IO.Directory.CreateDirectory(runsFolder);
        while (true)
        {
            // The process id names the owner for a person who looks; the random part keeps a reused id apart.
            string name = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-"
                + System.IO.Path.GetFileNameWithoutExtension(System.IO.Path.GetRandomFileName());
            string folder = System.IO.Path.Combine(runsFolder, name);
            System.IO.FileStream @lock;
            try
            {
                // CreateNew: a name that exists belongs to someone else; the lock exists before the folder (see the
                // type's remarks).
                @lock = new System.IO.FileStream(folder + ".lock", System.IO.FileMode.CreateNew, System.IO.FileAccess
                    .ReadWrite,
                    System.IO.FileShare.None);
            }
            catch (System.IO.IOException) when (System.IO.File.Exists(folder + ".lock"))
            {
                continue;
            }

            _ = System.IO.Directory.CreateDirectory(folder);
            return new RunFolderClaim(folder, @lock);
        }
    }

    /// <summary>Deletes the run folders in <paramref name="runsFolder"/> whose lock no process holds, and folders
    /// without a lock
    /// file.</summary>
    /// <param name="runsFolder">The folder of the run folders; nothing happens when it is missing.</param>
    /// <param name="keep">A run folder that stays whatever its lock says (this process's own), or null.</param>
    /// <returns>The run folders deleted.</returns>
    /// <exception cref="ArgumentException"><paramref name="runsFolder"/> is null, empty, or white space.</exception>
    /// <remarks>A folder that cannot be deleted now (a file still held by a process that outlived its run) stays with
    /// its lock file,
    /// and the next sweep tries again; nothing is lost by waiting, so the sweep reports only what it deleted.</remarks>
    public static int Sweep(string runsFolder, string? keep)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runsFolder);
        if (!System.IO.Directory.Exists(runsFolder))
        {
            return 0;
        }

        int deleted = 0;

        // Run folders with a lock file: deleted when the lock can be taken, that is when its process has ended.
        foreach (string lockFile in System.IO.Directory.EnumerateFiles(runsFolder, "*.lock"))
        {
            string folder = lockFile[..^".lock".Length];
            if (_IsSame(folder, keep) || !_TryTakeLock(lockFile, out System.IO.FileStream? probe))
            {
                continue;
            }

            bool removed;
            using (probe)
            {
                removed = _TryDelete(folder);
            }

            if (removed && _TryDeleteFile(lockFile))
            {
                deleted++;
            }
        }

        // Folders without a lock file: their lock was removed, so no live process owns them.
        foreach (string folder in System.IO.Directory.EnumerateDirectories(runsFolder))
        {
            if (!_IsSame(folder, keep) && !System.IO.File.Exists(folder + ".lock") && _TryDelete(folder))
            {
                deleted++;
            }
        }

        return deleted;
    }

    /// <summary>Opens a lock file exclusively, which succeeds only when no process holds it.</summary>
    /// <param name="lockFile">The lock file.</param>
    /// <param name="probe">The open lock when the method returns true.</param>
    /// <returns>True when the lock was free.</returns>
    private static bool _TryTakeLock(string lockFile, [System.Diagnostics.CodeAnalysis.NotNullWhen(
        true)] out System.IO.FileStream? probe)
    {
        try
        {
            probe = new System.IO.FileStream(lockFile, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System
                .IO.FileShare.None);
            return true;
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            // Held by a live run, or removed by another sweep a moment ago.
            probe = null;
            return false;
        }
    }

    /// <summary>Deletes a folder with everything in it.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>True when the folder is gone.</returns>
    private static bool _TryDelete(string folder)
    {
        try
        {
            if (System.IO.Directory.Exists(folder))
            {
                System.IO.Directory.Delete(folder, recursive: true);
            }

            return true;
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            // A file is still held: the next sweep tries again (see Sweep).
            return false;
        }
    }

    /// <summary>Deletes a lock file after its folder.</summary>
    /// <param name="lockFile">The lock file.</param>
    /// <returns>True when the file is gone.</returns>
    private static bool _TryDeleteFile(string lockFile)
    {
        try
        {
            System.IO.File.Delete(lockFile);
            return true;
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            // Another sweep holds it for a moment; its folder is gone already, and that sweep or the next removes the
            // file.
            return false;
        }
    }

    /// <summary>Whether two folder paths name the same folder.</summary>
    /// <param name="folder">A folder.</param>
    /// <param name="other">Another folder, or null.</param>
    /// <returns>True when both name the same folder.</returns>
    private static bool _IsSame(string folder, string? other) =>
        other is not null && string.Equals(System.IO.Path.GetFullPath(folder), System.IO.Path.GetFullPath(other),
            OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal);

    #endregion

    #region Session hooks

    /// <summary>Claims this process's run folder and deletes the run folders of ended test processes before the first
    /// test.</summary>
    [global::TUnit.Core.Before(global::TUnit.Core.HookType.TestSession)]
    public static void SweepEndedRuns() => _ = Sweep(RunsFolder, Root);

    /// <summary>Deletes this process's run folder after the last test; what is still held stays for the next run's
    /// sweep.</summary>
    /// <remarks>The lock stays open until the process ends, so no sweep of a parallel run removes the folder while
    /// files of this
    /// process may still be released.</remarks>
    [global::TUnit.Core.After(global::TUnit.Core.HookType.TestSession)]
    public static void DeleteOwnFolder() => _ = _TryDelete(Root);

    #endregion
}

/// <summary>A claimed run folder and the open lock that marks it as live. Dispose ends the claim; the folder then
/// belongs to the
/// next sweep. Not thread-safe; one owner.</summary>
/// <param name="Path">The run folder.</param>
/// <param name="Lock">The exclusively opened lock file <c>&lt;Path&gt;.lock</c>.</param>
public sealed record RunFolderClaim(string Path, System.IO.FileStream Lock) : IDisposable
{
    /// <summary>Closes the lock.</summary>
    public void Dispose() => Lock.Dispose();
}
