// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Dashboard;

/// <summary>The declared tools of a widget view in its frame's header: a <see cref="ToolRow"/> for the wide header and,
/// for the
/// narrow header, the same tools as the entries of the header menu (built from the data, never a second copy of the
/// buttons).
/// Draws nothing while the view declares no tool, so the frame shows no header menu then.</summary>
/// <remarks>
/// It renders again whenever the view handed its tools (<see cref="WidgetFrameContext.ToolsChanged"/>, after each
/// render of the view),
/// so the tools' states follow the view without rendering the whole frame, which would render the view again. It reads
/// each tool's
/// state check once per render (<see cref="ToolRow.Check"/>): a check that throws, or a disabled state without a
/// reason, leaves the
/// tool out of the row and the menu with one Error per tool, frame, and Retry (<c>Tool {id} of {owner} failed: …</c>),
/// and the row
/// gets only the tools that passed; the frame's Retry clears the failed tools, so each is checked again. CSS shows the
/// row from
/// 24 rem of header width and the entries below it, inside the open header menu (Styles/dashboard.css § Header). A
/// plain component
/// class because a Razor component cannot be internal. Not thread-safe: the renderer calls it on the window's
/// dispatcher.
/// </remarks>
/// <seealso cref="WidgetFrame"/>
/// <seealso cref="ToolRow"/>
internal sealed class WidgetToolsHost : ComponentBase, IDisposable
{
    /// <summary>The ids of the tools that failed in this frame; each wrote its one Error.</summary>
    private readonly HashSet<string> _Failed = new(StringComparer.Ordinal);

    /// <summary>The context the view hands its tools to.</summary>
    private WidgetFrameContext? _Followed;

    /// <summary>The frame's context.</summary>
    [Parameter, EditorRequired]
    public WidgetFrameContext Context { get; set; } = null!;

    /// <summary>The accessible name of the row and the menu (the header menu's name).</summary>
    [Parameter, EditorRequired]
    public string Name { get; set; } = string.Empty;

    /// <summary>The widget type's owner: the source of a failing tool's Error and named in its text.</summary>
    [Parameter, EditorRequired]
    public string Owner { get; set; } = string.Empty;

    /// <summary>The composition (the messages).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's services: the command runner of the tools of actions, looked up only when the view
    /// declares one.</summary>
    [Inject]
    private IServiceProvider _Services { get; set; } = null!;

    /// <summary>The window's appearance (the language of the tools of actions).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>Follows the context's tools (once per context).</summary>
    /// <exception cref="ArgumentNullException">No context.</exception>
    /// <exception cref="ArgumentException">The name or the owner is empty.</exception>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Context);
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(Owner);
        if (!ReferenceEquals(_Followed, Context))
        {
            _Followed?.ToolsChanged -= _OnToolsChanged;
            _Followed?.ToolsRetried -= _OnRetried;
            Context.ToolsChanged += _OnToolsChanged;
            Context.ToolsRetried += _OnRetried;
            _Followed = Context;
        }
    }

    /// <summary>The view handed its tools (on the window's dispatcher, after its render).</summary>
    private void _OnToolsChanged() => StateHasChanged();

    /// <summary>The frame's Retry: forgets the failed tools, so the next render checks each of them again.</summary>
    private void _OnRetried()
    {
        _Failed.Clear();
        StateHasChanged();
    }

    /// <summary>Draws the row and the menu entries of the tools that passed their check.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        IReadOnlyList<ShownTool> shown = ToolRow.Check(Context.Tools, _Failed, _Composition.Messages, Owner,
            ActionTools.For(Context.Tools, _Composition, _Services, _View));
        if (shown.Count == 0)
        {
            return;
        }

        // The wide header: the row (it folds by priority into its own More menu when the header is crowded).
        Tool[] tools = new Tool[shown.Count];
        for (int index = 0; index < shown.Count; index++)
        {
            tools[index] = shown[index].Tool;
        }

        builder.OpenComponent<ToolRow>(0);
        builder.AddComponentParameter(1, nameof(ToolRow.AccessibleName), Name);
        builder.AddComponentParameter(2, nameof(ToolRow.Tools), tools);
        builder.AddComponentParameter(3, nameof(ToolRow.Owner), Owner);
        builder.CloseComponent();

        // The narrow header: one menu entry per tool, icon and label, the tooltip or the reason; a disabled entry runs
        // nothing.
        // Sync: ToolRow.razor (the More menu's entries have the same form).
        builder.OpenElement(4, "div");
        builder.AddAttribute(5, "class", "ni-widget-tool-menu");
        builder.AddAttribute(6, "role", "menu");
        builder.AddAttribute(7, "aria-label", Name);
        foreach (ShownTool item in shown)
        {
            builder.AddContent(8, _Entry(item));
        }

        builder.CloseElement();
    }

    /// <summary>One menu entry of a tool.</summary>
    /// <param name="item">The tool and its state now.</param>
    /// <returns>The fragment; its own region of the render tree.</returns>
    private RenderFragment _Entry(ShownTool item) => builder =>
    {
        builder.OpenElement(0, "button");
        builder.SetKey(item.Tool.Id);
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "class", item.Tool.Destructive
            ? "ni-context-entry ni-destructive"
            : "ni-context-entry");
        builder.AddAttribute(3, "role", item.State.Pressed is null
            ? "menuitem"
            : "menuitemcheckbox");
        if (item.State.Pressed is bool pressed)
        {
            builder.AddAttribute(4, "aria-checked", pressed
                ? "true"
                : "false");
        }

        if (!item.State.Enabled)
        {
            builder.AddAttribute(5, "aria-disabled", "true");
        }
        else
        {
            builder.AddAttribute(6, "onclick", ToolRow.RunOf(item.Tool, this));
        }

        builder.AddAttribute(7, "data-tool", item.Tool.Id);
        builder.AddAttribute(8, "data-tip", ToolRow.TipOf(item));
        builder.OpenComponent<IconView>(9);
        builder.AddComponentParameter(10, nameof(IconView.Name), item.Tool.Icon);
        builder.CloseComponent();
        builder.OpenElement(11, "span");
        builder.AddAttribute(12, "class", "ni-context-label");
        builder.AddContent(13, item.Tool.Label);
        builder.CloseElement();
        builder.CloseElement();
    };

    /// <summary>Stops following the context.</summary>
    public void Dispose()
    {
        _Followed?.ToolsChanged -= _OnToolsChanged;
        _Followed?.ToolsRetried -= _OnRetried;
    }
}
