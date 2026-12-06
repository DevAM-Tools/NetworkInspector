// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Desktop mode of one run: the web run goes to the pool, the calling thread runs the windows, and two
/// one-shot signals
/// connect them.</summary>
/// <remarks>Thread safety: <see cref="_Running"/>, <see cref="_Shell"/>, and <see cref="_ExitCode"/> are written by the
/// pool thread before
/// the matching signal is set and read by the calling thread after it waited (the signal orders the accesses;
/// <see cref="_Shell"/> is
/// written before the <see cref="Volatile.Write{T}(ref T, T)"/> of <see cref="_Running"/>). Primitive:
/// <see cref="ManualResetEventSlim"/>,
/// because the calling thread must block by design (it is the window thread); waiting on the task would be
/// sync-over-async.</remarks>
/// <param name="seams">The seams of the run.</param>
/// <seealso cref="IDesktopShell"/>
/// <seealso cref="DesktopCloseFlow"/>
internal sealed class DesktopRun(HostSeams seams) : IDisposable
{
    /// <inheritdoc/>
    /// <remarks>Call after <see cref="RunOnCallingThread"/> returned: the web run has set both signals by
    /// then.</remarks>
    public void Dispose()
    {
        _Ready.Dispose();
        _Ended.Dispose();
    }

    /// <summary>Set when the host listens and the surface was decided, or when the web run ended early.</summary>
    private readonly ManualResetEventSlim _Ready = new(false);

    /// <summary>Set when the web run ended.</summary>
    private readonly ManualResetEventSlim _Ended = new(false);

    /// <summary>The running host when desktop windows are in use.</summary>
    private RunningApp? _Running;

    /// <summary>The shell of the run.</summary>
    private IDesktopShell? _Shell;

    /// <summary>The web run's exit code.</summary>
    private int _ExitCode;

    /// <summary>Runs the whole application; returns its exit code after the windows and the web run ended.</summary>
    /// <param name="runWeb">Steps 2–7 of the run with the seams it must use (the start notification goes through
    /// here).</param>
    /// <returns>The exit code.</returns>
    public int RunOnCallingThread(Func<HostSeams, Task<int>> runWeb)
    {
        ArgumentNullException.ThrowIfNull(runWeb);

        // 1. The web run on the pool; its end releases both signals, so an early failure (settings folder, port) never
        // hangs.
        HostSeams desktopSeams = seams with
        {
            Started = running =>
            {
                _Opened(running);
                seams.Started?.Invoke(running);
            },
        };
        _ = Task.Run(async () =>
        {
            try
            {
                int code = await runWeb(desktopSeams).ConfigureAwait(false);
                Volatile.Write(ref _ExitCode, code);
            }
            finally
            {
                _Ready.Set();
                _Ended.Set();
            }
        }, CancellationToken.None);

        // 2. Wait until the host listens and the surface was decided.
        _Ready.Wait(CancellationToken.None);
        if (Volatile.Read(ref _Running) is { } running && _Shell is { } shell)
        {
            // 3. The windows own this thread until they are all closed.
            DesktopCloseFlow close = running.Services.GetRequiredService<DesktopCloseFlow>();
            _ = shell.Run(DesktopAddresses.Start(running.IssueEntryAddress()), close.ConfirmAsync, running.Stop.Token);

            // The windows are gone (stop, OS shutdown, failed question): the application ends with them.
            running.Stop.Request();
        }

        // 4. Wait for the shutdown of the web run (state saved, plugins stopped, log flushed).
        _Ended.Wait(CancellationToken.None);
        return Volatile.Read(ref _ExitCode);
    }

    /// <summary>The host listens: check the WebView; without one the run continues in the default browser.</summary>
    /// <param name="running">The running host.</param>
    private void _Opened(RunningApp running)
    {
        IDesktopShell shell = running.Services.GetRequiredService<IDesktopShell>();
        if (!shell.TryCheckWebView(out string? missing))
        {
            // One Warning naming the runtime; the run goes on exactly as web mode, through the browser seam.
            running.Composition.Messages.Emit(MessageType.Warning, "Desktop", WebViewMissingText(missing, running.Composition
                .Identity.DisplayName));
            Uri entry = running.IssueEntryAddress();
            if (!seams.Browser.TryOpen(entry, out string? problem))
            {
                seams.Error.WriteLine(Invariant($"Could not open the browser: {problem}. Open {entry.AbsoluteUri} yourself."));
            }

            _Ready.Set();
            return;
        }

        // From here on detached widgets open as desktop windows (DetachLauncher reads the state).
        running.Services.GetRequiredService<DesktopHostState>().MarkDesktopRun(shell, running.Address);
        _Shell = shell;
        Volatile.Write(ref _Running, running);
        _Ready.Set();
    }

    /// <summary>The fallback Warning; English like every message text (agents read it).</summary>
    /// <param name="missing">The runtime to install.</param>
    /// <param name="displayName">The application.</param>
    /// <returns>The text.</returns>
    /// <remarks>Sync: NetworkInspector.BaseApp.Desktop/README.md § Troubleshooting (the sentence).</remarks>
    internal static string WebViewMissingText(string missing, string displayName) =>
        Invariant($"No usable WebView: install the {missing}. {displayName} continues in the default browser.");
}

/// <summary>The addresses of the desktop window: the start and the pages, each with <c>host=desktop</c>.</summary>
/// <remarks>Stateless; thread-safe. Sync: <see cref="DesktopHostMarker"/> (the parameter it reads).</remarks>
internal static class DesktopAddresses
{
    /// <summary>The query parameter that marks a desktop document.</summary>
    public const string HostParameter = "host";

    /// <summary>Its value.</summary>
    public const string HostValue = "desktop";

    /// <summary>The start address with the marker.</summary>
    /// <param name="startAddress">The entry address (root or start link).</param>
    /// <returns>The address.</returns>
    public static Uri Start(Uri startAddress)
    {
        ArgumentNullException.ThrowIfNull(startAddress);
        return new Uri(Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(startAddress.AbsoluteUri,
            HostParameter, HostValue));
    }

    /// <summary>A page of the application with the marker.</summary>
    /// <param name="root">The application's root address.</param>
    /// <param name="localPath">The path, starting with exactly one <c>/</c>.</param>
    /// <returns>The address.</returns>
    /// <exception cref="ArgumentException">The path does not start with exactly one <c>/</c> (it could name a foreign
    /// address).</exception>
    public static Uri Page(Uri root, string localPath)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(localPath);
        bool rooted = localPath.Length >= 1 && localPath[0] == '/' && (localPath.Length == 1 || localPath[
            1] is not ('/' or '\\'));
        if (!rooted || localPath.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException("A desktop page path starts with exactly one / and names no scheme.", nameof(localPath));
        }

        return new Uri(Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(new Uri(root, localPath)
            .AbsoluteUri, HostParameter, HostValue));
    }
}

/// <summary>Whether this run shows its UI in desktop windows, and the shell and address to open further windows
/// with.</summary>
/// <remarks>Written once by the desktop run after the WebView check passed; read by circuits on any thread. Thread
/// safety: one
/// immutable snapshot published with <see cref="Volatile"/> (no shared mutation after the publish). In web mode and in
/// the browser
/// fallback it stays empty.</remarks>
internal sealed class DesktopHostState
{
    /// <summary>The published snapshot, or null.</summary>
    private Snapshot? _Current;

    /// <summary>Publishes the running desktop shell and the run's address (its root is the window root).</summary>
    /// <param name="shell">The shell.</param>
    /// <param name="startAddress">The run's address.</param>
    public void MarkDesktopRun(IDesktopShell shell, Uri startAddress)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(startAddress);
        Volatile.Write(ref _Current, new Snapshot(shell, new Uri(startAddress, "/")));
    }

    /// <summary>The shell and root when desktop windows are in use.</summary>
    /// <param name="shell">The shell.</param>
    /// <param name="root">The root address.</param>
    /// <returns>Whether this is a desktop run.</returns>
    public bool TryGet([NotNullWhen(true)] out IDesktopShell? shell, [NotNullWhen(true)] out Uri? root)
    {
        if (Volatile.Read(ref _Current) is { } current)
        {
            (shell, root) = (current.Shell, current.Root);
            return true;
        }

        (shell, root) = (null, null);
        return false;
    }

    /// <summary>The published state.</summary>
    /// <param name="Shell">The shell.</param>
    /// <param name="Root">The root.</param>
    private sealed record Snapshot(IDesktopShell Shell, Uri Root);
}
