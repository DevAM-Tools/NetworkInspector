// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>Parameters of the sample page <c>counter</c>.</summary>
/// <param name="Instance">The counter instance.</param>
public sealed record CounterPageParameters(int Instance = 1);

/// <summary>Parameters of the popup <c>sample.rename</c>.</summary>
/// <param name="Name">The current name.</param>
public sealed record RenameParameters(string Name);

/// <summary>The answer of the popup <c>sample.rename</c>.</summary>
/// <param name="Name">The new name.</param>
public sealed record RenameResult(string Name);

/// <summary>The state of the widget <c>sample.counter</c>.</summary>
/// <param name="Value">The shown value.</param>
public sealed record CounterWidgetState(long Value = 0);

/// <summary>The state of the widget <c>sample.clock</c>.</summary>
/// <param name="Zone">The time zone.</param>
public sealed record ClockWidgetState(string Zone = "UTC");

/// <summary>The state of the widget <c>testplugins.gauge</c>.</summary>
/// <param name="Needle">The needle position.</param>
public sealed record GaugeWidgetState(int Needle = 0);

/// <summary>A part an application adds to the UI state.</summary>
/// <param name="Filter">A filter text.</param>
public sealed record SampleFilterPart(string Filter);

/// <summary>
/// The UI a sample application declares: the page <c>counter</c> (typed parameters, availability that a test switches),
/// the popup
/// <c>sample.rename</c>, the widget types <c>sample.counter</c> and <c>sample.clock</c> (and optionally
/// <c>testplugins.gauge</c>),
/// and the part <c>sample.filter</c>. One instance per test: the availability switch is per instance.
/// </summary>
internal sealed class SampleUi
{
    /// <summary>The owner of the sample declarations.</summary>
    internal const string Owner = "Sample Application";

    /// <summary>The popup type.</summary>
    internal static PopupType<RenameParameters, RenameResult> Rename { get; } = new("sample.rename", LocalText.Fixed("Rename"), Owner, ["OK",
        "Cancel"],
        checkAnswer: static result => result.Name.Length == 0
            ? new CommandError(CommandErrorCode.InvalidParameters, "The name must not be empty.", "name")
            : null);

    /// <summary>The counter widget type: persistent, state version 2, as the sample's; versions 1 and 2 share the shape
    /// <c>{"value":n}</c>, so its restore step reads both strictly and refuses anything else.</summary>
    internal static PersistentWidgetType<CounterWidgetState> Counter { get; } = new("sample.counter", LocalText.Fixed("Counter"), 10,
        new CounterWidgetState(), Owner, stateVersion: 2)
    {
        Restore = static stored => _TryReadCounter(stored.Json, out CounterWidgetState? state)
            ? WidgetRestore.Ok(state)
            : WidgetRestore.Refused<CounterWidgetState>("not a counter state"),
    };

    /// <summary>The clock widget type: plain, so its state lives only while the application runs.</summary>
    internal static WidgetType<ClockWidgetState> Clock { get; } = new("sample.clock", LocalText.Fixed("Clock"), 8,
        new ClockWidgetState(), Owner);

    /// <summary>The gauge widget type (of a test plugin that may be missing): persistent, state version 1.</summary>
    internal static PersistentWidgetType<GaugeWidgetState> Gauge { get; } = new("testplugins.gauge", LocalText.Fixed("Gauge"), 6,
        new GaugeWidgetState(), Owner,
        stateVersion: 1);

    /// <summary>Reads a stored counter state strictly.</summary>
    /// <param name="json">The stored state (untrusted).</param>
    /// <param name="state">The state when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the text is a counter state.</returns>
    private static bool _TryReadCounter(string json, [System.Diagnostics.CodeAnalysis.NotNullWhen(
        true)] out CounterWidgetState? state)
    {
        try
        {
            state = JsonSerializer.Deserialize<CounterWidgetState>(json, BaseJson.Options);
        }
        catch (JsonException)
        {
            state = null;
        }

        return state is not null;
    }

    /// <summary>Whether the counter page is enabled.</summary>
    internal bool CounterEnabled { get; set; } = true;

    /// <summary>The part the sample adds, after <see cref="Declare"/>.</summary>
    internal UiStatePart<SampleFilterPart>? Filter { get; private set; }

    /// <summary>Declares the sample UI.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="withGauge">Whether the gauge type is registered.</param>
    internal void Declare(CoreBuilder builder, bool withGauge = false)
    {
        PageDeclaration counter = new("counter", LocalText.Fixed("Counter"), "hash", MenuPlace.Application, 0, false,
            typeof(CounterPageParameters), Owner,
            Availability: () => CounterEnabled
                ? new PageAvailability(true, null)
                : new PageAvailability(false, LocalText.Fixed("Counter stopped")));
        _Ok(builder.Pages.TryAdd(counter, out string? problem), problem);
        _Ok(builder.Popups.TryAdd(Rename, out problem), problem);
        _Ok(builder.Widgets.TryAdd(Counter, out problem), problem);
        _Ok(builder.Widgets.TryAdd(Clock, out problem), problem);
        if (withGauge)
        {
            _Ok(builder.Widgets.TryAdd(Gauge, out problem), problem);
        }

        Filter = builder.UiState.AddPart<SampleFilterPart>("sample.filter", new SampleFilterPart(string.Empty), Owner);
    }

    /// <summary>Throws the problem of a refused declaration.</summary>
    /// <param name="ok">Whether it was accepted.</param>
    /// <param name="problem">The problem.</param>
    private static void _Ok(bool ok, string? problem)
    {
        if (!ok)
        {
            throw new InvalidOperationException(problem);
        }
    }

    /// <summary>Composes the core with the sample UI.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="mode">How the run starts.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <param name="withGauge">Whether the gauge type is registered.</param>
    /// <param name="configure">More configuration.</param>
    /// <returns>The composition.</returns>
    internal ValueTask<CoreComposition> BuildAsync(string folder, StartMode mode = StartMode.NoUi,
        IReadOnlyList<RunOverride>? overrides = null,
        bool withGauge = false, Action<CoreBuilder>? configure = null) =>
        TestComposition.BuildAsync(folder, builder =>
        {
            Declare(builder, withGauge);
            configure?.Invoke(builder);
        }, overrides: overrides, mode: mode);

    /// <summary>Composes the core with the sample UI and accepts the licenses.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="mode">How the run starts.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <param name="withGauge">Whether the gauge type is registered.</param>
    /// <param name="configure">More configuration.</param>
    /// <returns>The composition.</returns>
    internal async Task<CoreComposition> OpenAsync(string folder, StartMode mode = StartMode.NoUi,
        IReadOnlyList<RunOverride>? overrides = null,
        bool withGauge = false, Action<CoreBuilder>? configure = null)
    {
        CoreComposition core = await BuildAsync(folder, mode, overrides, withGauge, configure);
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    /// <summary>Writes a UI state file into the settings folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="json">The content.</param>
    internal static void WriteState(string folder, string json) => File.WriteAllText(Path.Combine(folder, "ui-state.json"), json);

    /// <summary>The Warnings of the source <c>ui</c>.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The warnings.</returns>
    internal static MessageEntry[] UiWarnings(CoreComposition core) =>
        [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Warning && entry.Source == "ui")];
}
