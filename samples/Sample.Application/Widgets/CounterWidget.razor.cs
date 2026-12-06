// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Widgets;

/// <summary>The counter widget: its name, its value, a plus button, and header tools that rename it (in a widget popup
/// over this
/// widget only) and reset it; every change is one <c>widget.setState</c>, so every window shows the new
/// state.</summary>
public partial class CounterWidget : IDisposable
{
    /// <summary>The sample texts.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The shown name: the person's, else the type's title in the window's language.</summary>
    private string _Name => State.Name
        ?? _T.Current.CounterTitle;

    /// <summary>The renders of this body so far: the UI tests read it (<c>data-renders</c>) to prove that a status set
    /// never renders
    /// the body. Not thread-safe: the render runs on the component's dispatcher.</summary>
    private long _Renders;

    /// <summary>Counts one render of the body.</summary>
    /// <returns>The renders so far, this one included, as invariant text.</returns>
    private string _CountRender() => (++_Renders).ToString(CultureInfo.InvariantCulture);

    /// <summary>The value and language the status line was last set for, or null before the first set.</summary>
    private (long Value, string? Language)? _StatusOf;

    /// <summary>Sets the status line from the state, <c>idle</c> and the value as counts, when the value or the
    /// language changed: a
    /// render for another reason (the frame's popover, a tool) leaves a line the counting service set by widget id as
    /// it is.</summary>
    protected override void OnParametersSet()
    {
        (long, string?) now = (_ShownValue, _View?.Language);
        if (_StatusOf != now)
        {
            _StatusOf = now;
            SetStatus(new WidgetStatus(StatusState.Idle, [new WidgetStatusPart(_T.Current.WidgetCounts(_ShownValue))]));
        }
    }

    /// <summary>The header tools, built per render in the window language: Rename, and Reset. A widget of a counter
    /// instance takes its
    /// Reset from the action <c>sample.counter.reset</c> (label, icon, tooltip, and state), the same action as the app
    /// menu entry
    /// <c>Reset counter 1</c>, so the two never drift apart; a widget with a value of its own resets that value,
    /// disabled at 0 with its
    /// reason.
    /// Sync: the UI tests (data-tool=counter-widget-rename, counter-widget-reset, sample.counter.reset; tooltips and
    /// reason).
    /// </summary>
    protected override IReadOnlyList<Tool> Tools => Subject is { } subject
        ?
        [
            new("counter-widget-rename", _T.Current.Rename, Icons.Hash, _T.Current.RenameCounterTip, _RenameAsync),
            Tool.ForAction(SampleCommands.CounterReset.Name, subject),
        ]
        :
        [
            new("counter-widget-rename", _T.Current.Rename, Icons.Hash, _T.Current.RenameCounterTip, _RenameAsync),
            new("counter-widget-reset", _T.Current.ResetToZero, Icons.Rotate, _T.Current.ResetThisCounterTip, _ResetAsync,
                state: _ResetState),
        ];

    /// <summary>The counter instance the widget stands for (<c>counter:{n}</c>), or null for a widget with a value of
    /// its own: the frame's
    /// header then opens the subject's context menu with the counter's actions.</summary>
    protected override Subject? Subject => State.Counter is { } counter
        ? new Subject(SampleInstances.Kind, counter)
        : null;

    /// <summary>The sample counter, which a widget of a counter instance shows.</summary>
    [Inject]
    private SampleCounter _Counter { get; set; } = null!;

    /// <summary>The composition: a widget of a counter instance adds through <c>sample.counter.add</c>.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The shown value: the sample counter for a widget of a counter instance, else the widget's own
    /// value.</summary>
    private long _ShownValue => State.Counter is null
        ? State.Value
        : _Counter.Read();

    /// <summary>Follows the sample counter (a widget of a counter instance shows it).</summary>
    protected override void OnInitialized() => _Counter.Changed += _OnCounterChanged;

    /// <summary>Renders a widget of a counter instance again after the sample counter changed.</summary>
    /// <param name="sender">The counter.</param>
    /// <param name="args">Nothing.</param>
    private void _OnCounterChanged(object? sender, EventArgs args)
    {
        if (State.Counter is not null)
        {
            _ = InvokeAsync(StateHasChanged);
        }
    }

    /// <summary>Stops following the sample counter.</summary>
    public void Dispose()
    {
        _Counter.Changed -= _OnCounterChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>The state of Reset: disabled at 0 with its reason.</summary>
    /// <returns>The state.</returns>
    private ToolState _ResetState() => State.Value == 0
        ? new ToolState(false, _T.Current.AlreadyZero)
        : new ToolState();

    /// <summary>Adds one: to the sample counter through <c>sample.counter.add</c> (origin Ui) for a widget of a counter
    /// instance, else to the
    /// widget's own value.</summary>
    /// <returns>A task.</returns>
    private async Task _AddAsync()
    {
        if (State.Counter is null)
        {
            await SetStateAsync(State with { Value = State.Value + 1 }).ConfigureAwait(true);
            return;
        }

        _ = await _Composition.Commands.RunAsync(SampleCommands.CounterAdd, new(1), CommandOrigin.Ui, new(),
            CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Sets the value to 0.</summary>
    /// <returns>A task.</returns>
    private Task _ResetAsync() => SetStateAsync(State with { Value = 0 });

    /// <summary>Asks for a new name in the rename widget popup and stores it on Rename; Cancel, Escape, a close, or a
    /// refused open
    /// change nothing.</summary>
    /// <returns>A task.</returns>
    /// <remarks>The wait is not tied to this rendering: a detach disposes it while the popup moves to the widget's
    /// window, and the
    /// answer given there must still arrive. The popup bounds the wait: the answer, the widget's close, or the shutdown
    /// ends it.</remarks>
    private async Task _RenameAsync()
    {
        PopupOutcome<RenameResult> outcome = await OpenPopupAsync(SampleWidgets.Rename, new RenameParameters(_Name),
            CancellationToken.None)
            .ConfigureAwait(true);
        if (outcome is { Answered: true, Button: "Rename", Value: { } value })
        {
            // The state this rendering saw last: the popup covered the body, so the person could not count meanwhile (a
            // rendering a
            // detach disposed keeps the state of that moment).
            await SetStateAsync(State with { Name = value.Name }).ConfigureAwait(true);
        }
    }
}
