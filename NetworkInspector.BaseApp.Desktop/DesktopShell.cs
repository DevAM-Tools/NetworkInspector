// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>The desktop window of an application on the base: one main window and any number of further windows, each
/// showing a page
/// of the application's own loopback address in the operating system's WebView.</summary>
/// <remarks>Lifecycle: created once by dependency injection; <see cref="Run"/> runs at most once per process and blocks
/// until every
/// window is closed. Thread safety: <see cref="TryCheckWebView"/> is stateless; <see cref="OpenWindow"/> may be called
/// from any thread,
/// also before <see cref="Run"/> shows the main window (the window then opens right after it); every Avalonia object is
/// touched on the
/// UI thread only. Shared state: <see cref="_Pending"/>, <see cref="_Started"/>, and <see cref="_Stopping"/> are
/// guarded by
/// <see cref="_WindowsLock"/> (a short critical section without I/O, because <see cref="OpenWindow"/> races the start
/// of the loop);
/// <see cref="_Asking"/> and <see cref="_Ran"/> are single words changed with <see cref="Interlocked"/>.
/// Architecture: docs/architecture.md § BaseApp.Desktop.</remarks>
/// <seealso cref="ShellWindow"/>
/// <seealso cref="WebViewRuntime"/>
internal sealed class DesktopShell : IDesktopShell
{
    #region Configuration and state

    /// <summary>Guards the window bookkeeping that <see cref="OpenWindow"/> shares with the UI thread.</summary>
    private readonly Lock _WindowsLock = new();

    /// <summary>Windows asked for before the loop showed the main window; opened by the startup handler.</summary>
    private readonly List<PendingWindow> _Pending = [];

    /// <summary>The application's identity: display name for titles, settings folder name for the data
    /// folder.</summary>
    private readonly ApplicationIdentity _Identity;

    /// <summary>Diagnostic log; external opens and failures go here, never to the person.</summary>
    private readonly ILogger _Logger;

    /// <summary>1 once <see cref="Run"/> was entered.</summary>
    private int _Ran;

    /// <summary>1 while the page asks whether to close; a second close click meanwhile does nothing.</summary>
    private int _Asking;

    /// <summary><see langword="true"/> once the main window is shown; guarded by <see cref="_WindowsLock"/>.</summary>
    private bool _Started;

    /// <summary><see langword="true"/> once the application ends; windows then close without asking or returning
    /// widgets.</summary>
    private bool _Stopping;

    /// <summary>The application's own address; set at the start of <see cref="Run"/>.</summary>
    private LoopbackOrigin _Origin;

    /// <summary>The page's close question; set at the start of <see cref="Run"/>.</summary>
    private Func<ValueTask<bool>>? _ConfirmClose;

    /// <summary>The main window once shown; UI thread only (its launcher opens external addresses).</summary>
    private ShellWindow? _Main;

    /// <summary>Where an external address goes: the application's opener, or null for the system's default
    /// handler.</summary>
    private readonly IExternalOpener? _Opener;

    /// <summary>The window system: Avalonia's detected platform in a run, the headless one in the shell's
    /// tests.</summary>
    private readonly IDesktopPlatform _Platform;

    /// <summary>Creates the shell of one application.</summary>
    /// <param name="identity">The application's identity.</param>
    /// <param name="logger">The diagnostic log.</param>
    /// <param name="opener">Opens external addresses instead of the system's default handler, or null for that
    /// handler.</param>
    /// <param name="platform">The window system the windows run on.</param>
    /// <param name="readByteCeiling">Optional callback returning the live <c>ui.clipboardReadSize</c> ceiling for
    /// clipboard reads.</param>
    /// <exception cref="ArgumentNullException"><paramref name="identity"/>, <paramref name="logger"/>, or
    /// <paramref name="platform"/> is
    /// null.</exception>
    public DesktopShell(ApplicationIdentity identity, ILogger logger, IExternalOpener? opener,
        IDesktopPlatform platform,
        Func<long>? readByteCeiling = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(platform);
        _Opener = opener;
        _Identity = identity;
        _Logger = logger;
        _Platform = platform;
        ReadByteCeiling = readByteCeiling;
        DataFolder = DesktopDataFolder.For(identity);
        DataStoreId = DesktopDataFolder.StoreIdFor(identity);
    }

    /// <summary>Live <c>ui.clipboardReadSize</c> ceiling callback for each window's <see cref="DesktopBridge"/>, or
    /// null when unbound.</summary>
    internal Func<long>? ReadByteCeiling { get; }

    /// <summary>The WebView data folder below the user's default settings location of the identity.</summary>
    internal string DataFolder { get; }

    /// <summary>The WebKit data store identifier of the identity (macOS).</summary>
    internal Guid DataStoreId { get; }

    /// <summary>The diagnostic log (the windows write through it).</summary>
    internal ILogger Logger => _Logger;

    /// <summary><see langword="true"/> once the application ends.</summary>
    internal bool Stopping
    {
        get
        {
            lock (_WindowsLock)
            {
                return _Stopping;
            }
        }
    }

    /// <summary>The display name of the application, the title of windows the page opens itself.</summary>
    internal string DisplayName => _Identity.DisplayName;

    #endregion

    #region Availability

    /// <inheritdoc/>
    public bool TryCheckWebView([NotNullWhen(false)] out string? missing) => WebViewRuntime.TryCheck(out missing);

    #endregion

    #region Window loop

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Called a second time in this process.</exception>
    public int Run(Uri startAddress, Func<ValueTask<bool>> confirmClose, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(startAddress);
        ArgumentNullException.ThrowIfNull(confirmClose);

        // Invariant: Avalonia sets its platform up once per process; a second loop would fail inside Avalonia.
        if (Interlocked.Exchange(ref _Ran, 1) != 0)
        {
            throw new InvalidOperationException("The desktop shell runs once per process.");
        }

        _Origin = LoopbackOrigin.From(startAddress);
        _ConfirmClose = confirmClose;

        // Windows: OLE (clipboard, drag and drop) needs a single-threaded apartment, and an async Main runs on an MTA
        // thread whose
        // apartment cannot change; a dedicated STA thread runs the loop and this thread waits for it. macOS needs the
        // process main
        // thread, which is the caller (BaseApp.RunAsync documents it); Linux takes any thread.
        if (OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            int exitCode = 0;
            Thread ui = new(() => exitCode = _RunLoop(startAddress, stop)) { Name = "Desktop UI", IsBackground = false };
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            ui.Join();
            return exitCode;
        }

        return _RunLoop(startAddress, stop);
    }

    /// <summary>Runs the platform's window loop on the current thread and blocks until it ends.</summary>
    /// <param name="startAddress">The start address.</param>
    /// <param name="stop">The application's stop.</param>
    /// <returns>The loop's exit code; 0 for a normal end.</returns>
    private int _RunLoop(Uri startAddress, CancellationToken stop) => _Platform.Run(() => _OnStartup(startAddress,
        stop));

    /// <summary>Shows the main window, opens the windows asked for meanwhile, and hooks the application's
    /// stop.</summary>
    /// <param name="startAddress">The start address.</param>
    /// <param name="stop">The application's stop.</param>
    private void _OnStartup(Uri startAddress, CancellationToken stop)
    {
        // The application may have stopped while the platform started (Ctrl+C during start): end at once.
        if (stop.IsCancellationRequested)
        {
            _ShutDown();
            return;
        }

        ShellWindow main = new(this, _Platform.CreateWebView(this), startAddress, _Identity.DisplayName, isMain: true,
            closed: null);
        _Main = main;
        main.Show();

        // Drain the windows asked for before the start.
        List<PendingWindow> pending;
        lock (_WindowsLock)
        {
            _Started = true;
            pending = [.. _Pending];
            _Pending.Clear();
        }

        foreach (PendingWindow window in pending)
        {
            _Show(window);
        }

        // app.exit, Ctrl+C, and a failed host all cancel the token; it fires on any thread, so the shutdown is posted.
        _ = stop.Register(() => _Platform.Post(_ShutDown));
    }

    /// <summary>Ends the loop: every window closes without asking and without returning widgets.</summary>
    private void _ShutDown()
    {
        lock (_WindowsLock)
        {
            _Stopping = true;
        }

        _Platform.Shutdown(0);
    }

    #endregion

    #region Further windows

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="address"/> is not a page of the application's own
    /// address.</exception>
    /// <exception cref="InvalidOperationException">Called before <see cref="Run"/>.</exception>
    public void OpenWindow(Uri address, string title, Action closed)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(closed);
        if (Volatile.Read(ref _Ran) == 0)
        {
            throw new InvalidOperationException("OpenWindow needs the window loop: call Run first.");
        }

        // Security: an application window shows only this application's pages; a foreign address would get the window's
        // chrome and
        // the shared cookie store. A caller that passes one has a bug.
        if (!_Origin.IsSameOrigin(address))
        {
            throw new ArgumentException("Only pages of the application's own address open in a desktop window.", nameof(address));
        }

        PendingWindow window = new(address, title, closed);
        lock (_WindowsLock)
        {
            if (_Stopping)
            {
                return;
            }

            if (!_Started)
            {
                _Pending.Add(window);
                return;
            }
        }

        _Platform.Post(() => _Show(window));
    }

    /// <summary>Creates and shows one further window on the UI thread.</summary>
    /// <param name="window">The window.</param>
    private void _Show(PendingWindow window)
    {
        if (Stopping)
        {
            return;
        }

        ShellWindow shown = new(this, _Platform.CreateWebView(this), window.Address, window.Title, isMain: false, window
            .Closed);
        shown.Show();
    }

    /// <summary>Runs a further window's close callback off the UI thread, unless the application ends.</summary>
    /// <param name="closed">The callback.</param>
    /// <remarks>The callback is web package code (it returns the widget through a command); a failure is logged, never
    /// raised on the
    /// UI thread.</remarks>
    internal void OnFurtherWindowClosed(Action closed)
    {
        if (Stopping)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                closed();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                DesktopLog.WindowCallbackFailed(_Logger, exception);
            }
        });
    }

    /// <summary>A window asked for before the main window was shown.</summary>
    /// <param name="Address">The page.</param>
    /// <param name="Title">The title.</param>
    /// <param name="Closed">The close callback.</param>
    private sealed record PendingWindow(Uri Address, string Title, Action Closed);

    #endregion

    #region Close hold

    /// <summary>Asks the page whether to close; called by the main window when the person closes it.</summary>
    /// <remarks>A confirmed close needs nothing more here: the page runs <c>app.exit</c>, whose stop reaches
    /// <see cref="_ShutDown"/>. A failed question must not trap the person: the window then ends the run.</remarks>
    internal void AskToClose()
    {
        // Invariant: one question at a time.
        if (Interlocked.Exchange(ref _Asking, 1) != 0)
        {
            return;
        }

        _ = Task.Run(_AskAsync);
    }

    /// <summary>Runs the page's close question on the pool and handles its failure.</summary>
    /// <returns>A task.</returns>
    private async Task _AskAsync()
    {
        try
        {
            bool confirmed = await _ConfirmClose!().ConfigureAwait(false);
            DesktopLog.CloseAnswered(_Logger, confirmed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            DesktopLog.ConfirmFailed(_Logger, exception);
            _Platform.Post(_ShutDown);
        }
        finally
        {
            Volatile.Write(ref _Asking, 0);
        }
    }

    #endregion

    #region External addresses

    /// <summary>Opens an address that must not load in an application window in the default handler of the
    /// system.</summary>
    /// <param name="target">An absolute address that is not a page of the application.</param>
    internal void OpenExternal(Uri target)
    {
        // Security: only web and mail addresses leave; file, javascript, data, and custom schemes are dropped, so a
        // page cannot start
        // a local program through the window. Rejected: asking the person per scheme (no use for a local tool).
        // Residual risk: the
        // default browser opens a web address a plugin page links to, as in web mode.
        if (!ExternalAddress.IsAllowed(target))
        {
            DesktopLog.ExternalRefused(_Logger, target.Scheme);
            return;
        }

        // Only scheme and host are logged: a full address may carry a token of another site.
        DesktopLog.ExternalOpened(_Logger, target.Scheme, target.Host);
        if (_Opener is not null)
        {
            _Opener.Open(target);
            return;
        }

        if (_Main is { } main)
        {
            _ = main.Launcher.LaunchUriAsync(target);
        }
    }

    /// <summary>The text clipboard of one window's bridge, from the platform.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The clipboard.</returns>
    internal IShellClipboard ClipboardFor(TopLevel window) => _Platform.CreateClipboard(window);

    /// <summary><see langword="true"/> when <paramref name="address"/> is a page of the application's own
    /// address.</summary>
    /// <param name="address">The address.</param>
    /// <returns>Whether it is an own page.</returns>
    internal bool IsOwnPage(Uri address) => _Origin.IsSameOrigin(address);

    #endregion
}

/// <summary>The Avalonia application object of the desktop window: no theme, no XAML; windows template
/// themselves.</summary>
/// <remarks>A theme package (Fluent, Simple) would be one more dependency for a window whose only content is the
/// WebView.</remarks>
internal sealed class DesktopApplication : Application;
