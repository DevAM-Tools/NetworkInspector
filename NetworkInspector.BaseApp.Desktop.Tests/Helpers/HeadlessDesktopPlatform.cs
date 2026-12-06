// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop.Tests.Helpers;

/// <summary>The entry type of the headless session: the desktop package's application object on Avalonia's headless
/// platform.</summary>
public static class HeadlessApp
{
    /// <summary>The app builder the session starts (the name Avalonia's headless session looks for).</summary>
    /// <returns>The builder.</returns>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<DesktopApplication>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
}

/// <summary>The desktop shell's window system in tests: Avalonia's headless platform (no native window, an in-memory
/// clipboard) and a
/// <see cref="FakeShellWebView"/> per window.</summary>
/// <remarks>One headless session per test process, shared by every shell run (Avalonia sets a platform up once per
/// process). Thread
/// safety: <see cref="Run"/> blocks its caller on a <see cref="ManualResetEventSlim"/> that <see cref="Shutdown"/> sets
/// (waiting is the
/// contract of <c>Run</c>); the web views go through a <see cref="System.Threading.Channels.Channel{T}"/> from the UI
/// thread to the
/// test. One run per instance.</remarks>
internal sealed class HeadlessDesktopPlatform : IDesktopPlatform, IDisposable
{
    /// <summary>The headless session of this test process.</summary>
    private static readonly Lazy<HeadlessUnitTestSession> _Session = new(static () => HeadlessUnitTestSession.StartNew(
        typeof(HeadlessApp)));

    /// <summary>Set once the loop ends.</summary>
    private readonly ManualResetEventSlim _Ended = new();

    /// <summary>The web views in the order the windows were created.</summary>
    private readonly System.Threading.Channels.Channel<FakeShellWebView> _WebViews = System.Threading.Channels.Channel
        .CreateUnbounded<FakeShellWebView>();

    /// <summary>The exit code passed to <see cref="Shutdown"/>; written before <see cref="_Ended"/> is set.</summary>
    private int _ExitCode;

    /// <summary>A failure of the start action; written before <see cref="_Ended"/> is set.</summary>
    private Exception? _StartFailure;

    /// <summary>Runs a function on the headless UI thread and returns its result.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="function">The function.</param>
    /// <returns>The result.</returns>
    public static Task<T> OnUiAsync<T>(Func<T> function) => _Session.Value.Dispatch(function, CancellationToken.None);

    /// <summary>Runs an asynchronous function on the headless UI thread and returns its result.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="function">The function.</param>
    /// <returns>The result.</returns>
    public static Task<T> OnUiAsync<T>(Func<Task<T>> function) => _Session.Value.Dispatch(function, CancellationToken
        .None);

    /// <summary>Waits for the web view of the next window the shell creates; bounded, 10 s.</summary>
    /// <returns>The web view.</returns>
    public async Task<FakeShellWebView> NextWebViewAsync() =>
        await _WebViews.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    /// <inheritdoc/>
    public int Run(Action start)
    {
        ArgumentNullException.ThrowIfNull(start);
        _ = _Session.Value.Dispatch(() =>
        {
            try
            {
                start();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _StartFailure = exception;
                _Ended.Set();
            }
        }, CancellationToken.None);

        // The contract of Run: block until the loop ends. Bounded here, so a broken test never leaves a test process
        // that cannot end
        // (the shell's loop thread is a foreground thread, as in a real run).
        if (!_Ended.Wait(TimeSpan.FromMinutes(2)))
        {
            throw new TimeoutException("The shell's loop did not end within 2 minutes.");
        }

        return _StartFailure is null
            ? Volatile.Read(ref _ExitCode)
            : throw new InvalidOperationException("The shell's start failed on the headless platform.", _StartFailure);
    }

    /// <inheritdoc/>
    /// <remarks>Through the session: the headless session runs the UI thread's jobs only while it dispatches work of
    /// its own, so a
    /// plain <c>Dispatcher.UIThread.Post</c> from another thread would wait for the next dispatch.</remarks>
    public void Post(Action action) => _ = _Session.Value.Dispatch(action, CancellationToken.None);

    /// <inheritdoc/>
    public void Shutdown(int exitCode)
    {
        Volatile.Write(ref _ExitCode, exitCode);
        _ = _WebViews.Writer.TryComplete();
        _Ended.Set();
    }

    /// <inheritdoc/>
    public IShellWebView CreateWebView(DesktopShell shell)
    {
        FakeShellWebView webView = new();
        _ = _WebViews.Writer.TryWrite(webView);
        return webView;
    }

    /// <summary>The one in-memory clipboard of this platform's windows (the person's clipboard is never
    /// touched).</summary>
    public MemoryClipboard Clipboard { get; } = new();

    /// <inheritdoc/>
    public IShellClipboard CreateClipboard(TopLevel window) => Clipboard;

    /// <inheritdoc/>
    public void Dispose() => _Ended.Dispose();
}

/// <summary>A text clipboard in memory. Thread-safe: one volatile reference.</summary>
internal sealed class MemoryClipboard : IShellClipboard
{
    /// <summary>The text, or null.</summary>
    private volatile string? _Text;

    /// <summary>The text, or null when none was set.</summary>
    public string? Text
    {
        get => _Text;
        set => _Text = value;
    }

    /// <inheritdoc/>
    public Task SetTextAsync(string text)
    {
        _Text = text;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<string?> TryGetTextAsync() => Task.FromResult(_Text);
}

/// <summary>A stand-in web view: records navigations and scripts, raises the engine's events on request, and knows its
/// window.</summary>
/// <remarks>UI thread only, like the real one; the recorded lists are read through
/// <see cref="HeadlessDesktopPlatform.OnUiAsync"/>.</remarks>
internal sealed class FakeShellWebView : IShellWebView
{
    /// <summary>The navigation handler (the window's).</summary>
    private Func<Uri?, bool>? _NavigationStarting;

    /// <inheritdoc/>
    public Control Control { get; } = new Border();

    /// <summary>Every address loaded, in order.</summary>
    public List<Uri> Navigated { get; } = [];

    /// <summary>Every script run, in order.</summary>
    public List<string> Scripts { get; } = [];

    /// <summary>The window that subscribed to the engine events.</summary>
    public ShellWindow? Window => _NavigationStarting?.Target as ShellWindow;

    /// <inheritdoc/>
    public event Func<Uri?, bool>? NavigationStarting
    {
        add => _NavigationStarting += value;
        remove => _NavigationStarting -= value;
    }

    /// <inheritdoc/>
    public event Action<Uri?>? NewWindowRequested;

    /// <inheritdoc/>
    public event Action<string>? ProcessEnded;

    /// <inheritdoc/>
    public event Action<string?>? MessageReceived;

    /// <inheritdoc/>
    public void Navigate(Uri address) => Navigated.Add(address);

    /// <inheritdoc/>
    public Task ExecuteScriptAsync(string script)
    {
        Scripts.Add(script);
        return Task.CompletedTask;
    }

    /// <summary>Raises a top-level navigation as the engine would.</summary>
    /// <param name="target">The address.</param>
    /// <returns>Whether the window cancelled it.</returns>
    public bool RaiseNavigation(Uri? target) => _NavigationStarting is { } handler && handler(target);

    /// <summary>Raises a new-window request.</summary>
    /// <param name="target">The address.</param>
    public void RaiseNewWindow(Uri? target) => NewWindowRequested?.Invoke(target);

    /// <summary>Raises the end of the content process.</summary>
    /// <param name="reason">Why.</param>
    public void RaiseProcessEnded(string reason) => ProcessEnded?.Invoke(reason);

    /// <summary>Raises a page message.</summary>
    /// <param name="body">The raw message.</param>
    public void RaiseMessage(string? body) => MessageReceived?.Invoke(body);
}

/// <summary>A logger that keeps every line it gets. Thread-safe: one lock around the list.</summary>
internal sealed class RecordingLogger : ILogger
{
    /// <summary>Guards <see cref="_Lines"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The formatted lines.</summary>
    private readonly List<string> _Lines = [];

    /// <summary>A copy of the lines so far.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_Lock)
            {
                return [.. _Lines];
            }
        }
    }

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState,
        Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        string line = formatter(state, exception);
        lock (_Lock)
        {
            _Lines.Add(line);
        }
    }
}
