// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using EventCallback = Microsoft.AspNetCore.Components.EventCallback;
using Icons = NetworkInspector.BaseApp.Components.Shared.Icons;
using InjectAttribute = Microsoft.AspNetCore.Components.InjectAttribute;
using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using Popover = NetworkInspector.BaseApp.Components.Shared.Popover;
using PopoverPlacement = NetworkInspector.BaseApp.Components.Shared.PopoverPlacement;
using PopoverService = NetworkInspector.BaseApp.Components.Shared.PopoverService;
using ProbeType =
    NetworkInspector.BaseApp.Core.Ui.WidgetType<NetworkInspector.BaseApp.UiTest.Infrastructure.AnchorProbeState>;
using RenderFragment = Microsoft.AspNetCore.Components.RenderFragment;
using RenderTreeBuilder = Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder;
using Tool = NetworkInspector.BaseApp.Components.Shared.Tool;
using ToolState = NetworkInspector.BaseApp.Components.Shared.ToolState;
using WidgetView =
    NetworkInspector.BaseApp.Widgets.WidgetView<NetworkInspector.BaseApp.UiTest.Infrastructure.AnchorProbeState>;

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The state of the anchor probe widget: it has none (<c>{}</c>).</summary>
internal sealed record AnchorProbeState;

/// <summary>A test-only widget whose popovers sit where the placement of a popover is hard: a 1,600 px block that makes
/// the widget
/// body scroll, with a trigger on its first line (<c>probe-top</c>), one in its middle whose popover prefers to open
/// above
/// (<c>probe-above</c>), and one on its last line (<c>probe-bottom</c>), plus a trigger in
/// the widget header (the declared tool <c>probe-head</c>). Each opens a popover of ten lines through the window's
/// <see cref="PopoverService"/>, the way
/// the dashboard's add control opens its menu.</summary>
/// <remarks>
/// <para>The dashboard is exactly as high as the page area (<c>ni-page-fill</c>), so the tall block scrolls inside the
/// widget body,
/// the scroll box a popover must escape.</para>
/// <para>Written as a plain component class (a render tree in C#) because the UI test project builds with the plain
/// .NET SDK, which
/// compiles no <c>.razor</c> file. The inline styles are the fixture's geometry, not product layout: the test assembly
/// ships no
/// stylesheet.</para>
/// <para>Render mode: interactive server, as every widget view. Not thread-safe: used on its circuit's dispatcher
/// only.</para>
/// <para>Sync: Shell/PopoverAnchorTests (the type id, the popover ids, and the <c>data-test</c> hooks).</para>
/// </remarks>
/// <seealso cref="Popover"/>
internal sealed class AnchorProbeWidget : WidgetView, IDisposable
{
    #region Registration

    /// <summary>The widget type id the tests create with <c>widget.create</c>.</summary>
    internal const string TypeId = "test.anchorProbe";

    /// <summary>The popover at the body's top.</summary>
    internal const string Top = "probe-top";

    /// <summary>The popover on the body's last line.</summary>
    internal const string Bottom = "probe-bottom";

    /// <summary>The popover in the widget header.</summary>
    internal const string Head = "probe-head";

    /// <summary>The popover placed above its trigger, which sits in the middle of the body's block.</summary>
    internal const string Above = "probe-above";

    /// <summary>The widget type: 16 rem wide at least, state saved like the sample's types.</summary>
    private static readonly ProbeType _Type = new(TypeId, LocalText.Fixed("Anchor probe"), 16, new AnchorProbeState(), "UI tests");

    /// <summary>Registers the probe on a builder; pass it to
    /// <see cref="UiSample.StartAsync(Action{BaseApplicationBuilder}?, string[])"/>.</summary>
    /// <param name="builder">The builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal static void Register(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Widgets.Add<AnchorProbeWidget, AnchorProbeState>(_Type);
    }

    #endregion

    #region Popover state

    /// <summary>The window's popover state.</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>Follows the window's popover state, so the triggers' <c>aria-expanded</c> stays true.</summary>
    protected override void OnInitialized() => _Popovers.Changed += _OnPopovers;

    /// <summary>Re-renders after the open popover changed.</summary>
    private void _OnPopovers() => StateHasChanged();

    /// <summary>Stops following the popover state.</summary>
    public void Dispose()
    {
        _Popovers.Changed -= _OnPopovers;
        GC.SuppressFinalize(this);
    }

    /// <summary>Opens or closes the popover at the body's top.</summary>
    private void _ToggleTop() => _Popovers.Toggle(Top);

    /// <summary>Opens or closes the popover on the body's last line.</summary>
    private void _ToggleBottom() => _Popovers.Toggle(Bottom);

    /// <summary>Opens or closes the popover placed above its trigger.</summary>
    private void _ToggleAbove() => _Popovers.Toggle(Above);

    /// <summary>The header tool <c>probe-head</c>: a toggle of the popover of its id (pressed while it is
    /// open).</summary>
    protected override IReadOnlyList<Tool> Tools =>
        [new(Head, "Probe head", Icons.Search, "Probe head", _ToggleHeadAsync, state: () => new ToolState(Pressed: _Popovers.IsOpen(
            Head)))];

    /// <summary>Opens or closes the popover of the header tool.</summary>
    /// <returns>A completed task.</returns>
    private Task _ToggleHeadAsync()
    {
        _Popovers.Toggle(Head);
        return Task.CompletedTask;
    }

    #endregion

    #region Rendering

    /// <summary>Renders the tall block with its two triggers and popovers, and the header trigger with its
    /// popover.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        // The 1,600 px block makes the widget body scroll (at 1920 × 1080 the body is about 890 px high, so more than
        // 400 px of travel);
        // its first line is the top trigger, its middle (800 px down, inside the body at 1920 × 1080) the trigger whose
        // popover opens
        // above, its last line the bottom trigger. Popovers are out of the flow, so they never move the triggers.
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "data-test", "anchor-probe");
        builder.AddAttribute(2, "style", "display:flex;flex-direction:column;justify-content:space-between;align-items:flex-start;height:1600px");
        builder.AddContent(3, _Trigger(Top, "Probe top", _ToggleTop, PopoverPlacement.Below));
        builder.AddContent(4, _Trigger(Above, "Probe above", _ToggleAbove, PopoverPlacement.Above));
        builder.AddContent(5, _Trigger(Bottom, "Probe bottom", _ToggleBottom, PopoverPlacement.Below));
        builder.CloseElement();

        // The header trigger is a declared tool of the view (Tools below); its popover renders here, at the body's
        // start, and the
        // shell places it at the tool, or at the header menu's button while the header is narrow.
        builder.OpenComponent<Popover>(8);
        builder.AddComponentParameter(9, nameof(Popover.Id), Head);
        builder.AddComponentParameter(10, nameof(Popover.Label), "Probe head");
        builder.AddComponentParameter(11, nameof(Popover.ChildContent), _TenLines);
        builder.CloseComponent();
    }

    /// <summary>One trigger button and its popover of ten lines; each use is its own region of the render
    /// tree.</summary>
    /// <param name="id">The popover id (also the trigger's <c>data-popover-trigger</c> and <c>data-test</c>).</param>
    /// <param name="label">The trigger text and the popover's accessible name.</param>
    /// <param name="toggle">Opens or closes the popover.</param>
    /// <param name="placement">Where the popover prefers to open.</param>
    /// <returns>The fragment.</returns>
    private RenderFragment _Trigger(string id, string label, Action toggle, PopoverPlacement placement) => builder =>
    {
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "class", "ni-button");
        builder.AddAttribute(3, "data-popover-trigger", id);
        builder.AddAttribute(4, "data-test", id);
        builder.AddAttribute(5, "aria-haspopup", "dialog");
        builder.AddAttribute(6, "aria-expanded", _Popovers.IsOpen(id)
            ? "true"
            : "false");
        builder.AddAttribute(7, "onclick", EventCallback.Factory.Create(this, toggle));
        builder.AddContent(8, label);
        builder.CloseElement();

        builder.OpenComponent<Popover>(9);
        builder.AddComponentParameter(10, nameof(Popover.Id), id);
        builder.AddComponentParameter(11, nameof(Popover.Label), label);
        builder.AddComponentParameter(12, nameof(Popover.ChildContent), _TenLines);
        builder.AddComponentParameter(13, nameof(Popover.Placement), placement);
        builder.CloseComponent();
    };

    /// <summary>The popover content: ten lines of text, tall enough that no side has room in a 300 px high
    /// window.</summary>
    private static readonly RenderFragment _TenLines = static builder =>
    {
        for (int line = 1; line <= 10; line++)
        {
            builder.OpenElement(0, "div");
            builder.AddContent(1, Invariant($"Line {line}"));
            builder.CloseElement();
        }
    };

    #endregion
}
