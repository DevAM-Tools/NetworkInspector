// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The state of a <see cref="Tool"/> when its row renders: whether it runs, why not, and the pressed state of
/// a toggle.</summary>
/// <param name="Enabled">Whether a click runs the tool; false keeps it focusable and shows <paramref name="Reason"/> as
/// its tooltip.</param>
/// <param name="Reason">Why the tool does not run now, in the window language; required while
/// <paramref name="Enabled"/> is false
/// (a disabled tool without a reason is left out of its row with one Error); ignored while enabled.</param>
/// <param name="Pressed">The state of a toggle (<c>aria-pressed</c>), or null for a plain tool.</param>
/// <remarks>Invariant: <c>new ToolState()</c> is an enabled plain tool (the parameterless constructor below); without
/// it a struct's
/// <c>new()</c> would be <see langword="default"/>, a disabled tool without a reason. <see langword="default"/> stays
/// disabled.</remarks>
/// <seealso cref="Tool"/>
public readonly record struct ToolState(bool Enabled = true, string? Reason = null, bool? Pressed = null)
{
    /// <summary>An enabled tool that is no toggle.</summary>
    public ToolState()
        : this(true)
    {
    }
}

/// <summary>One declared tool of a page top row or a widget header: an icon button with an accessible name and a
/// tooltip that
/// <see cref="ToolRow"/> draws, and that folds by <see cref="Priority"/> into the row's More menu, where it shows with
/// its icon and
/// its label.</summary>
/// <remarks>
/// A tool is data, not markup: the row draws it inline and, while it is folded, as an entry of the More menu, so a tool
/// never
/// renders twice as a control and holds no state of its own. Declare the tools in the window language on each render (a
/// property
/// that builds the list), so labels, tooltips, and states follow a language change and the page's state. A tool that
/// opens a
/// <see cref="Popover"/> gives the popover its own <see cref="Id"/>: the popover then sits at the tool, or at the More
/// button while
/// the tool is folded. Immutable; thread-safe; <see cref="Run"/> and <see cref="State"/> run on the window's
/// dispatcher.
/// Architecture: docs/architecture.md § BaseApp (the top row).
/// </remarks>
/// <example>
/// <code>
/// private IReadOnlyList&lt;Tool&gt; _Tools =>
/// [
///     new("reset", T.Reset, Icons.Rotate, T.ResetTip, _ResetAsync, priority: 2,
///         state: () => _Value == 0 ? new ToolState(false, T.AlreadyZero) : new ToolState()),
/// ];
/// </code>
/// </example>
/// <seealso cref="ToolState"/>
/// <seealso cref="ToolRow"/>
public sealed record Tool
{
    /// <summary>Declares a tool.</summary>
    /// <param name="id">The tool's id, unique in its row: the <c>data-tool</c> hook and the id of a popover it
    /// opens.</param>
    /// <param name="label">The accessible name and the text of its More-menu entry, in the window language.</param>
    /// <param name="icon">A constant of <see cref="Icons"/> or an application icon
    /// (<see cref="ShellBuilder.AddIcon"/>); a name no one
    /// added draws the neutral icon.</param>
    /// <param name="tooltip">What the tool does, in the window language: its tooltip while enabled.</param>
    /// <param name="run">Runs the tool on a click or Enter while enabled.</param>
    /// <param name="priority">Higher stays visible longer when the row lacks room; equal priorities keep the
    /// declaration order
    /// (the later one folds first). Default 0.</param>
    /// <param name="state">Reads the tool's state on each render of its row, or null for always enabled and no toggle.
    /// A check that
    /// throws leaves the tool out of its row with one Error.</param>
    /// <param name="destructive">Whether the tool removes or destroys something: its button and its menu entry show in
    /// the
    /// destructive color. Default false.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="run"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty; <paramref name="label"/> or
    /// <paramref name="tooltip"/> is
    /// empty or white space (<c>Tool {id} needs a label.</c>, <c>Tool {id} needs a tooltip.</c>);
    /// <paramref name="icon"/> is null or
    /// not an icon name (lower-case letters, digits, dashes, and dots, at most 64 characters).</exception>
    /// <remarks>The checks refuse programming errors of the declaring code: a tool is declared in code, never read from
    /// input.</remarks>
    public Tool(string id, string label, string icon, string tooltip, Func<Task> run, int priority = 0,
        Func<ToolState>? state = null,
        bool destructive = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (string.IsNullOrWhiteSpace(label))
        {
            throw new ArgumentException(Invariant($"Tool {id} needs a label."), nameof(label));
        }

        if (string.IsNullOrWhiteSpace(tooltip))
        {
            throw new ArgumentException(Invariant($"Tool {id} needs a tooltip."), nameof(tooltip));
        }

        // A malformed icon name fails here, naming the tool; a well-formed name no one added draws the neutral icon, as
        // at every icon
        // place (the catalog of the run is not known to a tool, which is declared on each render).
        if (!IconCatalog.IsValidName(icon))
        {
            throw new ArgumentException(Invariant($"Tool {id} names the icon '{WebMessages.Clip(icon ?? string.Empty)}', which is not an icon name: ")
                + Invariant($"lower-case letters, digits, dashes, and dots, at most {IconCatalog.MaxNameLength} characters."), nameof(icon));
        }

        ArgumentNullException.ThrowIfNull(run);
        Id = id;
        Label = label;
        Icon = icon;
        Tooltip = tooltip;
        Run = run;
        Priority = priority;
        State = state;
        Destructive = destructive;
    }

    /// <summary>The placeholder tool of an action; the row replaces it by the action's parts when it renders.</summary>
    /// <param name="actionId">The action id, also the tool's id.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="priority">The fold priority.</param>
    private Tool(string actionId, Subject subject, int priority)
    {
        Id = actionId;
        Label = actionId;
        Icon = Icons.File;
        Tooltip = actionId;
        Run = static () => Task.CompletedTask;
        Priority = priority;
        ActionId = actionId;
        Subject = subject;
    }

    /// <summary>Declares a tool that stands for an action: the row takes its label, icon, tooltip, and state from the
    /// action for
    /// <paramref name="subject"/> each time it renders, and a click runs the action's command (origin <c>ui</c>) with
    /// the parameters and
    /// target the action builds from the subject, so a tool and a menu entry that name one action never drift
    /// apart.</summary>
    /// <param name="actionId">The action id; also the tool's id (<c>data-tool</c>).</param>
    /// <param name="subject">The subject the tool stands for, of the action's kind.</param>
    /// <param name="priority">The fold priority (see the constructor).</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentException"><paramref name="actionId"/> is null or empty, or the subject has no kind or
    /// value.</exception>
    /// <remarks>A tool whose action does not exist, takes a subject of another kind, or whose function fails is left
    /// out of its row with
    /// one Error (<c>Tool {id} of {owner} failed: …</c>), like a tool whose check throws: a tool is declared on each
    /// render, so there is
    /// no build step that could refuse it.</remarks>
    /// <example><code>Tool.ForAction("sample.counter.reset", new Subject("counter", "1"), priority: 1)</code></example>
    public static Tool ForAction(string actionId, Subject subject, int priority = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(actionId);
        if (subject.Kind is null || subject.Value is null)
        {
            throw new ArgumentException("A subject needs a kind and a value.", nameof(subject));
        }

        return new Tool(actionId, subject, priority);
    }

    /// <summary>The action the tool stands for, or null for a plain tool.</summary>
    internal string? ActionId { get; }

    /// <summary>The subject of <see cref="ActionId"/>.</summary>
    internal Subject? Subject { get; }

    /// <summary>The tool's id, unique in its row (<c>data-tool</c>).</summary>
    public string Id { get; }

    /// <summary>The accessible name and the text of its More-menu entry.</summary>
    public string Label { get; }

    /// <summary>The icon: a constant of <see cref="Icons"/> or an application icon; a name no one added draws the
    /// neutral icon.</summary>
    public string Icon { get; }

    /// <summary>The tooltip while enabled; <see cref="ToolState.Reason"/> replaces it while disabled.</summary>
    public string Tooltip { get; }

    /// <summary>Runs the tool on a click or Enter while enabled.</summary>
    public Func<Task> Run { get; }

    /// <summary>The fold priority: higher stays visible longer.</summary>
    public int Priority { get; }

    /// <summary>Reads the state on each render of the row, or null for always enabled and no toggle.</summary>
    public Func<ToolState>? State { get; }

    /// <summary>Whether the tool removes or destroys something (the destructive color).</summary>
    public bool Destructive { get; }
}
