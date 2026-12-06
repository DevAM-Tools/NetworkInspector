// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop.Tests.Helpers;

/// <summary>Records what the shell asked to open externally. Thread-safe: one lock around the list.</summary>
internal sealed class RecordingOpener : IExternalOpener
{
    /// <summary>Guards <see cref="_Opened"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The addresses, in order.</summary>
    private readonly List<Uri> _Opened = [];

    /// <summary>A copy of the addresses so far.</summary>
    public IReadOnlyList<Uri> Opened
    {
        get
        {
            lock (_Lock)
            {
                return [.. _Opened];
            }
        }
    }

    /// <inheritdoc/>
    public void Open(Uri address)
    {
        lock (_Lock)
        {
            _Opened.Add(address);
        }
    }
}

/// <summary>One run of the real desktop shell on the headless platform: the shell, its main window's web view, the
/// external opener,
/// the log, and the page's close question, which the test answers.</summary>
/// <remarks>Not thread-safe as a whole; one per test. The run blocks a dedicated thread, as the real loop blocks the
/// thread that called
/// <c>BaseApp.RunAsync</c>. Disposing stops the run and waits for it (bounded, 10 s).</remarks>
internal sealed class HeadlessRun : IAsyncDisposable
{
    /// <summary>The start address of the main window, as the web package passes it.</summary>
    public static readonly Uri StartAddress = new("http://127.0.0.1:5100/?host=desktop");

    /// <summary>The answer the close question gives once the test sets it.</summary>
    private readonly TaskCompletionSource<bool> _Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The stop of the run.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>How often the close question was asked.</summary>
    private int _Questions;

    /// <summary>Creates the parts of one run (not started yet).</summary>
    private HeadlessRun()
    {
        Shell = new DesktopShell(new ApplicationIdentity("Test.App", "Test Application", "TestApp", "1.0.0"), Logger, Opener, Platform);
    }

    /// <summary>The platform.</summary>
    public HeadlessDesktopPlatform Platform { get; } = new();

    /// <summary>The log of the shell.</summary>
    public RecordingLogger Logger { get; } = new();

    /// <summary>The external opener of the shell.</summary>
    public RecordingOpener Opener { get; } = new();

    /// <summary>The shell.</summary>
    public DesktopShell Shell { get; }

    /// <summary>The web view of the main window.</summary>
    public FakeShellWebView Main { get; private set; } = null!;

    /// <summary>The run; its result is the exit code.</summary>
    public Task<int> Run { get; private set; } = Task.FromResult(0);

    /// <summary>How often the page's close question was asked.</summary>
    public int Questions => Volatile.Read(ref _Questions);

    /// <summary>Starts the shell and waits for its main window.</summary>
    /// <returns>The run.</returns>
    public static async Task<HeadlessRun> StartAsync()
    {
        HeadlessRun run = new();
        run.Run = Task.Factory.StartNew(() => run.Shell.Run(StartAddress, run._ConfirmAsync, run._Stop.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
        // A start that fails ends the run before any window: report its exception, not a timeout.
        Task<FakeShellWebView> main = run.Platform.NextWebViewAsync();
        if (await Task.WhenAny(main, run.Run) == run.Run)
        {
            _ = await run.Run;
        }

        run.Main = await main;
        return run;
    }

    /// <summary>Answers the pending close question.</summary>
    /// <param name="confirmed">Whether the person confirmed.</param>
    public void Answer(bool confirmed) => _Answer.TrySetResult(confirmed);

    /// <summary>Ends the run as the application's stop does.</summary>
    /// <returns>The exit code.</returns>
    public async Task<int> StopAsync()
    {
        await _Stop.CancelAsync();
        return await Run.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>The page's close question: counts the call and waits for the test's answer.</summary>
    /// <returns>The answer.</returns>
    private ValueTask<bool> _ConfirmAsync()
    {
        _ = Interlocked.Increment(ref _Questions);
        return new ValueTask<bool>(_Answer.Task);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (!Run.IsCompleted)
        {
            _ = await StopAsync();
        }

        _ = _Answer.TrySetResult(false);
        _Stop.Dispose();
        Platform.Dispose();
    }
}
