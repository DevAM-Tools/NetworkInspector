// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>A row of declared <see cref="Tool"/>s (role <c>toolbar</c>, every tool in the Tab order) drawn as icon
/// buttons with
/// tooltips on one line. The tools that do not fit fold by <see cref="Tool.Priority"/>, lowest first, into one More
/// menu at the
/// row's end (<c>⋮</c>, <c>data-test="tools-more"</c>), which lists them with icon and label, so no tool is lost at
/// narrow widths and
/// nothing scrolls sideways.</summary>
/// <remarks>
/// The module <c>ToolRow.razor.js</c> measures the row when its room or its tools change (a resize observer and a
/// mutation
/// observer, no per-frame work), hides the tools that fold, and reports their ids here (<see cref="ToolRowBridge"/>);
/// the menu lists
/// the folded tools from the data, never a second copy of the buttons. Before the first measure, in the prerender, and
/// without
/// script every tool shows inline and the More button hides. Each render reads every tool's <see cref="Tool.State"/>; a
/// tool whose
/// check throws, or that is disabled without a reason, is left out of the row with one Error per tool id and row
/// (<c>Tool {id} of {owner} failed: …</c>, source <see cref="Owner"/>). A run re-renders the component that declared
/// the tool when
/// <see cref="Tool.Run"/> is its method, else this row. Render mode: its parent's (Interactive Server in the shell).
/// Not
/// thread-safe: the renderer calls it on the window's dispatcher.
/// </remarks>
/// <example>
/// <code>
/// &lt;ToolRow AccessibleName="@_T.GalleryTools" Tools="@_Tools" Owner="Sample" /&gt;
/// </code>
/// </example>
/// <seealso cref="Tool"/>
/// <seealso cref="ToolOrder"/>
/// <seealso cref="PageTopRow"/>
public partial class ToolRow : IAsyncDisposable
{
    #region Configuration and state

    /// <summary>The module address. Sync: <c>ToolRow.razor.js</c> (<c>attach</c>, <c>detach</c>).</summary>
    private const string _ModuleUrl = "./_content/NetworkInspector.BaseApp/Components/Shared/ToolRow.razor.js";

    /// <summary>Numbers the rows of the process, so each row's More menu has its own popover id (several rows show at
    /// once).</summary>
    /// <remarks>Shared by every circuit: <see cref="Interlocked.Increment(ref long)"/> is the one access.</remarks>
    private static long _Rows;

    /// <summary>
    /// The popover id of this row's More menu. Sync: <c>wwwroot/shell.js</c> <c>popoverTrigger</c> finds the More
    /// button
    /// through <c>data-tool-row</c> and <c>data-test="tools-more"</c>.</summary>
    private readonly string _MoreId = Invariant($"tool-row-more-{Interlocked.Increment(ref _Rows)}");

    /// <summary>The ids of the tools that failed in this row; each wrote its one Error and stays out of the
    /// row.</summary>
    private readonly HashSet<string> _Failed = new(StringComparer.Ordinal);

    /// <summary>The ids the module reported as folded, each one a declared tool's id.</summary>
    private HashSet<string> _Folded = new(StringComparer.Ordinal);

    /// <summary>The accessible name of the row (<c>aria-label</c>), normally the page title.</summary>
    [Parameter, EditorRequired]
    public string AccessibleName { get; set; } = string.Empty;

    /// <summary>The tools in declaration order; ids unique in the row.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<Tool> Tools { get; set; } = [];

    /// <summary>Who declared the tools: the source of the Error of a failing tool and named in its text.</summary>
    [Parameter]
    public string Owner { get; set; } = WebMessages.ApplicationOwner;

    /// <summary>The window's script runtime.</summary>
    [Inject]
    private IJSRuntime _Js { get; set; } = null!;

    /// <summary>The window's popovers (the More menu).</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The composition (the messages).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The window's services: the command runner of the tools of actions, looked up only when the row has
    /// one.</summary>
    [Inject]
    private IServiceProvider _Services { get; set; } = null!;

    /// <summary>The row element the module measures.</summary>
    private ElementReference _Root;

    /// <summary>The module once attached, or null.</summary>
    private IJSObjectReference? _Module;

    /// <summary>The module's way back to this row, or null before the module attached.</summary>
    private DotNetObjectReference<ToolRowBridge>? _Bridge;

    /// <summary>Whether the component was disposed (an import that finishes later detaches at once).</summary>
    private bool _Disposed;

    /// <summary>Follows the popover state for the expanded state of the More button.</summary>
    protected override void OnInitialized() => _Popovers.Changed += _OnPopovers;

    /// <summary>Checks the parameters.</summary>
    /// <exception cref="ArgumentException">The name or the owner is empty, a tool is null, or two tools share an
    /// id.</exception>
    /// <exception cref="ArgumentNullException">No tool list.</exception>
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(AccessibleName);
        ArgumentException.ThrowIfNullOrWhiteSpace(Owner);
        ArgumentNullException.ThrowIfNull(Tools);

        // A second tool of the same id would break the row's keys, its fold report, and the popover a tool opens.
        HashSet<string> ids = new(Tools.Count, StringComparer.Ordinal);
        foreach (Tool? tool in Tools)
        {
            if (tool is null)
            {
                throw new ArgumentException(Invariant($"The tool row {AccessibleName} holds a null tool."), nameof(Tools));
            }

            if (!ids.Add(tool.Id))
            {
                throw new ArgumentException(Invariant($"Tool {tool.Id} is declared twice in the tool row {AccessibleName}."), nameof(Tools));
            }
        }
    }

    #endregion

    #region State checks

    /// <summary>The tools this render shows, each with its state read now; the failed ones are left out.</summary>
    /// <returns>The shown tools in declaration order.</returns>
    private IReadOnlyList<ShownTool> _Shown() => Check(Tools, _Failed, _Composition.Messages, Owner, ActionTools.For(
        Tools, _Composition, _Services, _View));

    /// <summary>Reads the state of each tool that has not failed and leaves out the tools whose check throws or that
    /// are disabled
    /// without a reason, writing one Error for each the first time. A tool of an action (<see cref="Tool.ForAction"/>)
    /// becomes a tool
    /// with the action's label, icon, tooltip, state, and run; one whose action answers nothing is left out the same
    /// way.</summary>
    /// <param name="tools">The declared tools, none null.</param>
    /// <param name="failed">The ids that failed before; the new failures are added.</param>
    /// <param name="messages">Where a failure is reported.</param>
    /// <param name="owner">The owner: the source of the Error and named in its text.</param>
    /// <param name="actions">What resolves the tools of actions, or null when none of the tools stands for an
    /// action.</param>
    /// <returns>The shown tools with their states, in declaration order.</returns>
    /// <remarks>Side effects: adds to <paramref name="failed"/> and emits one Error per new failure. Cost: one list per
    /// call.</remarks>
    internal static IReadOnlyList<ShownTool> Check(IReadOnlyList<Tool> tools, HashSet<string> failed,
        IMessageSink messages, string owner,
        ActionTools? actions = null)
    {
        List<ShownTool> shown = new(tools.Count);
        foreach (Tool declared in tools)
        {
            if (failed.Contains(declared.Id))
            {
                continue;
            }

            // A tool of an action: the action's parts for its subject, read now; an action that answers nothing leaves
            // the tool out.
            Tool tool = declared;
            if (declared.ActionId is { } actionId)
            {
                if (actions?.ToolOf(declared) is not { } resolved)
                {
                    _Fail(declared, failed, messages, owner, Invariant($"its action {actionId} answers nothing for this subject."), null);
                    continue;
                }

                tool = resolved;
            }

            // The check is the declaring code's (a page, a plugin's widget): catch everything else, so one broken tool
            // leaves the
            // row and its page working. Rejected: letting it throw, which would replace the whole page or widget by its
            // fault card.
            ToolState state;
            try
            {
                state = tool.State is { } read
                    ? read()
                    : new ToolState();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _Fail(tool, failed, messages, owner, ContributionBoundary.SafeMessage(exception), exception);
                continue;
            }

            // A disabled tool shows its reason as its tooltip; without one a person could not learn why it does
            // nothing.
            if (!state.Enabled && string.IsNullOrWhiteSpace(state.Reason))
            {
                _Fail(tool, failed, messages, owner, "it is disabled without a reason.", null);
                continue;
            }

            shown.Add(new ShownTool(tool, state));
        }

        return shown;
    }

    /// <summary>Marks a tool failed and writes its one Error.</summary>
    /// <param name="tool">The tool.</param>
    /// <param name="failed">The failed ids.</param>
    /// <param name="messages">Where the Error goes.</param>
    /// <param name="owner">The owner.</param>
    /// <param name="reason">The sentence after <c>failed:</c>.</param>
    /// <param name="exception">The exception behind it, or null.</param>
    private static void _Fail(Tool tool, HashSet<string> failed, IMessageSink messages, string owner, string reason,
        Exception? exception)
    {
        if (failed.Add(tool.Id))
        {
            messages.Emit(MessageType.Error, owner, Invariant($"Tool {tool.Id} of {owner} failed: {reason}"), exception);
        }
    }

    #endregion

    #region Fold

    /// <summary>The shown tools that fold, in the order the More menu lists them.</summary>
    /// <param name="shown">The shown tools in declaration order.</param>
    /// <returns>The folded ones, priority first; empty while every tool fits.</returns>
    /// <remarks>The module folds by the same rule (<see cref="ToolOrder"/>), so the count of reported ids among the
    /// shown tools
    /// selects exactly the tools it hid; a report that names other ids changes nothing.</remarks>
    private List<ShownTool> _FoldedOf(IReadOnlyList<ShownTool> shown)
    {
        if (_Folded.Count == 0 || shown.Count == 0)
        {
            return [];
        }

        int folded = 0;
        Tool[] tools = new Tool[shown.Count];
        for (int index = 0; index < shown.Count; index++)
        {
            tools[index] = shown[index].Tool;
            if (_Folded.Contains(tools[index].Id))
            {
                folded++;
            }
        }

        IReadOnlyList<Tool> order = ToolOrder.Fold(tools, shown.Count - folded);
        List<ShownTool> entries = new(order.Count);
        foreach (Tool tool in order)
        {
            entries.Add(shown[Array.IndexOf(tools, tool)]);
        }

        return entries;
    }

    /// <summary>Takes the module's report of the folded tools.</summary>
    /// <param name="ids">The ids of the tools the module hid; untrusted.</param>
    /// <returns>A task that ends after the row re-rendered when the set changed.</returns>
    /// <remarks>Security: the list comes from the browser, so a page script may forge it. Only the ids of declared
    /// tools are kept
    /// (at most the tool count), and the menu takes only their count, so a forged report can neither add a tool,
    /// reorder the menu,
    /// nor grow the row's state; the size of the list is bounded by the circuit's message size. Rejected: listing the
    /// reported ids
    /// as sent, which would let a forged report name a tool twice or in any order. Residual risk: a forged report shows
    /// a menu entry
    /// next to a still visible tool, which a page script could do to the DOM anyway.</remarks>
    internal Task OnFoldedAsync(string?[]? ids) => InvokeAsync(() =>
    {
        HashSet<string> folded = new(StringComparer.Ordinal);
        foreach (string? id in ids ?? [])
        {
            if (id is not null && _IsDeclared(id))
            {
                _ = folded.Add(id);
            }
        }

        if (!folded.SetEquals(_Folded))
        {
            _Folded = folded;
            StateHasChanged();
        }
    });

    /// <summary>Whether a tool of this id is declared in the row.</summary>
    /// <param name="id">The id.</param>
    /// <returns>True for a declared id.</returns>
    private bool _IsDeclared(string id)
    {
        foreach (Tool tool in Tools)
        {
            if (string.Equals(tool.Id, id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Attaches the measuring module after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || !RendererInfo.IsInteractive)
        {
            return;
        }

        try
        {
            IJSObjectReference module = await _Js.InvokeAsync<IJSObjectReference>("import", _ModuleUrl).ConfigureAwait(true);
            if (_Disposed)
            {
                await module.DisposeAsync().ConfigureAwait(true);
                return;
            }

            _Module = module;
            _Bridge = DotNetObjectReference.Create(new ToolRowBridge(this));
            await module.InvokeVoidAsync("attach", _Root, _Bridge).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The window closed while the module loaded: nothing to measure.
        }
    }

    #endregion

    #region Runs and the More menu

    /// <summary>The callback of a tool's run: its declaring component re-renders after it (the run changed that
    /// component's
    /// state, which builds the tools), else <paramref name="fallback"/>.</summary>
    /// <param name="tool">The tool.</param>
    /// <param name="fallback">The component that re-renders when the run is no method of a component (a lambda over
    /// locals).</param>
    /// <returns>The callback.</returns>
    /// <remarks>Also the run of the entries a widget frame draws in its header menu.</remarks>
    internal static EventCallback RunOf(Tool tool, object fallback)
    {
        object receiver = tool.Run.Target is IHandleEvent declaring
            ? declaring
            : fallback;
        return EventCallback.Factory.Create(receiver, tool.Run);
    }

    /// <summary>The attributes of a tool's button: its hooks and its tooltip (the reason while disabled).</summary>
    /// <param name="shown">The tool and its state.</param>
    /// <returns>The attributes.</returns>
    /// <remarks>Sync: <c>ToolRow.razor.js</c> reads <c>data-tool</c> and <c>data-priority</c>; <c>wwwroot/shell.js</c>
    /// <c>popoverTrigger</c> reads <c>data-popover-trigger</c>, so a popover of the tool's id opens at the
    /// tool.</remarks>
    private static Dictionary<string, object> _HooksOf(ShownTool shown) => new(4, StringComparer.Ordinal)
    {
        ["data-tool"] = shown.Tool.Id,
        ["data-priority"] = shown.Tool.Priority.ToString(CultureInfo.InvariantCulture),
        ["data-popover-trigger"] = shown.Tool.Id,
        ["data-tip"] = TipOf(shown),
    };

    /// <summary>The tooltip of a tool now: its reason while disabled, else its tooltip.</summary>
    /// <param name="shown">The tool and its state.</param>
    /// <returns>The text.</returns>
    internal static string TipOf(ShownTool shown) => shown.State.Enabled
        ? shown.Tool.Tooltip
        : shown.State.Reason!; // Non-null: Check leaves out a disabled tool without a reason.

    /// <summary>The attributes of the More button.</summary>
    private Dictionary<string, object> _MoreHooks => new(4, StringComparer.Ordinal)
    {
        ["data-test"] = "tools-more",
        ["data-popover-trigger"] = _MoreId,
        ["aria-haspopup"] = "menu",
        ["aria-expanded"] = _Popovers.IsOpen(_MoreId)
            ? "true"
            : "false",
    };

    /// <summary>Opens or closes the More menu.</summary>
    private void _ToggleMore() => _Popovers.Toggle(_MoreId);

    /// <summary>Runs a folded tool from the More menu: the menu closes first (the run may open a popup or a popover of
    /// its own),
    /// then the tool runs; a disabled entry runs nothing.</summary>
    /// <param name="shown">The tool and its state at the menu's render.</param>
    /// <returns>A task.</returns>
    private async Task _RunFromMenuAsync(ShownTool shown)
    {
        if (!shown.State.Enabled)
        {
            return;
        }

        if (_Popovers.IsOpen(_MoreId))
        {
            _Popovers.Close();
        }

        await RunOf(shown.Tool, this).InvokeAsync().ConfigureAwait(true);
    }

    /// <summary>The popover state changed in this window.</summary>
    private void _OnPopovers() => _ = InvokeAsync(StateHasChanged);

    #endregion

    #region Disposal

    /// <summary>Stops the observers and releases the module and the bridge; ends quietly when the circuit is
    /// gone.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        _Disposed = true;
        _Popovers.Changed -= _OnPopovers;
        GC.SuppressFinalize(this);
        try
        {
            if (_Module is { } module)
            {
                await module.InvokeVoidAsync("detach", _Root).ConfigureAwait(true);
                await module.DisposeAsync().ConfigureAwait(true);
            }
        }
        catch (Exception exception) when (exception is JSDisconnectedException
            or TaskCanceledException
            or ObjectDisposedException)
        {
            // The circuit is gone; the browser dropped the observers with the page.
        }
        finally
        {
            _Bridge?.Dispose();
        }
    }

    #endregion
}

/// <summary>One tool a <see cref="ToolRow"/> shows in this render, with the state its check answered.</summary>
/// <param name="Tool">The tool.</param>
/// <param name="State">Its state now; disabled only with a reason.</param>
internal readonly record struct ShownTool(Tool Tool, ToolState State);

/// <summary>Resolves the tools of actions of one row render: the action's parts for the tool's subject in the window
/// language, its
/// state, and a run of its command through the window's command runner.</summary>
/// <param name="Registry">The actions of the run.</param>
/// <param name="Resolve">Resolves a text in the window language.</param>
/// <param name="Run">Runs an evaluated action's command with origin Ui.</param>
/// <remarks>Immutable; built per render on the window's dispatcher.</remarks>
internal sealed record ActionTools(ActionRegistry Registry, Func<LocalText, string> Resolve, Func<SubjectAction,
    Task> Run)
{
    /// <summary>The resolver of a row, or null when none of its tools stands for an action (no service is looked up
    /// then).</summary>
    /// <param name="tools">The row's tools.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="services">The window's services (the command runner).</param>
    /// <param name="view">The window's appearance (language), or null for English.</param>
    /// <returns>The resolver, or null.</returns>
    internal static ActionTools? For(IReadOnlyList<Tool> tools, CoreComposition composition, IServiceProvider services,
        ShellView? view)
    {
        if (!tools.Any(static tool => tool.ActionId is not null) || services.GetService(
            typeof(ShellCommands)) is not ShellCommands commands)
        {
            return null;
        }

        string language = view?.Language ?? "en";
        return new ActionTools(composition.Actions, text => text.Resolve(composition.Texts, language),
            async action => _ = await commands.RunAsync(action.Definition.CommandName, action.Parameters, action.Target)
                .ConfigureAwait(true));
    }

    /// <summary>The tool of an action as the row shows it now, or null when the action answers nothing for the tool's
    /// subject.</summary>
    /// <param name="declared">A tool of <see cref="Tool.ForAction"/>.</param>
    /// <returns>The resolved tool: the action's label, icon (the neutral icon for none or an unknown name), tooltip,
    /// and state.</returns>
    internal Tool? ToolOf(Tool declared)
    {
        if (declared.ActionId is not { } id || Registry.ForAction(id, declared.Subject) is not { } action)
        {
            return null;
        }

        // The action's icon name passed the same name rule when the action was added; IconView draws a name no one
        // added as the
        // neutral icon, and an action without an icon shows the neutral icon too.
        string icon = action.Definition.Icon ?? Icons.File;
        ToolState state = action.State.Enabled
            ? new ToolState()
            : new ToolState(false, Resolve(action.State
                .Reason!)); // Non-null: a disabled action state carries its reason.
        return new Tool(declared.Id, Resolve(action.Definition.Label), icon, Resolve(action.Definition.Tooltip), () =>
            Run(action),
            declared.Priority, () => state);
    }
}

/// <summary>The bridge of the fold script (<c>ToolRow.razor.js</c>) back to its tool row, not for applications: the
/// script reports
/// the ids of the tools it hid through <see cref="Folded"/>. Public only because the JavaScript interop invokes public
/// types; the
/// constructor is internal and editors hide the type. Sync: <c>ToolRow.razor.js</c> (<c>Folded</c>).</summary>
/// <remarks>Thread safety: stateless; the row moves the report onto its dispatcher.</remarks>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class ToolRowBridge
{
    /// <summary>The row.</summary>
    private readonly ToolRow _Row;

    /// <summary>Creates the bridge.</summary>
    /// <param name="row">The row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="row"/> is null.</exception>
    internal ToolRowBridge(ToolRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _Row = row;
    }

    /// <summary>The ids of the tools the module hid after a measure; every argument is untrusted.</summary>
    /// <param name="ids">The ids, in the order the module folded them.</param>
    /// <returns>A task.</returns>
    [JSInvokable]
    public Task Folded(string?[]? ids) => _Row.OnFoldedAsync(ids);
}
