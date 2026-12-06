// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The window system the desktop shell runs on: Avalonia's detected platform with the operating system's
/// WebView in a real
/// run (<see cref="AvaloniaDesktopPlatform"/>), the headless platform with a stand-in web view in the shell's
/// tests.</summary>
/// <remarks>Why a seam: the shell's own logic (window layout, close hold, further windows, external addresses,
/// shutdown, the clipboard
/// bridge) is tested without a native window, a WebView process, or the person's clipboard. Thread affinity is stated
/// per member.</remarks>
/// <seealso cref="DesktopShell"/>
/// <seealso cref="IShellWebView"/>
internal interface IDesktopPlatform
{
    /// <summary>Runs the window loop on the calling thread and blocks until <see cref="Shutdown"/> ends it.</summary>
    /// <param name="start">Runs once on the UI thread when the loop runs: the shell shows its main window here.</param>
    /// <returns>The exit code passed to <see cref="Shutdown"/>.</returns>
    int Run(Action start);

    /// <summary>Runs an action on the UI thread later; callable from any thread.</summary>
    /// <param name="action">The action.</param>
    void Post(Action action);

    /// <summary>Ends the loop; <see cref="Run"/> then returns <paramref name="exitCode"/>. UI thread only.</summary>
    /// <param name="exitCode">The exit code.</param>
    void Shutdown(int exitCode);

    /// <summary>Creates the web view of one window. UI thread only.</summary>
    /// <param name="shell">The shell (its data folder and store id).</param>
    /// <returns>The web view; the window owns it.</returns>
    IShellWebView CreateWebView(DesktopShell shell);

    /// <summary>The text clipboard of one window's bridge. UI thread only.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The clipboard.</returns>
    IShellClipboard CreateClipboard(TopLevel window);
}
