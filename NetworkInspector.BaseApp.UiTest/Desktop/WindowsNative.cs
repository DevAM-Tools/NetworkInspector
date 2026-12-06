// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Desktop;

/// <summary>The top-level windows of a process on Windows: their titles and whether one is maximized (the release
/// gate's check of the
/// real desktop window).</summary>
/// <remarks>Windows only; stateless; thread-safe. Walks the top-level windows with <c>FindWindowExW</c> (no callback
/// needed).</remarks>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static partial class WindowsWindows
{
    /// <summary>The titles of the visible top-level windows of a process.</summary>
    /// <param name="processId">The process.</param>
    /// <returns>The titles.</returns>
    public static IReadOnlyList<string> Titles(int processId) => [.. _Windows(processId).Select(static window => window
        .Title)];

    /// <summary>Whether the visible top-level window of the process with that title is maximized.</summary>
    /// <param name="processId">The process.</param>
    /// <param name="title">The exact title.</param>
    /// <returns><see langword="true"/> when such a window exists and the system reports it maximized.</returns>
    public static bool IsMaximized(int processId, string title)
    {
        foreach ((nint window, string text) in _Windows(processId))
        {
            if (string.Equals(text, title, StringComparison.Ordinal))
            {
                return _IsZoomed(window) != 0;
            }
        }

        return false;
    }

    /// <summary>The visible top-level windows of a process with their titles.</summary>
    /// <param name="processId">The process.</param>
    /// <returns>The windows.</returns>
    private static List<(nint Window, string Title)> _Windows(int processId)
    {
        List<(nint, string)> found = [];
        ushort[] buffer = new ushort[512];
        for (nint window = _FindWindowExW(0, 0, null, null); window != 0; window = _FindWindowExW(0, window, null,
            null))
        {
            _ = _GetWindowThreadProcessId(window, out uint owner);
            if (owner != (uint)processId || _IsWindowVisible(window) == 0)
            {
                continue;
            }

            int length = _GetWindowTextW(window, ref buffer[0], buffer.Length);
            found.Add((window, new string(MemoryMarshal.Cast<ushort, char>(buffer.AsSpan(0, Math.Max(0, length))))));
        }

        return found;
    }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint _FindWindowExW(nint parent, nint after, string? className, string? title);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static partial uint _GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll", EntryPoint = "IsWindowVisible")]
    private static partial int _IsWindowVisible(nint window);

    [LibraryImport("user32.dll", EntryPoint = "IsZoomed")]
    private static partial int _IsZoomed(nint window);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static partial int _GetWindowTextW(nint window, ref ushort text, int maxCount);
}
