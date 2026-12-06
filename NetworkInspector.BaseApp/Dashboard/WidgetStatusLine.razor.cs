// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The status line of one widget in one window: reads the widget's latest status from the status board and
/// repaints only
/// itself, at most ten times per second, so the widget's body never renders for a status. Not meant for direct use: the
/// widget frame
/// renders it (public because a Razor component cannot be internal).</summary>
/// <remarks>
/// <para>Render mode: interactive server, as the frame. The board's <see cref="WidgetStatusBoard.Changed"/> arrives on
/// any thread for
/// every widget; the handler filters the id and signals one <see cref="RefreshCoalescer"/>, which renders on the
/// circuit when the
/// value differs (a reference compare: a status is immutable). A hidden window keeps the change pending until it
/// shows.</para>
/// <para>Security: the parts and tooltips are text of the view, the application, a plugin, or an agent; they render as
/// text only, one
/// row with an ellipsis, and a tooltip is bounded as every tooltip.</para>
/// <para>Not thread-safe: used on its circuit's dispatcher; the event handler only signals the coalescer.</para>
/// </remarks>
/// <seealso cref="WidgetStatus"/>
public partial class WidgetStatusLine : IDisposable
{
    /// <summary>The separator between two parts.</summary>
    private const string _Separator = " · ";

    /// <summary>The widget whose line this is.</summary>
    [Parameter, EditorRequired]
    public WidgetId Widget { get; set; }

    /// <summary>Whether a widget popup covers the frame (the line is inert then).</summary>
    [Parameter]
    public bool Covered { get; set; }

    /// <summary>The web registrations (the status board).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The composition (the messages of a failing refresh).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state (the coalescer's visibility rule).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The base texts (the state words).</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The status this line shows, or null for an empty line.</summary>
    private WidgetStatus? _Status;

    /// <summary>Bounds the repaints after the first interactive render; null before it.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The <c>data-status-state</c> word, or null for no state (no dot, no word).</summary>
    private string? _StateName => _Status is { } status
        ? StatusBar.StateName(status.State)
        : null;

    /// <summary>The state word in the window language.</summary>
    private string _Word => StateWord(_Texts.Current, _Status?.State ?? StatusState.None);

    /// <summary>The shown word of a state: <c>idle</c>, <c>busy</c>, <c>live</c>, <c>ok</c>, <c>warning</c>,
    /// <c>error</c>; empty for none.</summary>
    /// <param name="texts">The base texts of the window language.</param>
    /// <param name="state">The state.</param>
    /// <returns>The word.</returns>
    internal static string StateWord(BaseTexts texts, StatusState state)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return state switch
        {
            StatusState.Idle => texts.StatusIdle,
            StatusState.Busy => texts.StatusBusy,
            StatusState.Live => texts.StatusLive,
            StatusState.Ok => texts.StatusOk,
            StatusState.Warning => texts.StatusWarning,
            StatusState.Error => texts.StatusError,
            _ => string.Empty,
        };
    }

    /// <summary>Reads the widget's status (the first render, the prerender, and a new widget or appearance).</summary>
    protected override void OnParametersSet() => _Status = _Web.WidgetStatus.Read(Widget);

    /// <summary>Follows the board after the first interactive render; a change between the prerender and the
    /// subscription is not lost
    /// (the first signal reads again).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefresh), 10, _Session, _Composition
            .Messages);
        _Web.WidgetStatus.Changed += _OnChanged;
        _Refresh.Signal();
    }

    /// <summary>A line changed on any thread: one signal when it is this widget's.</summary>
    /// <param name="widget">The widget whose line changed.</param>
    /// <remarks>Perf: an id compare and a lock-free signal per set; no allocation.</remarks>
    private void _OnChanged(WidgetId widget)
    {
        if (widget == Widget)
        {
            _Refresh?.Signal();
        }
    }

    /// <summary>A coalesced refresh on the dispatcher: renders only when the status changed.</summary>
    private void _OnRefresh()
    {
        WidgetStatus? status = _Web.WidgetStatus.Read(Widget);
        if (!ReferenceEquals(status, _Status))
        {
            _Status = status;
            StateHasChanged();
        }
    }

    /// <summary>Stops following the board and the coalescer.</summary>
    public void Dispose()
    {
        _Web.WidgetStatus.Changed -= _OnChanged;
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }
}
