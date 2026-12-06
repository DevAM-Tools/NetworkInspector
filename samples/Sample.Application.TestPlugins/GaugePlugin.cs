// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>The state of the gauge widget.</summary>
/// <param name="Needle">The needle value.</param>
public sealed record GaugeWidgetState(int Needle);

/// <summary>The state of the hostile status widget.</summary>
/// <param name="Parts">0 for the two hostile parts (markup and 5,000 characters); otherwise that many parts
/// <c>part 1</c>, …</param>
public sealed record HostileStatusState(int Parts);

/// <summary>The empty state of the widget without a status line.</summary>
public sealed record NoStatusState;

/// <summary>A test plugin with widget types: the gauge (the dashboard keeps its columns while the plugin is missing; it
/// never sets a
/// status), a type that declares no status line, and a widget that sets hostile status parts.</summary>
[PluginEntry("testplugins.gauge", "Gauge Plugin", "A gauge widget, a widget without a status line, and a hostile status widget.")]
public sealed class GaugePlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        // The gauge is persistent (its column and state return after a restart, also after a run without the plugin);
        // the other two
        // are plain widgets whose state lives only while the application runs.
        builder.AddWidget<GaugeWidget, GaugeWidgetState>(new PersistentWidgetType<GaugeWidgetState>("testplugins.gauge", LocalText.Fixed(
            "Gauge"), 14,
            new GaugeWidgetState(42), builder.Plugin.UiName, stateVersion: 1));
        builder.AddWidget<NoStatusWidget, NoStatusState>(new WidgetType<NoStatusState>("testplugins.nostatus", LocalText.Fixed("No status line"), 14,
            new(), builder.Plugin.UiName, hasStatusLine: false));
        builder.AddWidget<HostileStatusWidget, HostileStatusState>(new WidgetType<HostileStatusState>("testplugins.hostileStatus",
            LocalText.Fixed("Hostile status"), 14, new HostileStatusState(0), builder.Plugin.UiName));
    }
}

/// <summary>The gauge widget: shows its needle value; it never sets a status, so its line stays empty.</summary>
public partial class GaugeWidget;

/// <summary>The widget of a type without a status line: its body takes the frame's whole height.</summary>
public partial class NoStatusWidget;

/// <summary>The widget that sets hostile status parts: markup as text and 5,000 characters, or many parts (its
/// state).</summary>
public partial class HostileStatusWidget
{
    /// <summary>The part count the line was last set for, or -1 before the first set.</summary>
    private int _SetFor = -1;

    /// <summary>Sets the status from the state when the part count changed.</summary>
    protected override void OnParametersSet()
    {
        if (_SetFor == State.Parts)
        {
            return;
        }

        _SetFor = State.Parts;
        WidgetStatusPart[] parts = State.Parts <= 0
            ? [new WidgetStatusPart("<img src=x onerror=alert(1)>"), new WidgetStatusPart(new string('x', 5_000))]
            : [.. Enumerable.Range(1, State.Parts).Select(static index => new WidgetStatusPart(Invariant($"part {index}")))];
        SetStatus(new WidgetStatus(StatusState.Warning, parts));
    }
}
