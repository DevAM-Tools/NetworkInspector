// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using CloseQuestionParameters = NetworkInspector.BaseApp.Core.Ui.CloseQuestionParameters;
using CommandError = NetworkInspector.BaseApp.Core.Commands.CommandError;
using CoreComposition = NetworkInspector.BaseApp.Core.CoreComposition;
using EventCallback = Microsoft.AspNetCore.Components.EventCallback;
using InjectAttribute = Microsoft.AspNetCore.Components.InjectAttribute;
using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using Popover = NetworkInspector.BaseApp.Components.Shared.Popover;
using PopoverService = NetworkInspector.BaseApp.Components.Shared.PopoverService;
using PopupHandle = NetworkInspector.BaseApp.Core.Ui.PopupHandle<NetworkInspector.BaseApp.Core.Ui.CloseQuestionResult>;
using ProbeType = NetworkInspector.BaseApp.Core.Ui.PopupType<
    NetworkInspector.BaseApp.UiTest.Infrastructure.LayerProbeParameters,
        NetworkInspector.BaseApp.UiTest.Infrastructure.LayerProbeResult>;
using ProbeView = NetworkInspector.BaseApp.Components.Shared.PopupView<
    NetworkInspector.BaseApp.UiTest.Infrastructure.LayerProbeParameters,
        NetworkInspector.BaseApp.UiTest.Infrastructure.LayerProbeResult>;
using RenderFragment = Microsoft.AspNetCore.Components.RenderFragment;
using RenderTreeBuilder = Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder;

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The parameters of the layer probe popup.</summary>
/// <param name="Name">A label; the probe shows it.</param>
internal sealed record LayerProbeParameters(string Name = "probe");

/// <summary>The answer of the layer probe popup.</summary>
/// <param name="Done">Always true.</param>
internal sealed record LayerProbeResult(bool Done = true);

/// <summary>The test-only parts of the layer order journeys: a popup type <c>test.layerProbe</c> whose view holds a
/// popover
/// trigger (a popover opened inside a page popup), and the close question asked the way the desktop close flow asks it
/// (<c>PopupService.TryAskToClose</c>), without a desktop window.</summary>
/// <remarks>
/// <para>Thread safety: the composition is published once by the <c>Composed</c> event (volatile write) and read by the
/// test after
/// the start. One instance per sample.</para>
/// <para>
/// Sync: Shell/LayerOrderTests and Popups/PagePopupTests (the type id, the popover id, and the <c>data-test</c>
/// hooks).
/// </para>
/// </remarks>
internal sealed class LayerProbe
{
    #region Registration

    /// <summary>The popup type id of the probe.</summary>
    internal const string TypeId = "test.layerProbe";

    /// <summary>The popover id inside the probe popup.</summary>
    internal const string PopoverId = "layer-probe";

    /// <summary>The probe popup type: one button, no answer command.</summary>
    private static readonly ProbeType _Type = new(TypeId, LocalText.Fixed("Layer probe"), "UI tests", ["Done"]);

    /// <summary>The composition, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Registers the probe popup and its view on a builder, and keeps the composition.</summary>
    /// <param name="builder">The builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal void Register(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Popups.Add<LayerProbePopup, LayerProbeParameters, LayerProbeResult>(_Type);
        builder.Core.Composed += composition => Volatile.Write(ref _Composition, composition);
    }

    #endregion

    #region Close question

    /// <summary>Asks the close question as the desktop close flow does.</summary>
    /// <returns>The popup id of the question.</returns>
    /// <exception cref="InvalidOperationException">The sample is not composed yet, or the question was refused (the
    /// limit).</exception>
    internal long AskToClose()
    {
        CoreComposition core = Volatile.Read(ref _Composition) ?? throw new InvalidOperationException("The sample is not composed yet.");
        CloseQuestionParameters question = new("Close Sample Application?", [], [], ["The open page"]);
        return core.Popups.TryAskToClose(question, out PopupHandle? asked, out CommandError? error)
            ? asked.Id.Value
            : throw new InvalidOperationException(error.Value.Message);
    }

    #endregion
}

/// <summary>The view of the layer probe popup: a button that toggles a popover of ten lines, through the window's
/// <see cref="PopoverService"/>.</summary>
/// <remarks>A plain component class (a render tree in C#): the UI test project compiles no <c>.razor</c> file. Render
/// mode:
/// interactive server, as every popup view. Not thread-safe: used on its circuit's dispatcher only.</remarks>
internal sealed class LayerProbePopup : ProbeView, IDisposable
{
    /// <summary>The window's popover state.</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>Follows the window's popover state, so the trigger's <c>aria-expanded</c> stays true.</summary>
    protected override void OnInitialized() => _Popovers.Changed += _OnPopovers;

    /// <summary>Re-renders after the open popover changed.</summary>
    private void _OnPopovers() => StateHasChanged();

    /// <summary>Opens or closes the probe's popover.</summary>
    private void _Toggle() => _Popovers.Toggle(LayerProbe.PopoverId);

    /// <summary>Stops following the popover state.</summary>
    public void Dispose()
    {
        _Popovers.Changed -= _OnPopovers;
        GC.SuppressFinalize(this);
    }

    /// <summary>Renders the trigger and its popover.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "class", "ni-button");
        builder.AddAttribute(3, "data-popover-trigger", LayerProbe.PopoverId);
        builder.AddAttribute(4, "data-test", LayerProbe.PopoverId);
        builder.AddAttribute(5, "aria-haspopup", "dialog");
        builder.AddAttribute(6, "aria-expanded", _Popovers.IsOpen(LayerProbe.PopoverId)
            ? "true"
            : "false");
        builder.AddAttribute(7, "onclick", EventCallback.Factory.Create(this, _Toggle));
        builder.AddContent(8, Parameters.Name);
        builder.CloseElement();

        builder.OpenComponent<Popover>(9);
        builder.AddComponentParameter(10, nameof(Popover.Id), LayerProbe.PopoverId);
        builder.AddComponentParameter(11, nameof(Popover.Label), "Layer probe");
        builder.AddComponentParameter(12, nameof(Popover.ChildContent), _TenLines);
        builder.CloseComponent();
    }

    /// <summary>The popover content: ten lines of text.</summary>
    private static readonly RenderFragment _TenLines = static content =>
    {
        for (int line = 1; line <= 10; line++)
        {
            content.OpenElement(0, "div");
            content.AddContent(1, Invariant($"Line {line}"));
            content.CloseElement();
        }
    };
}
