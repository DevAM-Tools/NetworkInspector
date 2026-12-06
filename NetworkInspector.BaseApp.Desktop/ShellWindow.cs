// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>One application window: a web view (<see cref="IShellWebView"/>) that fills the window and shows one page
/// of the
/// application.</summary>
/// <remarks>Lives on the UI thread only. The window has no theme: its template is the web view itself. The main window
/// holds its close
/// until the page confirms; a further window closes at once and reports it, so its widget returns. The engine's events
/// reach the
/// window through the web view as plain values, so the shell's tests raise them on the headless platform.</remarks>
/// <seealso cref="DesktopShell"/>
/// <seealso cref="DesktopBridge"/>
internal sealed class ShellWindow : Window
{
    #region Configuration and state

    /// <summary>The 320 px floor of the responsive UI; a smaller window would clip the shell.</summary>
    private const double _MinimumWidth = 320;

    /// <summary>The shell that owns the window.</summary>
    private readonly DesktopShell _Shell;

    /// <summary>The window's web view.</summary>
    private readonly IShellWebView _WebView;

    /// <summary>The page the window shows.</summary>
    private readonly Uri _Address;

    /// <summary>Whether this is the main window.</summary>
    private readonly bool _IsMain;

    /// <summary>The close callback of a further window, or null.</summary>
    private readonly Action? _Closed;

    /// <summary>Creates a window that shows <paramref name="address"/>.</summary>
    /// <param name="shell">The shell.</param>
    /// <param name="webView">The window's web view; the window owns it.</param>
    /// <param name="address">The page.</param>
    /// <param name="title">The title.</param>
    /// <param name="isMain">Whether this is the main window.</param>
    /// <param name="closed">The close callback of a further window.</param>
    public ShellWindow(DesktopShell shell, IShellWebView webView, Uri address, string title, bool isMain,
        Action? closed)
    {
        _Shell = shell;
        _WebView = webView;
        _Address = address;
        _IsMain = isMain;
        _Closed = closed;
        Title = title;
        MinWidth = _MinimumWidth;

        // The main window always starts maximized (owner rule; no remembered window state); Width and Height are the
        // size that
        // un-maximizing restores, centered on the screen. A further window starts at its own size, not maximized.
        ShellWindowLayout layout = ShellWindowLayout.For(isMain);
        Width = layout.Width;
        Height = layout.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = layout.State;

        // The dark default theme: no white flash before the first frame.
        Background = Brushes.Black;

        // The engine's events, then the clipboard bridge of the page.
        webView.NavigationStarting += OnNavigationStarting;
        webView.NewWindowRequested += OnNewWindowRequested;
        webView.ProcessEnded += OnProcessEnded;
        DesktopBridge bridge = new(webView, shell.ClipboardFor(this), shell.ReadByteCeiling);
        webView.MessageReceived += bridge.OnMessage;

        // No theme: the template is the web view, which fills the client area.
        Template = new FuncControlTemplate<Window>((_, _) => webView.Control);
        webView.Navigate(address);
        Closing += _OnClosing;
        Closed += _OnClosed;
    }

    #endregion

    #region Navigation guard

    /// <summary>Keeps the window on the application's pages; any other top-level navigation leaves for the default
    /// browser.</summary>
    /// <param name="target">The address the page navigates to, or null.</param>
    /// <returns><see langword="true"/> to cancel the navigation.</returns>
    /// <remarks>Internal: the window's reaction to an engine event; the web view calls it.</remarks>
    internal bool OnNavigationStarting(Uri? target)
    {
        // Security: a window that looks like the application must never show a foreign page (phishing in application
        // chrome, a foreign
        // page reading the shared cookie store). The initial about:blank of some engines is allowed.
        if (target is null || _Shell.IsOwnPage(target) || target.AbsoluteUri == "about:blank")
        {
            return false;
        }

        _Shell.OpenExternal(target);
        return true;
    }

    /// <summary>A page asks for a new window: own pages open as a further window, other addresses in the default
    /// browser.</summary>
    /// <param name="target">The address, or null.</param>
    internal void OnNewWindowRequested(Uri? target)
    {
        if (target is null)
        {
            return;
        }

        // A middle click or a deep link: a further window that follows the shared open page; nothing to return on
        // close.
        if (_Shell.IsOwnPage(target))
        {
            _Shell.OpenWindow(target, _Shell.DisplayName, static () => { });
            return;
        }

        _Shell.OpenExternal(target);
    }

    /// <summary>The engine's content process ended (crash, memory pressure): load the page again.</summary>
    /// <param name="reason">Why it ended.</param>
    internal void OnProcessEnded(string reason)
    {
        DesktopLog.ContentProcessEnded(_Shell.Logger, reason);
        _WebView.Navigate(_Address);
    }

    #endregion

    #region Close hold

    /// <summary>Holds the main window's close until the page confirms; other windows and ends of the run close at
    /// once.</summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The close.</param>
    private void _OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_IsMain || _Shell.Stopping)
        {
            return;
        }

        // The operating system shuts down or Avalonia ends the lifetime: never hold that.
        if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
        {
            return;
        }

        e.Cancel = true;
        _Shell.AskToClose();
    }

    /// <summary>A further window closed: report it, so the web package returns its widget.</summary>
    /// <param name="sender">The window.</param>
    /// <param name="e">The event.</param>
    private void _OnClosed(object? sender, EventArgs e)
    {
        if (_Closed is not null)
        {
            _Shell.OnFurtherWindowClosed(_Closed);
        }
    }

    #endregion
}
