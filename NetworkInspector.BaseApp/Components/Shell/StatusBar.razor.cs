// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The status bar of one window: the declared status items of the base, the application, and the plugins as
/// information,
/// by priority, in one line; the items of lowest priority leave where they do not fit. Not meant for direct use: the
/// shell renders
/// it.</summary>
/// <remarks>
/// <para>Render mode: interactive server, as the shell. Reads every item on the window's dispatcher at most ten times
/// per second
/// (one <see cref="RefreshCoalescer"/>): after <see cref="StatusItem.Refresh"/> of any item, a plugin commit, a change
/// of the job
/// list, the agent clients, or the profiles (the sources of the base items), and on a new <see cref="ShellView"/> (the
/// language).
/// An item whose read throws is left out in every window with one Error per item and run (the failed set of
/// <see cref="ShellContributions"/>); a read that returns null hides the item.</para>
/// <para>Nothing in the bar reacts to a click or a key: each item is a focusable span only so that keyboard users reach
/// its
/// tooltip. The fold that keeps the row one line is behavior of <c>StatusBar.razor.js</c>.</para>
/// <para>Not thread-safe: used on its circuit's dispatcher; the subscriptions only signal the coalescer, which is
/// thread-safe.</para>
/// </remarks>
/// <seealso cref="StatusItem"/>
/// <seealso cref="BaseStatusItems"/>
public partial class StatusBar : IAsyncDisposable
{
    #region Configuration and state

    /// <summary>The fold module beside this component.</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Components/Shell/StatusBar.razor.js";

    /// <summary>The web registrations (the declared items, the failed set, the agent clients).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The composition (messages, jobs, profiles).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state (the coalescer's visibility rule).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The script runtime (the fold module).</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The window's appearance: a new one (the language) re-reads the items.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The items the bar shows now, by priority.</summary>
    private IReadOnlyList<ShownStatus> _Shown = [];

    /// <summary>Bounds the reads after the first interactive render; null before it.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The agent client list this bar follows, or null (no agent session, or before the
    /// subscription).</summary>
    private AgentClients? _Clients;

    /// <summary>The row the fold module measures.</summary>
    private ElementReference _Row;

    /// <summary>The fold module, once imported.</summary>
    private IJSObjectReference? _Module;

    /// <summary>Whether the component was disposed (an import that finishes later releases the module at
    /// once).</summary>
    private bool _Disposed;

    #endregion

    #region Reading

    /// <summary>One item the bar shows: the declaration and what its read answered.</summary>
    /// <param name="Item">The declared item.</param>
    /// <param name="Value">Its value now, with an unknown icon removed.</param>
    internal readonly record struct ShownStatus(StatusItem Item, StatusValue Value);

    /// <summary>The <c>data-state</c> word of a state, or null for <see cref="StatusState.None"/> and an undefined
    /// value (no dot).</summary>
    /// <param name="state">The state.</param>
    /// <returns>The word.</returns>
    /// <remarks>Sync: the <c>.ni-status-item[data-state]</c> colors in <c>Styles/shell.css</c>.</remarks>
    internal static string? StateName(StatusState state) => state switch
    {
        StatusState.Idle => "idle",
        StatusState.Busy => "busy",
        StatusState.Live => "live",
        StatusState.Ok => "ok",
        StatusState.Warning => "warning",
        StatusState.Error => "error",
        _ => null,
    };

    /// <summary>Reads every item that did not fail in this run, in priority order: an item whose read returns null is
    /// left out;
    /// one whose read throws is left out and marked failed, with one Error per item and run that names it; an unknown
    /// icon shows the
    /// neutral icon with one Warning per icon name and run.</summary>
    /// <param name="items">The declared items by priority.</param>
    /// <param name="contributions">The failed and warned sets.</param>
    /// <param name="messages">Where the Error and the Warning go.</param>
    /// <param name="icons">The run's icons, or null for the bundled set alone (tests).</param>
    /// <returns>The items to show.</returns>
    /// <remarks>Security: a read is code of the application or a plugin, so this is a containment boundary that catches
    /// every
    /// exception but an out-of-memory one; rejected: letting it reach the shell's error boundary, which would take the
    /// whole bar
    /// down for one item. Residual risk: a read that blocks holds this window's dispatcher (documented on
    /// <see cref="ShellBuilder.AddStatusItem"/>). Cost: one list per read of the bar, at most ten per second and
    /// window.</remarks>
    internal static IReadOnlyList<ShownStatus> Read(ImmutableArray<StatusItem> items, ShellContributions contributions,
        IMessageSink messages,
        IconCatalog? icons = null)
    {
        ArgumentNullException.ThrowIfNull(contributions);
        ArgumentNullException.ThrowIfNull(messages);
        IconCatalog known = icons ?? IconCatalog.Bundled;
        List<ShownStatus> shown = new(items.Length);
        foreach (StatusItem item in items)
        {
            if (contributions.IsFailed(item.Id))
            {
                continue;
            }

            StatusValue? value;
            try
            {
                value = item.Read();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (contributions.TryMarkFailed(item.Id))
                {
                    string reason = ContributionBoundary.SafeMessage(exception);
                    messages.Emit(MessageType.Error, item.OwnerName, Invariant($"Status item {item.Id} failed: {reason}"), exception);
                }

                continue;
            }

            if (value is not null)
            {
                shown.Add(new ShownStatus(item, _KnownIcon(item, value, contributions, messages, known)));
            }
        }

        return shown;
    }

    /// <summary>The value with the neutral icon in place of a name the run's icons do not know (reported once per name
    /// and run).</summary>
    /// <param name="item">The item.</param>
    /// <param name="value">Its value.</param>
    /// <param name="contributions">The warned set.</param>
    /// <param name="messages">Where the Warning goes.</param>
    /// <param name="icons">The run's icons.</param>
    /// <returns>The value to show.</returns>
    private static StatusValue _KnownIcon(StatusItem item, StatusValue value, ShellContributions contributions,
        IMessageSink messages,
        IconCatalog icons)
    {
        if (value.Icon is not { } icon || icons.Contains(icon))
        {
            return value;
        }

        if (contributions.TryMarkIconWarned(icon))
        {
            string name = WebMessages.Clip(icon);
            messages.Emit(MessageType.Warning, item.OwnerName, Invariant($"Status item {item.Id}: unknown icon '{name}'; the neutral icon is shown."));
        }

        return value with { Icon = Icons.File };
    }

    /// <summary>Whether two reads show the same: same items in the same order with equal values (records compare by
    /// value).</summary>
    /// <param name="before">The shown read.</param>
    /// <param name="after">The new read.</param>
    /// <returns><see langword="true"/> when a render would change nothing.</returns>
    internal static bool Same(IReadOnlyList<ShownStatus> before, IReadOnlyList<ShownStatus> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (before.Count != after.Count)
        {
            return false;
        }

        for (int index = 0; index < before.Count; index++)
        {
            if (!ReferenceEquals(before[index].Item, after[index].Item) || before[index].Value != after[index].Value)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The priority as the <c>data-priority</c> text the fold module ranks by.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The text.</returns>
    private static string _PriorityText(StatusItem item) => item.Priority.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads the items for every render of the parent: the first render, the prerender, and a new
    /// <see cref="ShellView"/>
    /// (a language change).</summary>
    protected override void OnParametersSet() => _Shown = Read(_Web.Shell.Status, _Web.Shell, _Composition.Messages,
        _Web.Icons);

    /// <summary>A coalesced refresh on the dispatcher: reads again and renders only when the shown items
    /// changed.</summary>
    private void _OnRefresh()
    {
        IReadOnlyList<ShownStatus> read = Read(_Web.Shell.Status, _Web.Shell, _Composition.Messages, _Web.Icons);
        if (!Same(_Shown, read))
        {
            _Shown = read;
            StateHasChanged();
        }
    }

    #endregion

    #region Subscriptions and the fold module

    /// <summary>After the first interactive render: subscribes the coalescer to every source and attaches the fold
    /// module; a change
    /// between the prerender and the subscription is not lost (the first signal reads again).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefresh), 10, _Session, _Composition
            .Messages);
        _Web.Shell.StatusRefresh += _Refresh.Signal;
        _Web.Shell.Changed += _OnSourceChanged;
        _Composition.Jobs.Changed += _OnSourceChanged;
        _Composition.Profiles.ProfileChanged += _OnSourceChanged;
        _Composition.Profiles.ProfilesChanged += _OnSourceChanged;
        _Clients = _Web.Agents?.Clients;
        if (_Clients is not null)
        {
            _Clients.Changed += _OnSourceChanged;
        }

        _Refresh.Signal();
        await _AttachAsync().ConfigureAwait(true);
    }

    /// <summary>A source of the items changed on any thread: one signal to the coalescer.</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Imports the fold module and attaches it to the row; a window that closed meanwhile ends
    /// quietly.</summary>
    /// <returns>A task.</returns>
    private async Task _AttachAsync()
    {
        try
        {
            IJSObjectReference module = await _Js.InvokeAsync<IJSObjectReference>("import", _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                await module.DisposeAsync().ConfigureAwait(true);
                return;
            }

            _Module = module;
            await module.InvokeVoidAsync("attach", _Row).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The window closed while the module loaded: nothing to fold.
        }
    }

    /// <summary>Stops following the sources, the coalescer, and the fold module; ends quietly when the circuit is
    /// gone.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        _Disposed = true;
        GC.SuppressFinalize(this);
        if (_Refresh is { } refresh)
        {
            _Web.Shell.StatusRefresh -= refresh.Signal;
            refresh.Dispose();
        }

        _Web.Shell.Changed -= _OnSourceChanged;
        _Composition.Jobs.Changed -= _OnSourceChanged;
        _Composition.Profiles.ProfileChanged -= _OnSourceChanged;
        _Composition.Profiles.ProfilesChanged -= _OnSourceChanged;
        if (_Clients is not null)
        {
            _Clients.Changed -= _OnSourceChanged;
        }

        try
        {
            if (_Module is { } module)
            {
                await module.InvokeVoidAsync("detach", _Row).ConfigureAwait(true);
                await module.DisposeAsync().ConfigureAwait(true);
            }
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone; the browser dropped the observers with the page.
        }
    }

    #endregion
}
