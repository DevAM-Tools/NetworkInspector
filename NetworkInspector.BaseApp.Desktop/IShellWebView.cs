// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The web view of one window as the window uses it: one control, navigation, script, and the engine's events
/// as plain
/// values.</summary>
/// <remarks>UI thread only. <see cref="NativeShellWebView"/> wraps the operating system's WebView; the shell's tests
/// pass a stand-in and
/// raise the events themselves. Every event has at most one subscriber, the window.</remarks>
/// <seealso cref="ShellWindow"/>
/// <seealso cref="DesktopBridge"/>
internal interface IShellWebView
{
    /// <summary>The control that fills the window.</summary>
    Control Control { get; }

    /// <summary>A top-level navigation starts; the handler returns <see langword="true"/> to cancel it. The address is
    /// null when the
    /// engine names none.</summary>
    event Func<Uri?, bool>? NavigationStarting;

    /// <summary>The page asks for a new window; the engine never opens one of its own. The address is null when the
    /// engine names none.</summary>
    event Action<Uri?>? NewWindowRequested;

    /// <summary>The engine's content process ended (crash, memory pressure); the text says why.</summary>
    event Action<string>? ProcessEnded;

    /// <summary>The page posted a message (its raw text; null when empty).</summary>
    event Action<string?>? MessageReceived;

    /// <summary>Loads an address.</summary>
    /// <param name="address">The address.</param>
    void Navigate(Uri address);

    /// <summary>Runs a script in the page.</summary>
    /// <param name="script">The script.</param>
    /// <returns>A task that completes when the engine ran it.</returns>
    Task ExecuteScriptAsync(string script);
}
