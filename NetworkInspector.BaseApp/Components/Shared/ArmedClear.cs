// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>
/// The two-press clear of a page's top row: the first press of the clear tool arms it (pressed, in the danger fill, its
/// tooltip
/// says that the next press clears) and adds a Cancel tool; the second press clears. A page holds one per clear and
/// puts
/// <see cref="Tools"/> into its top row on each render.
/// </summary>
/// <remarks>
/// <para>States: with nothing to clear the clear tool is disabled with the empty reason and the clear is disarmed;
/// idle, the tool is
/// enabled with the idle tooltip; armed, it is pressed with the armed tooltip and the Cancel tool <c>{id}-cancel</c>
/// follows it.
/// The second press disarms before it runs the clear, so a failing clear never leaves the tool armed. The page disarms
/// with
/// <see cref="Disarm"/> when it leaves (its <c>Dispose</c>), so an armed clear never waits on a page shown again
/// later.</para>
/// <para>The texts are taken at construction in the window language of that moment: create a new instance when the
/// language
/// changes (the new one starts disarmed). Rejected: the confirm popup, which covers the page for a decision the armed
/// tool states in
/// place. Not thread-safe: the page's circuit (its dispatcher) is the only caller.
/// Sync: Styles/foundation.css (the armed destructive
/// tool), README § Shell (Tools).</para>
/// </remarks>
/// <example>
/// <code>
/// _Clear = new ArmedClear("messages-clear", t.ClearAll, t.ClearMessagesIdle, t.ClearMessagesArmed, t.Cancel,
/// t.ClearCancelTip,
///     t.NoMessages, _ClearNowAsync, StateHasChanged);
/// IReadOnlyList&lt;Tool&gt; tools = [_DetailsTool(), _CopyAllTool(), .. _Clear.Tools(_Source.Count)];
/// </code>
/// </example>
/// <seealso cref="Tool"/>
/// <seealso cref="ToolState"/>
public sealed class ArmedClear
{
    #region Configuration and state

    /// <summary>The state of an idle clear tool: enabled, not pressed.</summary>
    private static readonly Func<ToolState> _IdleState = static () => new ToolState(true, null, false);

    /// <summary>The state of an armed clear tool: enabled, pressed.</summary>
    private static readonly Func<ToolState> _ArmedState = static () => new ToolState(true, null, true);

    /// <summary>The id of the clear tool; the Cancel tool's id is this with <c>-cancel</c>.</summary>
    private readonly string _Id;

    /// <summary>The label of the clear tool.</summary>
    private readonly string _Label;

    /// <summary>The tooltip of the idle clear tool for a count.</summary>
    private readonly Func<long, string> _IdleTip;

    /// <summary>The tooltip of the armed clear tool for a count.</summary>
    private readonly Func<long, string> _ArmedTip;

    /// <summary>The label of the Cancel tool.</summary>
    private readonly string _CancelLabel;

    /// <summary>The tooltip of the Cancel tool.</summary>
    private readonly string _CancelTip;

    /// <summary>Runs the clear itself.</summary>
    private readonly Func<Task> _Clear;

    /// <summary>Tells the page to render again.</summary>
    private readonly Action _Changed;

    /// <summary>Why the clear tool is disabled while there is nothing to clear.</summary>
    private readonly string _EmptyReason;

    /// <summary>The state of a disabled clear tool: the empty reason, not pressed; built once.</summary>
    private readonly Func<ToolState> _EmptyState;

    /// <summary>The run of the clear tool; built once, so a render allocates no delegate for it.</summary>
    private readonly Func<Task> _RunClear;

    /// <summary>The run of the Cancel tool; built once.</summary>
    private readonly Func<Task> _RunCancel;

    /// <summary>Creates a disarmed clear.</summary>
    /// <param name="id">The clear tool's id (<c>data-tool</c>), unique in its row; the Cancel tool gets
    /// <c>{id}-cancel</c>.</param>
    /// <param name="label">The clear tool's label (its accessible name), in the window language.</param>
    /// <param name="idleTip">The idle tooltip for the number of things to clear, at least 1.</param>
    /// <param name="armedTip">The armed tooltip for the number of things to clear, at least 1.</param>
    /// <param name="cancelLabel">The Cancel tool's label.</param>
    /// <param name="cancelTip">The Cancel tool's tooltip.</param>
    /// <param name="emptyReason">Why the clear tool is disabled while there is nothing to clear.</param>
    /// <param name="clear">Runs the clear at the second press.</param>
    /// <param name="changed">Renders the page again after a press changed the state.</param>
    /// <exception cref="ArgumentNullException"><paramref name="idleTip"/>, <paramref name="armedTip"/>,
    /// <paramref name="clear"/>, or
    /// <paramref name="changed"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/>, <paramref name="label"/>,
    /// <paramref name="cancelLabel"/>,
    /// <paramref name="cancelTip"/>, or <paramref name="emptyReason"/> is null, empty, or white space.</exception>
    /// <remarks>The checks refuse programming errors of the declaring page: a clear is declared in code, never read
    /// from input.
    /// The tooltip functions are called on each render with the count of that render.</remarks>
    public ArmedClear(string id, string label, Func<long, string> idleTip, Func<long, string> armedTip,
        string cancelLabel,
        string cancelTip, string emptyReason, Func<Task> clear, Action changed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(idleTip);
        ArgumentNullException.ThrowIfNull(armedTip);
        ArgumentException.ThrowIfNullOrWhiteSpace(cancelLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(cancelTip);
        ArgumentException.ThrowIfNullOrWhiteSpace(emptyReason);
        ArgumentNullException.ThrowIfNull(clear);
        ArgumentNullException.ThrowIfNull(changed);
        _Id = id;
        _Label = label;
        _IdleTip = idleTip;
        _ArmedTip = armedTip;
        _CancelLabel = cancelLabel;
        _CancelTip = cancelTip;
        _Clear = clear;
        _Changed = changed;
        _EmptyReason = emptyReason;
        _EmptyState = () => new ToolState(false, emptyReason, false);
        _RunClear = _PressAsync;
        _RunCancel = _CancelAsync;
    }

    /// <summary>Whether the first press armed the clear and the next press of the clear tool clears.</summary>
    public bool Armed { get; private set; }

    #endregion

    #region Tools of a render

    /// <summary>The tools of this render: the clear tool, and while armed the Cancel tool after it.</summary>
    /// <param name="count">The number of things the clear would remove now, 0 or more.</param>
    /// <returns>One tool, or two while armed. With a count of 0 the clear tool is disabled with the empty reason and
    /// the clear is
    /// disarmed (there is nothing left to confirm).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative (a caller bug).</exception>
    /// <remarks>Side effect: a count of 0 disarms. Cost: one or two tools and a list per call; called once per
    /// render.</remarks>
    public IReadOnlyList<Tool> Tools(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        // Nothing to clear: an armed state would confirm nothing, so it ends here, and the tool says why it does not
        // run.
        if (count == 0)
        {
            Armed = false;
            return [new Tool(_Id, _Label, Icons.Remove, _EmptyReason, _RunClear, state: _EmptyState,
                destructive: true)];
        }

        if (!Armed)
        {
            return [new Tool(_Id, _Label, Icons.Remove, _IdleTip(count), _RunClear, state: _IdleState,
                destructive: true)];
        }

        return
        [
            new Tool(_Id, _Label, Icons.Remove, _ArmedTip(count), _RunClear, state: _ArmedState, destructive: true),
            new Tool(_Id + "-cancel", _CancelLabel, Icons.Close, _CancelTip, _RunCancel),
        ];
    }

    /// <summary>Ends the armed state without clearing (the page leaves, or the page wants the idle tool
    /// back).</summary>
    public void Disarm() => Armed = false;

    #endregion

    #region Presses

    /// <summary>The press of the clear tool: idle, it arms; armed, it disarms and clears.</summary>
    /// <returns>A task that ends after the clear (armed) or at once (idle).</returns>
    /// <remarks>Invariant: the state is disarmed before the clear runs and the page renders again even when the clear
    /// throws, so a
    /// failure leaves the idle tool, never an armed one; the exception goes on to the tool row, which reports
    /// it.</remarks>
    private async Task _PressAsync()
    {
        if (!Armed)
        {
            Armed = true;
            _Changed();
            return;
        }

        Armed = false;
        try
        {
            await _Clear().ConfigureAwait(true);
        }
        finally
        {
            _Changed();
        }
    }

    /// <summary>The press of the Cancel tool: disarms and renders again.</summary>
    /// <returns>A completed task.</returns>
    private Task _CancelAsync()
    {
        Armed = false;
        _Changed();
        return Task.CompletedTask;
    }

    #endregion
}
