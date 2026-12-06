// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>What a detached window shows.</summary>
internal enum DetachedMode : byte
{
    /// <summary>The licenses wait: nothing of the widget shows.</summary>
    Gate,

    /// <summary>The widget is not in the layout (closed).</summary>
    Gone,

    /// <summary>The widget is docked again: the notice with Detach again.</summary>
    Docked,

    /// <summary>The widget is detached: this window shows it.</summary>
    Shown,
}

/// <summary>The one decision of the detached page.</summary>
/// <remarks>Stateless; thread-safe.</remarks>
internal static class DetachedPageModel
{
    /// <summary>What the detached window shows.</summary>
    /// <param name="gateOpen">Whether the licenses are accepted.</param>
    /// <param name="column">The widget's column, or null when it is not in the layout.</param>
    /// <returns>The mode.</returns>
    internal static DetachedMode Decide(bool gateOpen, DashboardColumn? column) => !gateOpen
        ? DetachedMode.Gate
        : column is null
            ? DetachedMode.Gone
            : column.Placement == WidgetPlacement.Docked
                ? DetachedMode.Docked
                : DetachedMode.Shown;
}

/// <summary>Counts the open detached windows (circuits) per widget across the process and returns a widget when its
/// last window's
/// circuit ends.</summary>
/// <remarks>Thread safety: circuits end on any thread; the counts are a dictionary under one <see cref="Lock"/> with a
/// short section
/// (no I/O, no await, no callback inside); the return command runs after the lock is released. Rejected: one window per
/// widget
/// enforced by the server (a second tab of the same address is a valid view). One per application
/// (singleton).</remarks>
/// <param name="returnWidget">Runs <c>widget.return</c> (origin Ui) and answers its error code, or null when it was
/// ok.</param>
/// <param name="logger">The dashboard logger.</param>
internal sealed class DetachedWindows(Func<WidgetId, Task<CommandErrorCode?>> returnWidget, ILogger logger)
{
    /// <summary>Guards <see cref="_Counts"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Open windows per widget id.</summary>
    private readonly Dictionary<long, int> _Counts = [];

    /// <summary>The open windows of a widget.</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>The count.</returns>
    internal int CountOf(WidgetId widget)
    {
        lock (_Lock)
        {
            return _Counts.GetValueOrDefault(widget.Value);
        }
    }

    /// <summary>One more window shows <paramref name="widget"/>.</summary>
    /// <param name="widget">The widget.</param>
    internal void Attach(WidgetId widget)
    {
        lock (_Lock)
        {
            _Counts[widget.Value] = _Counts.GetValueOrDefault(widget.Value) + 1;
        }
    }

    /// <summary>One window stopped showing <paramref name="widget"/>; at zero the widget is returned unless
    /// <paramref name="returnAtZero"/> is false (the window saw it docked already).</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="returnAtZero">Whether the last release returns the widget.</param>
    /// <returns>A task that ends after the return answered; it never faults on an expected answer.</returns>
    internal async Task ReleaseAsync(WidgetId widget, bool returnAtZero)
    {
        bool last;
        lock (_Lock)
        {
            int count = _Counts.GetValueOrDefault(widget.Value);
            if (count <= 0)
            {
                return;
            }

            last = count == 1;
            if (last)
            {
                _ = _Counts.Remove(widget.Value);
            }
            else
            {
                _Counts[widget.Value] = count - 1;
            }
        }

        if (!last || !returnAtZero)
        {
            return;
        }

        // Already docked (the person pressed Return) or closed meanwhile are expected answers; anything else is logged.
        CommandErrorCode? error = await returnWidget(widget).ConfigureAwait(false);
        if (error is { } code && code is not (CommandErrorCode.InvalidState or CommandErrorCode.NotFound))
        {
            DashboardLog.ReturnFailed(logger, widget.Value, code.ToString());
        }
    }
}

/// <summary>The detached widgets of one circuit: released when the circuit ends, so closing a detached window returns
/// its
/// widget.</summary>
/// <remarks>Scoped (one per circuit); its list is touched on the circuit's thread only. Blazor closes the circuit at
/// once when the
/// window unloads (the unload beacon); a window that dies without it closes after the disconnected-circuit retention
/// time.</remarks>
/// <param name="windows">The process-wide counts.</param>
internal sealed class DetachedCircuitHandler(DetachedWindows windows) : CircuitHandler
{
    /// <summary>The widgets this circuit shows.</summary>
    private readonly List<WidgetId> _Attached = [];

    /// <summary>This window shows <paramref name="widget"/> (once per widget).</summary>
    /// <param name="widget">The widget.</param>
    internal void Attach(WidgetId widget)
    {
        if (!_Attached.Contains(widget))
        {
            _Attached.Add(widget);
            windows.Attach(widget);
        }
    }

    /// <summary>This window saw <paramref name="widget"/> docked: it stops counting without a return.</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>A task.</returns>
    internal Task ReleaseAsync(WidgetId widget) => _Attached.Remove(widget)
        ? windows.ReleaseAsync(widget, returnAtZero: false)
        : Task.CompletedTask;

    /// <inheritdoc/>
    public override async Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        WidgetId[] attached = [.. _Attached];
        _Attached.Clear();
        foreach (WidgetId widget in attached)
        {
            await windows.ReleaseAsync(widget, returnAtZero: true).ConfigureAwait(false);
        }
    }
}

/// <summary>Opens a detached widget's own window from the window whose person clicked Detach: a desktop window in a
/// desktop run, else a
/// browser window.</summary>
/// <remarks>Per circuit. In a browser the window opens after <c>widget.detach</c> answered, still inside the browser's
/// user activation of the
/// click (Chromium keeps it about 5 s), so the popup blocker allows it. A blocked window returns the widget and says
/// why.
/// Sync: <c>openDetached</c> of <c>DashboardPage.razor.js</c>.</remarks>
/// <param name="js">The window's script runtime.</param>
/// <param name="returnWidget">Runs <c>widget.return</c> with origin Ui.</param>
/// <param name="warn">Shows a warning toast in this window.</param>
/// <param name="texts">The base texts.</param>
/// <param name="desktop">Whether this run shows desktop windows.</param>
/// <param name="desktopReturn">Returns a widget whose desktop window closed: <c>widget.return</c> with origin Ui,
/// answering its error code.</param>
/// <param name="emitWarning">Emits one Warning message.</param>
/// <param name="displayName">The application's display name (desktop window titles).</param>
internal sealed class DetachLauncher(IJSRuntime js, Func<WidgetId, Task> returnWidget, Action<string> warn,
    ITexts<BaseTexts> texts,
    DesktopHostState desktop, Func<WidgetId, Task<CommandErrorCode?>> desktopReturn, Action<string> emitWarning,
        string displayName)
{
    /// <summary>The dashboard module.</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Dashboard/DashboardPage.razor.js";

    /// <summary>Opens the detached widget's own window: a desktop window in a desktop run, else <c>detached/{id}</c> in
    /// a browser window
    /// named <c>ni-widget-{id}</c> (a second open focuses it).</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="cancellationToken">Ends the call when the window goes away.</param>
    /// <returns>False when the browser blocked the window; then the widget was returned and a toast said why. A desktop
    /// window always
    /// opens (true).</returns>
    internal async Task<bool> OpenAsync(WidgetId widget, CancellationToken cancellationToken)
    {
        // Desktop run: the shell opens a window on the same page; its circuit attaches like a browser window's. No
        // popup blocker
        // applies and no user activation is needed.
        if (desktop.TryGet(out IDesktopShell? shell, out Uri? root))
        {
            Uri address = DesktopAddresses.Page(root, Invariant($"/detached/{widget.Value}"));
            shell.OpenWindow(address, texts.Current.DetachedWindowTitle(displayName, widget.Value), () =>
                _ReturnOnClose(widget));
            return true;
        }

        bool opened;
        try
        {
            IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, _ModuleUrl)
                .ConfigureAwait(true);
            await using (module.ConfigureAwait(true))
            {
                opened = await module.InvokeAsync<bool>("openDetached", cancellationToken, Invariant($"detached/{widget.Value}"),
                    Invariant($"ni-widget-{widget.Value}")).ConfigureAwait(true);
            }
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or OperationCanceledException)
        {
            // The window went away: the widget stays detached; its placeholder offers Show window and Return.
            return false;
        }

        if (!opened)
        {
            await returnWidget(widget).ConfigureAwait(true);
            warn(texts.Current.WindowBlocked);
        }

        return opened;
    }

    /// <summary>The person closed the widget's desktop window: closing it is the request to return the widget, so it
    /// returns at once
    /// instead of waiting for the circuit end.</summary>
    /// <param name="widget">The widget.</param>
    /// <remarks>Runs on a pool thread (shell callback). The later circuit end of that window finds the widget docked,
    /// and
    /// <see cref="DetachedWindows.ReleaseAsync"/> ends quietly on <c>InvalidState</c>. Rejected: releasing the count
    /// here (the circuit
    /// handler releases the same window again, and the count would drop twice).</remarks>
    private void _ReturnOnClose(WidgetId widget) => _ = Task.Run(async () =>
    {
        CommandErrorCode? error = await desktopReturn(widget).ConfigureAwait(false);
        if (error is { } code && code is not (CommandErrorCode.InvalidState or CommandErrorCode.NotFound))
        {
            emitWarning(Invariant($"Widget {widget.Value} could not return to the dashboard: {code}"));
        }
    });
}
