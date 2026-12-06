// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Widgets;

/// <summary>The state of a counter widget: its value, the name the person gave it, and the counter instance it shows,
/// if any.</summary>
/// <param name="Value">The value, 0 to 1,000,000,000 from the creation popup; plus counts on. Unused while
/// <paramref name="Counter"/> is
/// set: the widget then shows the sample counter.</param>
/// <param name="Name">The name from the rename widget popup (1 to 100 characters), or null for the type's title
/// (<c>Counter</c>).
/// Left out of the stored state while null, so a layout stored before the name existed restores unchanged.</param>
/// <param name="Counter">The counter instance the widget stands for (<c>1</c> for <c>counter:1</c>), or null for a
/// widget with a value of
/// its own. With a counter the widget shows the sample counter, its plus runs <c>sample.counter.add</c>, its header
/// declares the
/// subject <c>counter:{n}</c>, and its Reset tool is the action <c>sample.counter.reset</c>. Left out of the stored
/// state while null.</param>
public sealed record CounterWidgetState(long Value,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition
        .WhenWritingNull)]
    string? Name = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition
        .WhenWritingNull)]
    string? Counter = null)
{
    /// <summary>Reads a stored counter state strictly (the base's JSON rules: no unknown, duplicate, or missing
    /// member).</summary>
    /// <param name="json">The stored state; untrusted, because a person can edit the layout file.</param>
    /// <param name="state">The state when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="json"/> is a counter state.</returns>
    internal static bool TryRead(string json, [System.Diagnostics.CodeAnalysis.NotNullWhen(
        true)] out CounterWidgetState? state)
    {
        try
        {
            state = JsonSerializer.Deserialize<CounterWidgetState>(json, BaseJson.Options);
        }
        catch (JsonException)
        {
            // A refusal, not a fault: the restore step turns it into the counter's default state with one Warning.
            state = null;
        }

        return state is not null;
    }
}

/// <summary>The state of a clock widget: its zone.</summary>
/// <param name="Zone"><c>local</c> or <c>utc</c>.</param>
public sealed record ClockWidgetState(string Zone);

/// <summary>The sample's widget types, the creation popup and the rename widget popup of the counter, and the default
/// layout.</summary>
/// <remarks>Immutable; thread-safe.</remarks>
internal static class SampleWidgets
{
    /// <summary>The largest start value of a counter widget.</summary>
    internal const long MaxStart = 1_000_000_000;

    /// <summary>The longest name of a counter widget: a display rule (one header line), checked on every
    /// answer.</summary>
    internal const int MaxName = 100;

    /// <summary><c>sample.widgetRename</c>: the counter widget's rename widget popup (the view of
    /// <c>sample.rename</c>). It has no answer
    /// command: the widget that opened it stores the answer in its own state, so the Counter page's title stays as it
    /// is.</summary>
    internal static PopupType<RenameParameters, RenameResult> Rename { get; } = new("sample.widgetRename", LocalText.Of<SampleTexts>(
        static t => t.Rename),
        SampleOwner.Name, ["Rename"], checkAnswer: static result => result.Name.Length is < 1 or > MaxName
            ? new CommandError(CommandErrorCode.InvalidParameters, Invariant($"The name must be 1 to {MaxName} characters."), "name")
            : null);

    /// <summary><c>sample.counterStart</c>: asks for the start value of a new counter widget.</summary>
    internal static PopupType<CounterWidgetState, CounterWidgetState> CounterStart { get; } = new("sample.counterStart",
        LocalText.Of<SampleTexts>(static t => t.NewCounterWidget), SampleOwner.Name, ["OK"], checkAnswer: static state =>
            state.Value is < 0 or > MaxStart
            ? new CommandError(CommandErrorCode.InvalidParameters, Invariant($"The start value must be 0 to {MaxStart}."), "value")
            : null);

    /// <summary>Counter: a persistent widget, state <c>{"value":n}</c> in version 2; its creation popup asks for the
    /// start value. Its
    /// value returns after a restart. Version 1 (layouts stored before versions existed) has the same shape, so the
    /// restore step reads
    /// both strictly; it shows how a type converts an older version and refuses a state that is no counter
    /// state.</summary>
    internal static PersistentWidgetType<CounterWidgetState> Counter { get; } = new("sample.counter",
        LocalText.Of<SampleTexts>(static t => t.CounterTitle), 18, new CounterWidgetState(0), "Sample Application", stateVersion: 2,
            CounterStart)
    {
        Restore = static stored => stored.Version <= 2 && CounterWidgetState.TryRead(stored.Json,
            out CounterWidgetState? state)
            ? WidgetRestore.Ok(state)
            : WidgetRestore.Refused<CounterWidgetState>("not a counter state"),
    };

    /// <summary>Clock: a plain widget, state <c>{"zone":"local"|"utc"}</c> chosen while the application runs; a restart
    /// starts it with
    /// the default zone (the stored layout holds no clock state).</summary>
    internal static WidgetType<ClockWidgetState> Clock { get; } = new("sample.clock", LocalText.Of<SampleTexts>(static t => t
        .ClockTitle), 16,
        new ClockWidgetState("local"), "Sample Application");

    /// <summary>A, B, C, D of the dashboard cards: counter 0, local clock, counter 100, UTC clock.</summary>
    internal static DashboardLayout DefaultLayout { get; } = new([
        new DashboardColumn(new WidgetId(1), "sample.counter", 1.2, WidgetPlacement.Docked, """{"value":0}"""),
        new DashboardColumn(new WidgetId(2), "sample.clock", 1.0, WidgetPlacement.Docked, """{"zone":"local"}"""),
        new DashboardColumn(new WidgetId(3), "sample.counter", 1.2, WidgetPlacement.Docked, """{"value":100}"""),
        new DashboardColumn(new WidgetId(4), "sample.clock", 1.0, WidgetPlacement.Docked, """{"zone":"utc"}"""),
    ]);

    /// <summary>Registers the widgets, the popups, the default layout, and the dashboard page.</summary>
    /// <param name="builder">The builder.</param>
    internal static void Configure(BaseApplicationBuilder builder)
    {
        builder.Popups.Add<CounterStartPopup, CounterWidgetState, CounterWidgetState>(CounterStart);
        builder.Popups.Add<RenamePopup, RenameParameters, RenameResult>(Rename);
        builder.Widgets.Add<CounterWidget, CounterWidgetState>(Counter);
        builder.Widgets.Add<ClockWidget, ClockWidgetState>(Clock);
        builder.Widgets.DefaultLayout = DefaultLayout;

        // The counting service that sets a counter widget's status line by its id (sample.widget.count).
        SampleWidgetCounting.Configure(builder);

        // Sync: DemoPage._Dashboard (the Demo page's Popups section opens this page).
        builder.Widgets.DashboardPageId = "dashboard";
    }
}
