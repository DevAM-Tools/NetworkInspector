// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The operating system's WebView of one window (<see cref="NativeWebView"/>): its data below the identity's
/// default settings
/// location, DevTools closed, and the engine's events handed on as plain values.</summary>
/// <remarks>UI thread only; created by <see cref="AvaloniaDesktopPlatform.CreateWebView"/>.</remarks>
/// <seealso cref="IShellWebView"/>
internal sealed class NativeShellWebView : IShellWebView
{
    /// <summary>The engine control.</summary>
    private readonly NativeWebView _WebView = new();

    /// <summary>The data folder shared by every window of the identity.</summary>
    private readonly string _DataFolder;

    /// <summary>The WebKit data store of the identity (macOS).</summary>
    private readonly Guid _DataStoreId;

    /// <summary>Creates the web view and subscribes to its engine events.</summary>
    /// <param name="dataFolder">The data folder of the identity.</param>
    /// <param name="dataStoreId">The WebKit data store of the identity.</param>
    public NativeShellWebView(string dataFolder, Guid dataStoreId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        _DataFolder = dataFolder;
        _DataStoreId = dataStoreId;

        // Windows: WebView2 only; the legacy EdgeHTML control lacks the clipboard and key behavior this window relies
        // on.
        if (OperatingSystem.IsWindows())
        {
            _WebView.AdapterPreference = [WebViewAdapterType.WebView2];
        }

        _WebView.EnvironmentRequested += _OnEnvironmentRequested;
        _WebView.NavigationStarted += (_, e) => e.Cancel = NavigationStarting?.Invoke(e.Request) ?? false;
        _WebView.NewWindowRequested += (_, e) =>
        {
            // Handled in every case: the engine must never open its own popup window.
            e.Handled = true;
            NewWindowRequested?.Invoke(e.Request);
        };
        _WebView.ProcessTerminated += (_, e) => ProcessEnded?.Invoke(e.Reason?.ToString() ?? "no reason given");
        _WebView.WebMessageReceived += (_, e) => MessageReceived?.Invoke(e.Body);
    }

    /// <inheritdoc/>
    public event Func<Uri?, bool>? NavigationStarting;

    /// <inheritdoc/>
    public event Action<Uri?>? NewWindowRequested;

    /// <inheritdoc/>
    public event Action<string>? ProcessEnded;

    /// <inheritdoc/>
    public event Action<string?>? MessageReceived;

    /// <inheritdoc/>
    public Control Control => _WebView;

    /// <inheritdoc/>
    public void Navigate(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        _WebView.Navigate(address);
    }

    /// <inheritdoc/>
    public async Task ExecuteScriptAsync(string script)
    {
        ArgumentException.ThrowIfNullOrEmpty(script);

        // UI thread: Avalonia objects are thread-affine, so the await keeps the context.
        _ = await _WebView.InvokeScript(script).ConfigureAwait(true);
    }

    /// <summary>Puts the WebView's data below the identity's default settings location and closes the
    /// DevTools.</summary>
    /// <param name="sender">The web view.</param>
    /// <param name="e">The request.</param>
    private void _OnEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        // DevTools stay closed: they would let anyone at the window run script outside the application's UI.
        e.EnableDevTools = false;
        switch (e)
        {
            // One folder for every window: the windows share one browser process and the session cookie ni-session.
            case WindowsWebView2EnvironmentRequestedEventArgs webView2:
                webView2.UserDataFolder = _DataFolder;
                break;
            case GtkWebViewEnvironmentRequestedEventArgs gtk:
                gtk.BaseDataDirectory = Path.Combine(_DataFolder, "data");
                gtk.BaseCacheDirectory = Path.Combine(_DataFolder, "cache");
                break;
            case LinuxWpeWebViewEnvironmentRequestedEventArgs wpe:
                wpe.DataDirectory = Path.Combine(_DataFolder, "data");
                wpe.CacheDirectory = Path.Combine(_DataFolder, "cache");
                break;

            // WebKit on macOS keeps a persistent store where the system puts it; one identifier per identity shares it
            // among the windows.
            case AppleWKWebViewEnvironmentRequestedEventArgs webKit:
                webKit.DataStoreIdentifier = _DataStoreId;
                break;
            default:
                break;
        }
    }
}
