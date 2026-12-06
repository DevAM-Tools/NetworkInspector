// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>How a desktop window starts: its state and the size that un-maximizing restores.</summary>
/// <param name="State">Maximized for the main window, Normal for a further window.</param>
/// <param name="Width">Client width in device-independent pixels.</param>
/// <param name="Height">Client height in device-independent pixels.</param>
/// <remarks>Owner rule: the main window always starts maximized; no window state is remembered across starts.
/// Immutable.</remarks>
internal readonly record struct ShellWindowLayout(WindowState State, double Width, double Height)
{
    /// <summary>Restore width of the main window; fits a 1366 × 768 notebook.</summary>
    private const double _MainWidth = 1280;

    /// <summary>Restore height of the main window.</summary>
    private const double _MainHeight = 720;

    /// <summary>Start width of a further (detached widget) window.</summary>
    private const double _FurtherWidth = 480;

    /// <summary>Start height of a further window.</summary>
    private const double _FurtherHeight = 640;

    /// <summary>The start layout of the main window or of a further window.</summary>
    /// <param name="isMain">Whether it is the main window.</param>
    /// <returns>The layout.</returns>
    internal static ShellWindowLayout For(bool isMain) => isMain
        ? new ShellWindowLayout(WindowState.Maximized, _MainWidth, _MainHeight)
        : new ShellWindowLayout(WindowState.Normal, _FurtherWidth, _FurtherHeight);
}
