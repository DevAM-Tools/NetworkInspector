// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using LongOwnerType =
    NetworkInspector.BaseApp.Core.Ui.WidgetType<NetworkInspector.BaseApp.UiTest.Infrastructure.LongOwnerState>;
using RenderTreeBuilder = Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder;
using WidgetView =
    NetworkInspector.BaseApp.Widgets.WidgetView<NetworkInspector.BaseApp.UiTest.Infrastructure.LongOwnerState>;

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The state of the long owner widget: it has none (<c>{}</c>).</summary>
internal sealed record LongOwnerState;

/// <summary>A test-only widget whose owner is not the application and has a 60-character name, so its frame shows a
/// badge as wide
/// as a plugin with a long UI name would; the title is short.</summary>
/// <remarks>
/// <para>Written as a plain component class because the UI test project compiles no <c>.razor</c> file. Render mode:
/// interactive
/// server, as every widget view. Not thread-safe: used on its circuit's dispatcher only.</para>
/// <para>Sync: Dashboard/WidgetColumnsTests (the type id, <see cref="Owner"/>, and <see cref="Title"/>).</para>
/// </remarks>
internal sealed class LongOwnerWidget : WidgetView
{
    /// <summary>The widget type id the tests create with <c>widget.create</c>.</summary>
    internal const string TypeId = "test.longOwner";

    /// <summary>The owner: 60 characters, the badge of the frame.</summary>
    internal const string Owner = "Long Owner Name Of A Test Plugin That Fills The Whole Header";

    /// <summary>The title: short, so it fits a phone header in full.</summary>
    internal const string Title = "Probe";

    /// <summary>The widget type: 16 rem wide at least, state saved like the sample's types.</summary>
    private static readonly LongOwnerType _Type = new(TypeId, LocalText.Fixed(Title), 16, new LongOwnerState(), Owner);

    /// <summary>Registers the widget on a builder; pass it to
    /// <see cref="UiSample.StartAsync(Action{BaseApplicationBuilder}?, string[])"/>.</summary>
    /// <param name="builder">The builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal static void Register(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Widgets.Add<LongOwnerWidget, LongOwnerState>(_Type);
    }

    /// <summary>Renders one line of text.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "data-test", "long-owner-widget");
        builder.AddContent(2, "Long owner probe");
        builder.CloseElement();
    }
}
