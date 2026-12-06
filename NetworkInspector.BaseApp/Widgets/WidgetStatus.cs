// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Widgets;

/// <summary>One text part of a widget's status line.</summary>
/// <param name="Text">The text, shown as text only (never markup); a line wider than its row ends with an
/// ellipsis.</param>
/// <param name="Tooltip">The part's tooltip on hover, keyboard focus, and long press, or null for none.</param>
/// <seealso cref="WidgetStatus"/>
public sealed record WidgetStatusPart(string Text, string? Tooltip = null)
{
    /// <summary>The shown text.</summary>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    public string Text { get; init; } = Text ?? throw new ArgumentNullException(nameof(Text));
}

/// <summary>What a widget's status line shows: a state, drawn as a dot and a word (<see cref="StatusState.None"/> draws
/// neither), and
/// text parts in order, joined by <c> · </c>. Information only: nothing in the line reacts to a click or a
/// key.</summary>
/// <param name="State">The state.</param>
/// <param name="Parts">The parts in order; keep the list unchanged after the set (it is shown as given, not
/// copied).</param>
/// <example><code>
/// new WidgetStatus(StatusState.Busy, [new("counting"), new("3 of 10", "Steps counted so far")])
/// </code></example>
/// <seealso cref="WidgetStatuses"/>
public sealed record WidgetStatus(StatusState State, IReadOnlyList<WidgetStatusPart> Parts)
{
    /// <summary>The parts in order.</summary>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public IReadOnlyList<WidgetStatusPart> Parts { get; init; } = Parts ?? throw new ArgumentNullException(nameof(
        Parts));

    /// <summary>The line as one text: the state word, then the parts, joined by <c> · </c>; for the detached
    /// placeholder.</summary>
    /// <param name="stateWord">The state word in the window language, or null for none.</param>
    /// <returns>The text; empty for a line without word and parts.</returns>
    internal string ToText(string? stateWord)
    {
        StringBuilder text = new(stateWord ?? string.Empty);
        foreach (WidgetStatusPart part in Parts)
        {
            if (text.Length > 0)
            {
                _ = text.Append(" · ");
            }

            _ = text.Append(part?.Text);
        }

        return text.ToString();
    }
}

/// <summary>Sets the status line of a widget by its id, for every window that shows it: the application's and its
/// services' way to
/// tell what a widget does (the widget's own view uses <see cref="WidgetView{TState}.SetStatus"/>). Injectable, and
/// reachable at build
/// as <see cref="WidgetBuilder.Statuses"/>.</summary>
/// <remarks>
/// <para>Thread-safe: any thread, any rate. A set stores the caller's value in the widget's latest-wins slot (one
/// volatile write)
/// and signals the windows, whose lines repaint at most ten times per second; the widget's body never renders for a
/// status. Cost:
/// one scan of the dashboard's columns (bounded by <c>ui.widgets</c>) and no allocation besides the caller's
/// value.</para>
/// <para>Also the route of <c>dashboard.read</c> (<c>status</c> per widget) and <c>widget.setStatus</c>, so the
/// application and agents
/// meet the same refusals.</para>
/// </remarks>
/// <example><code>
/// statuses.TrySet(widgetId, new WidgetStatus(StatusState.Busy, [new("counting"), new("3 of 10", "Steps counted so
/// far")]), out _);
/// </code></example>
/// <seealso cref="WidgetStatus"/>
public sealed class WidgetStatuses : IWidgetStatusRoute
{
    /// <summary>The registrations: the run's composition (the dashboard and the widget types) and the status
    /// board.</summary>
    private readonly WebRegistrations _Web;

    /// <summary>Creates the statuses of one application.</summary>
    /// <param name="web">The registrations.</param>
    internal WidgetStatuses(WebRegistrations web) => _Web = web;

    /// <summary>Sets a widget's status line for every window that shows it.</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="status">The status.</param>
    /// <param name="problem">Why not: the run has not started, the widget does not exist (closed or never created), its
    /// type is not
    /// loaded, or its type has no status line.</param>
    /// <returns><see langword="true"/> when set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="status"/> is null.</exception>
    public bool TrySet(WidgetId widget, WidgetStatus status, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (!_TryCheck(widget, out _, out problem))
        {
            return false;
        }

        _Web.WidgetStatus.Set(widget, status);
        return true;
    }

    /// <summary>Checks that a widget can show a status line now.</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="code">The error code of a refusal: <c>NotFound</c> or <c>InvalidState</c>.</param>
    /// <param name="problem">The sentence of a refusal.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    /// <remarks>Perf: a loop over the layout's columns, no allocation; the columns are an immutable snapshot of one
    /// read.</remarks>
    private bool _TryCheck(WidgetId widget, out CommandErrorCode code, [NotNullWhen(false)] out string? problem)
    {
        if (_Web.Composition is not { } composition)
        {
            code = CommandErrorCode.InvalidState;
            problem = "The application has not started: no widget shows yet.";
            return false;
        }

        foreach (DashboardColumn column in composition.Dashboard.Value.Columns)
        {
            if (column.Widget != widget)
            {
                continue;
            }

            if (!composition.Widgets.TryGet(column.TypeId, out WidgetType? type))
            {
                code = CommandErrorCode.InvalidState;
                problem = Invariant($"The widget {widget.Value} of type {column.TypeId} is not loaded.");
                return false;
            }

            if (!type.HasStatusLine)
            {
                code = CommandErrorCode.InvalidState;
                problem = Invariant($"The widget {widget.Value} of type {column.TypeId} has no status line.");
                return false;
            }

            code = default;
            problem = null;
            return true;
        }

        code = CommandErrorCode.NotFound;
        problem = Invariant($"The widget {widget.Value} does not exist: it was closed or never created.");
        return false;
    }

    #region Route of the dashboard commands

    /// <inheritdoc/>
    WidgetStatusItem? IWidgetStatusRoute.Read(WidgetId widget)
    {
        if (_Web.WidgetStatus.Read(widget) is not { } status)
        {
            return null;
        }

        List<WidgetStatusPartItem> parts = new(status.Parts.Count);
        foreach (WidgetStatusPart part in status.Parts)
        {
            parts.Add(new WidgetStatusPartItem(part.Text, part.Tooltip));
        }

        return new WidgetStatusItem(StateWord(status.State), parts);
    }

    /// <inheritdoc/>
    bool IWidgetStatusRoute.TrySet(WidgetId widget, WidgetStatusItem status, [NotNullWhen(
        false)] out CommandError? error)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (!_TryCheck(widget, out CommandErrorCode code, out string? problem))
        {
            error = new CommandError(code, problem, "widget");
            return false;
        }

        // The definition checked the word and the texts; an unknown word here is a caller that skipped it.
        if (!TryParseState(status.State, out StatusState state))
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, Invariant(
                $"The state '{WebMessages.Clip(status.State ?? string.Empty)}' is unknown."),
                "state");
            return false;
        }

        WidgetStatusPart[] parts = new WidgetStatusPart[status.Parts?.Count ?? 0];
        for (int index = 0; index < parts.Length; index++)
        {
            WidgetStatusPartItem item = status.Parts![index]; // Non-null: the length is 0 when the list is null.
            parts[index] = new WidgetStatusPart(item.Text, item.Tooltip);
        }

        _Web.WidgetStatus.Set(widget, new WidgetStatus(state, parts));
        error = null;
        return true;
    }

    /// <inheritdoc/>
    void IWidgetStatusRoute.Forget(WidgetId widget) => _Web.WidgetStatus.Remove(widget);

    /// <summary>The state word of the agent surface: <c>none</c> or the <c>data-state</c> word.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The word.</returns>
    /// <remarks>Sync: <see cref="WidgetStatusItem.States"/>.</remarks>
    internal static string StateWord(StatusState state) => StatusBar.StateName(state)
        ?? "none";

    /// <summary>The state of a word of <see cref="WidgetStatusItem.States"/>.</summary>
    /// <param name="word">The word.</param>
    /// <param name="state">The state.</param>
    /// <returns><see langword="true"/> for a known word.</returns>
    internal static bool TryParseState(string? word, out StatusState state)
    {
        state = word switch
        {
            "none" => StatusState.None,
            "idle" => StatusState.Idle,
            "busy" => StatusState.Busy,
            "live" => StatusState.Live,
            "ok" => StatusState.Ok,
            "warning" => StatusState.Warning,
            "error" => StatusState.Error,
            _ => (StatusState)byte.MaxValue,
        };
        return state != (StatusState)byte.MaxValue;
    }

    #endregion
}
