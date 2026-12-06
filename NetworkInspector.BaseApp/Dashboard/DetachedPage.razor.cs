// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The window of a detached widget: the widget alone with its title, own controls, Return, and status line; a
/// notice with
/// Detach again once it is docked; a notice when it was closed or the licenses wait. Not meant for direct use: Detach
/// opens it (public
/// because a Razor component cannot be internal).</summary>
/// <remarks>The mode follows the layout part (<see cref="DetachedPageModel.Decide"/>). While it shows the widget, this
/// window counts
/// as one of the widget's windows (<see cref="DetachedCircuitHandler"/>): closing the last returns the widget. Events
/// from other
/// threads re-enter the circuit through <c>InvokeAsync</c>.</remarks>
public partial class DetachedPage : IDisposable
{
    /// <summary>The widget id from the address; a value of 0 or below shows the closed notice.</summary>
    [Parameter]
    public long WidgetId { get; set; }

    /// <summary>The composition (layout, gate, texts).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>This circuit's detached widgets.</summary>
    [Inject]
    private DetachedCircuitHandler _Circuit { get; set; } = null!;

    /// <summary>The web registrations (widget views).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's language for titles (follows the shared appearance).</summary>
    [Inject]
    private Appearance _Appearance { get; set; } = null!;

    /// <summary>The widget's column, or null.</summary>
    private DashboardColumn? _Column;

    /// <summary>What the window shows.</summary>
    private DetachedMode _Mode = DetachedMode.Gone;

    /// <summary>Whether this window counts as one of the widget's windows.</summary>
    private bool _Attached;

    /// <summary>The layout watch.</summary>
    private IDisposable? _Watch;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The widget id.</summary>
    private WidgetId _Widget => new(WidgetId);

    /// <summary>The widget's title, or its type id when the type is not loaded.</summary>
    private string _Title
    {
        get
        {
            if (_Column is not { } column)
            {
                return string.Empty;
            }

            return _Web.Widgets.TryGet(column.TypeId, out WidgetRegistration? registration)
                ? registration.Type.Title.Resolve(_Composition.Texts, _Appearance.Language)
                : column.TypeId;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _Watch?.Dispose();
        _Composition.Licenses.Changed -= _OnGate;
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnParametersSet() => _Decide(_Composition.Dashboard.Value);

    /// <inheritdoc/>
    protected override void OnAfterRender(bool firstRender)
    {
        // No watch or count during the prerender (it ends with the request).
        if (!firstRender || !RendererInfo.IsInteractive)
        {
            return;
        }

        _Watch = _Composition.UiState.Watch(_Composition.Dashboard, layout => _ = InvokeAsync(() => _Apply(layout)));
        _Composition.Licenses.Changed += _OnGate;
        _Apply(_Composition.Dashboard.Value);
    }

    /// <summary>Takes a new layout: decides the mode, counts or releases this window, and renders.</summary>
    /// <param name="layout">The layout.</param>
    private void _Apply(DashboardLayout layout)
    {
        _Decide(layout);
        if (_Mode == DetachedMode.Shown && !_Attached)
        {
            _Attached = true;
            _Circuit.Attach(_Widget);
        }
        else if (_Mode != DetachedMode.Shown && _Attached)
        {
            // Docked or closed elsewhere: this window stops counting, without a return (the widget is not detached any
            // more).
            _Attached = false;
            _ = _Circuit.ReleaseAsync(_Widget);
        }

        StateHasChanged();
    }

    /// <summary>Decides the mode from the layout.</summary>
    /// <param name="layout">The layout.</param>
    private void _Decide(DashboardLayout layout)
    {
        _Column = WidgetId > 0
            ? layout.Columns.FirstOrDefault(column => column.Widget.Value == WidgetId)
            : null;
        _Mode = DetachedPageModel.Decide(_Composition.Licenses.IsOpen, _Column);
    }

    /// <summary>The gate changed on any thread.</summary>
    /// <param name="sender">The gate.</param>
    /// <param name="args">The event.</param>
    private void _OnGate(object? sender, EventArgs args) => _ = InvokeAsync(() => _Apply(_Composition.Dashboard.Value));

    /// <summary>Detaches the widget into this window again (no new window opens).</summary>
    /// <returns>A task.</returns>
    private async Task _DetachAgainAsync() =>
        _ = await _Commands.RunAsync(DashboardCommands.Detach.Name, Invariant($"{{\"widget\":{WidgetId}}}")).ConfigureAwait(true);
}
