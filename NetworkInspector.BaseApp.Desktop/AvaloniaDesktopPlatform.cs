// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The window system of a real desktop run: Avalonia's detected platform and the operating system's
/// WebView.</summary>
/// <remarks>One run per instance (Avalonia sets its platform up once per process; <see cref="DesktopShell"/> guards
/// that). The lifetime is
/// written on the UI thread by the configure callback before the loop starts and read there only.
/// Sync: NetworkInspector.BaseApp.Desktop/README.md § What the window does (the removed variables).</remarks>
/// <seealso cref="IDesktopPlatform"/>
internal sealed class AvaloniaDesktopPlatform : IDesktopPlatform
{
    /// <summary>The prefix of every WebView2 override variable: browser arguments (a debugging port), the browser
    /// executable, the data
    /// folder, the release channel, the script debugger.</summary>
    internal const string WebView2Prefix = "WEBVIEW2_";

    /// <summary>WebKit's remote inspector servers (Linux), which open the window's pages to a remote
    /// debugger.</summary>
    internal static readonly string[] ExactOverrides = ["WEBKIT_INSPECTOR_SERVER", "WEBKIT_INSPECTOR_HTTP_SERVER"];

    /// <summary>The Avalonia lifetime of the loop; set on the UI thread before the loop starts.</summary>
    private IClassicDesktopStyleApplicationLifetime? _Lifetime;

    /// <summary>Removes the engine override variables from this process's environment, before any engine reads
    /// them.</summary>
    /// <remarks>Security: a variable set by another program, a shortcut, or a parent process could open a debugging
    /// port into the
    /// window or point the engine at another browser or data folder. Mitigation: the variables are removed from this
    /// process before the
    /// first WebView starts; no value is read. Rejected: honoring them for diagnostics (no use for the people who run a
    /// local tool, and
    /// the owner's rule: no behavior from the environment). Residual risk: none for these names; rendering workarounds
    /// such as
    /// WEBKIT_DISABLE_DMABUF_RENDERER stay, because removing them breaks the window on some Linux machines.</remarks>
    internal static void RemoveEngineOverrides()
    {
        // Collect the names first, then remove them: the walk sees one consistent copy of the environment.
        List<string> names = [];
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name && _IsOverride(name))
            {
                names.Add(name);
            }
        }

        foreach (string name in names)
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    /// <summary>Whether a variable name is an engine override.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> for <see cref="WebView2Prefix"/> names and
    /// <see cref="ExactOverrides"/>.</returns>
    private static bool _IsOverride(string name)
    {
        // Windows treats variable names case-insensitively; WebKit's names are Linux names and compared exactly.
        if (name.StartsWith(WebView2Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string exact in ExactOverrides)
        {
            if (string.Equals(name, exact, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public int Run(Action start)
    {
        ArgumentNullException.ThrowIfNull(start);
        RemoveEngineOverrides();
        return AppBuilder.Configure(static () => new DesktopApplication())
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime([], lifetime =>
            {
                _Lifetime = lifetime;

                // The windows decide when the application ends, never Avalonia's last-window rule: the main window's
                // close is held
                // until the page confirms.
                lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                lifetime.Startup += (_, _) => start();
            });
    }

    /// <inheritdoc/>
    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    /// <inheritdoc/>
    public void Shutdown(int exitCode) => _Lifetime?.Shutdown(exitCode);

    /// <inheritdoc/>
    public IShellWebView CreateWebView(DesktopShell shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        return new NativeShellWebView(shell.DataFolder, shell.DataStoreId);
    }

    /// <inheritdoc/>
    public IShellClipboard CreateClipboard(TopLevel window) => new WindowClipboard(window);
}
