// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Widgets;

/// <summary>The base class of every widget's view. The frame passes the widget id and its typed state; the view changes
/// its state
/// only through <see cref="SetStateAsync"/> (one <c>widget.setState</c> command), reports a status line and a block
/// state, and
/// declares its header tools (<see cref="Tools"/>), which the frame draws in its header.</summary>
/// <remarks>Render mode: interactive server, like the shell. One instance per rendering: two windows render two
/// instances of one
/// widget; the state is shared through the command, the status through the frame of every window, and the block state
/// is per
/// rendering. Call the protected members on the component's dispatcher. After each render the view hands
/// <see cref="Tools"/> to
/// its frame (it implements <see cref="IHandleAfterRender"/> again for that and then calls <c>OnAfterRender</c> and
/// <c>OnAfterRenderAsync</c> as the base does), so a view that overrides those needs no base call.</remarks>
/// <typeparam name="TState">The widget's configuration state; JSON-serializable with the pipeline's strict
/// options.</typeparam>
/// <seealso cref="Tool"/>
public abstract class WidgetView<TState> : ComponentBase, IHandleAfterRender
    where TState : class
{
    /// <summary>The widget this view renders.</summary>
    [Parameter, EditorRequired]
    public WidgetId Widget { get; set; }

    /// <summary>The current state from the dashboard layout.</summary>
    [Parameter, EditorRequired]
    public TState State { get; set; } = null!;

    /// <summary>The frame of this rendering; null only when a view is rendered outside a frame (a caller
    /// bug).</summary>
    [CascadingParameter]
    private WidgetFrameContext? _Frame { get; set; }

    /// <summary>Whether the view rendered once (the first-render flag of <c>OnAfterRender</c>).</summary>
    private bool _Rendered;

    /// <summary>The view's header tools in declaration order, built in the window language; none by default. The frame
    /// draws them
    /// as icon buttons with tooltips after the title, folds them by priority, and lists them in its header menu on a
    /// narrow header; a
    /// tool whose state check throws is left out with one Error. Read after each render of the view, so build the list
    /// in the getter
    /// from the view's state (a run that changes the state renders the view, and the header follows).</summary>
    /// <example>
    /// <code>
    /// protected override IReadOnlyList&lt;Tool&gt; Tools =>
    /// [
    ///     new("reset", T.ResetToZero, Icons.Rotate, T.ResetTip, _ResetAsync,
    ///         state: () => State.Value == 0 ? new ToolState(false, T.AlreadyZero) : new ToolState()),
    /// ];
    /// </code>
    /// </example>
    protected virtual IReadOnlyList<Tool> Tools => [];

    /// <summary>The subject the widget stands for (<c>counter:1</c>), or null for none: the frame's header then opens
    /// the subject's
    /// context menu (right click, long press, the menu key), which the base builds from the actions of the subject's
    /// kind. Read after
    /// each render of the view, like <see cref="Tools"/>.</summary>
    protected virtual Subject? Subject => null;

    /// <summary>Hands the tools to the frame after each render, then runs the view's after-render hooks as the base
    /// does.</summary>
    /// <returns>The task of <c>OnAfterRenderAsync</c>.</returns>
    /// <remarks>Rejected: an override of <c>OnAfterRender</c>, which a view that overrides it without the base call
    /// would silence.
    /// Sync: <c>ComponentBase</c>'s own implementation (first-render flag, then both hooks).</remarks>
    Task IHandleAfterRender.OnAfterRenderAsync()
    {
        bool first = !_Rendered;
        _Rendered = true;
        _Frame?.SetTools(Tools);
        _Frame?.SetSubject(Subject);
        OnAfterRender(first);
        return OnAfterRenderAsync(first);
    }

    /// <summary>The frame, or the caller bug of a view outside one.</summary>
    private WidgetFrameContext _Context => _Frame
        ?? throw new InvalidOperationException("A widget view renders only inside a widget frame.");

    /// <summary>Stores a new state through <c>widget.setState</c> (origin Ui); a refusal shows its message in the
    /// window.</summary>
    /// <param name="state">The new state.</param>
    /// <returns>A task that ends when the command answered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    protected Task SetStateAsync(TState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return _Context.SetStateAsync(JsonSerializer.SerializeToElement(state, BaseJson.Options));
    }

    /// <summary>Sets the widget's status line for every window that shows it: a state (dot and word) and text parts
    /// with optional
    /// tooltips. Only the line repaints (at most ten times per second), never this body. A type declared without a
    /// status line
    /// ignores it. The application sets the same line by widget id through <see cref="WidgetStatuses"/>; the latest set
    /// wins.</summary>
    /// <param name="status">The status.</param>
    /// <exception cref="ArgumentNullException"><paramref name="status"/> is null.</exception>
    /// <example><code>SetStatus(new WidgetStatus(StatusState.Live, [new(time, "Local time")]));</code></example>
    protected void SetStatus(WidgetStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        _Context.SetStatus(status);
    }

    /// <summary>Blocks this rendering with a reason (null clears it); the block card always offers Close.</summary>
    /// <param name="reason">The reason, or null.</param>
    protected void SetBlock(string? reason) => _Context.SetBlock(reason);

    /// <summary>Opens a typed widget popup over this widget only (header to status line) and waits for its answer; the
    /// rest of the page
    /// stays usable. A widget shows one widget popup at a time: a second open is refused, shown as a toast, and returns
    /// not answered.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The answer values record.</typeparam>
    /// <param name="type">The popup type; registered with a view (<c>builder.Popups.Add</c>).</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="cancellation">Ends the wait, not the popup (it stays open for the person and agents).</param>
    /// <returns>The outcome: answered with button and values, or not answered (Cancel, Escape, the widget closed, or
    /// refused).</returns>
    /// <exception cref="InvalidOperationException">The view is rendered outside a widget frame.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="parameters"/> is
    /// null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellation"/> ended the wait.</exception>
    /// <remarks>The open is one <c>ui.popup.open</c> with the widget (origin Ui), so every window that shows this
    /// widget shows the popup,
    /// it follows the widget into a detached window and back, and agents read it in <c>ui.state</c> and answer it. The
    /// wait outlives
    /// this rendering (a detach disposes the dashboard's rendering while the popup moves to the detached window); it
    /// ends with the
    /// answer, the widget's close, or the shutdown. The type's answer command, if any, runs after the answer as for
    /// every popup.
    /// <para>Related: <see cref="PopupOutcome{TResult}"/> (the outcome); the uniqueness lives in the core's popup
    /// stack.</para></remarks>
    /// <example>The sample counter widget renames itself:
    /// <code>
    /// PopupOutcome&lt;RenameResult&gt; outcome = await OpenPopupAsync(SampleWidgets.Rename, new
    /// RenameParameters(_Name), CancellationToken.None);
    /// if (outcome is { Answered: true, Button: "Rename", Value: { } value })
    /// {
    ///     await SetStateAsync(State with { Name = value.Name });
    /// }
    /// </code></example>
    protected async Task<PopupOutcome<TResult>> OpenPopupAsync<TParameters, TResult>(PopupType<TParameters,
        TResult> type,
        TParameters parameters, CancellationToken cancellation)
        where TParameters : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(parameters);
        WidgetFrameContext frame = _Context;
        PopupAnswer answer = await frame.OpenPopupAsync(type.Id, JsonSerializer.SerializeToElement(parameters, BaseJson
            .Options), cancellation)
            .ConfigureAwait(true);
        if (!answer.Answered || answer.ValuesJson is null)
        {
            return new PopupOutcome<TResult>(false, answer.Button, null);
        }

        // The core read the values strictly into the type's answer record before it accepted them, so this read cannot
        // refuse.
        return new PopupOutcome<TResult>(true, answer.Button, JsonSerializer.Deserialize<TResult>(answer.ValuesJson,
            BaseJson.Options));
    }
}

/// <summary>What a frame gives its view: the status line, the block state, the state command, the open of a widget
/// popup, and the
/// place the view hands its header tools to.</summary>
/// <remarks>One per frame instance; used on the frame's circuit only.</remarks>
internal sealed class WidgetFrameContext
{
    /// <summary>Creates the context of one frame.</summary>
    /// <param name="setState">Runs <c>widget.setState</c> with the state JSON.</param>
    /// <param name="setStatus">Stores a status line for every window (ignored for a type without a line).</param>
    /// <param name="blockChanged">Re-renders the frame after the block changed.</param>
    /// <param name="openPopup">Opens a widget popup of this widget by type id and parameters JSON and waits for its
    /// outcome.</param>
    internal WidgetFrameContext(Func<JsonElement, Task> setState, Action<WidgetStatus> setStatus, Action blockChanged,
        Func<string, JsonElement, CancellationToken, Task<PopupAnswer>> openPopup)
    {
        _SetState = setState;
        _SetStatus = setStatus;
        _BlockChanged = blockChanged;
        _OpenPopup = openPopup;
    }

    /// <summary>Opens a widget popup and waits.</summary>
    private readonly Func<string, JsonElement, CancellationToken, Task<PopupAnswer>> _OpenPopup;

    /// <summary>Opens a widget popup of this frame's widget (<c>ui.popup.open</c> with the widget, origin Ui) and waits
    /// for its outcome.</summary>
    /// <param name="typeId">The popup type id.</param>
    /// <param name="parameters">The parameters as JSON.</param>
    /// <param name="cancellationToken">Ends the wait, not the popup.</param>
    /// <returns>The outcome; not answered when the open was refused (the frame shows the refusal as a toast).</returns>
    internal Task<PopupAnswer> OpenPopupAsync(string typeId, JsonElement parameters,
        CancellationToken cancellationToken) =>
        _OpenPopup(typeId, parameters, cancellationToken);

    /// <summary>Runs the state command.</summary>
    private readonly Func<JsonElement, Task> _SetState;

    /// <summary>Stores a status line.</summary>
    private readonly Action<WidgetStatus> _SetStatus;

    /// <summary>Re-renders the frame.</summary>
    private readonly Action _BlockChanged;

    /// <summary>The view's header tools of its latest render; empty before the view rendered and after it
    /// failed.</summary>
    internal IReadOnlyList<Tool> Tools { get; private set; } = [];

    /// <summary>Raised after the view handed its tools (after each of its renders): the header's tools render again,
    /// never the whole
    /// frame (that would render the view again, which would hand its tools again).</summary>
    internal event Action? ToolsChanged;

    /// <summary>Raised by the failure panel's Retry: the header forgets which tools failed, so each is checked again
    /// (one new Error for
    /// a tool that still fails).</summary>
    internal event Action? ToolsRetried;

    /// <summary>Lets the header check every tool again (the frame's Retry).</summary>
    internal void RetryTools() => ToolsRetried?.Invoke();

    /// <summary>Takes the view's tools and lets the header draw them.</summary>
    /// <param name="tools">The tools; null counts as none.</param>
    internal void SetTools(IReadOnlyList<Tool>? tools)
    {
        Tools = tools ?? [];
        ToolsChanged?.Invoke();
    }

    /// <summary>The subject the view stands for, of its latest render, or null.</summary>
    internal Subject? Subject { get; private set; }

    /// <summary>Raised when the view's subject changed (never for an unchanged one, so the frame's render cannot
    /// loop).</summary>
    internal event Action? SubjectChanged;

    /// <summary>Takes the view's subject; raises <see cref="SubjectChanged"/> only when it differs.</summary>
    /// <param name="subject">The subject, or null for none.</param>
    internal void SetSubject(Subject? subject)
    {
        if (Nullable.Equals(Subject, subject))
        {
            return;
        }

        Subject = subject;
        SubjectChanged?.Invoke();
    }

    /// <summary>The block reason of this rendering, or null.</summary>
    internal string? BlockReason { get; private set; }

    /// <summary>Runs <c>widget.setState</c>.</summary>
    /// <param name="state">The state.</param>
    /// <returns>A task.</returns>
    internal Task SetStateAsync(JsonElement state) => _SetState(state);

    /// <summary>Stores the status line.</summary>
    /// <param name="status">The status.</param>
    internal void SetStatus(WidgetStatus status) => _SetStatus(status);

    /// <summary>Sets or clears the block reason; a change re-renders the frame.</summary>
    /// <param name="reason">The reason, or null.</param>
    internal void SetBlock(string? reason)
    {
        if (string.Equals(BlockReason, reason, StringComparison.Ordinal))
        {
            return;
        }

        BlockReason = reason;
        _BlockChanged();
    }
}
