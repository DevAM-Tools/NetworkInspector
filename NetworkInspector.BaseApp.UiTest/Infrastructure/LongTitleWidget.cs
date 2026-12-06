// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using LongTitleType =
    NetworkInspector.BaseApp.Core.Ui.WidgetType<NetworkInspector.BaseApp.UiTest.Infrastructure.LongTitleState>;
using RenderTreeBuilder = Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder;
using WidgetView =
    NetworkInspector.BaseApp.Widgets.WidgetView<NetworkInspector.BaseApp.UiTest.Infrastructure.LongTitleState>;

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The state of the long title widget: it has none (<c>{}</c>).</summary>
internal sealed record LongTitleState;

/// <summary>A test-only widget whose title has 200 characters, so every place that names a widget by its title (the
/// widget chooser's
/// list, the frame header) has to shorten it and show the whole title as a tooltip.</summary>
/// <remarks>
/// <para>Written as a plain component class because the UI test project compiles no <c>.razor</c> file. Render mode:
/// interactive
/// server, as every widget view. Not thread-safe: used on its circuit's dispatcher only.</para>
/// <para>Sync: Dashboard/WidgetChooserTests (the type id and <see cref="Title"/>).</para>
/// </remarks>
internal sealed class LongTitleWidget : WidgetView
{
    /// <summary>The widget type id the tests create with <c>widget.create</c>.</summary>
    internal const string TypeId = "test.longTitle";

    /// <summary>The title: 200 characters without a line break, so it never fits one line of a menu or a
    /// header.</summary>
    internal static readonly string Title = ("Long Title Of A Test Widget " + new string('W', 172))[..200];

    /// <summary>The widget type: 16 rem wide at least, state saved like the sample's types.</summary>
    private static readonly LongTitleType _Type = new(TypeId, LocalText.Fixed(Title), 16, new LongTitleState(), "Test");

    /// <summary>Registers the widget on a builder; pass it to
    /// <see cref="UiSample.StartAsync(Action{BaseApplicationBuilder}?, string[])"/>.</summary>
    /// <param name="builder">The builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal static void Register(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Widgets.Add<LongTitleWidget, LongTitleState>(_Type);
    }

    /// <summary>Renders one line of text.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "data-test", "long-title-widget");
        builder.AddContent(2, "Long title probe");
        builder.CloseElement();
    }
}
