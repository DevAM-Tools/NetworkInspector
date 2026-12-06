// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>widget.create</c>.</summary>
/// <param name="Type">The widget type.</param>
/// <param name="State">The state, or null for the type's default.</param>
/// <param name="Position">The column index, or null for the end.</param>
public sealed record WidgetCreateParameters(string Type, JsonElement? State = null, int? Position = null);

/// <summary>The answer of <c>widget.create</c>.</summary>
/// <param name="Widget">The new id; ids are never reused.</param>
public sealed record WidgetCreated(long Widget);

/// <summary>Parameters of <c>widget.setState</c>.</summary>
/// <param name="Widget">The widget.</param>
/// <param name="State">The new state.</param>
public sealed record WidgetStateParameters(long Widget, JsonElement State);

/// <summary>Parameters of <c>widget.setColor</c>.</summary>
/// <param name="Widget">The widget id.</param>
/// <param name="Color">1 to <see cref="DataPalette.Count"/>, or null for none.</param>
public sealed record WidgetColorParameters(long Widget, int? Color);

/// <summary>Parameters of <c>widget.setStatus</c>.</summary>
/// <param name="Widget">The widget id.</param>
/// <param name="State">One of <see cref="WidgetStatusItem.States"/>: <c>none</c>, <c>idle</c>, <c>busy</c>,
/// <c>live</c>, <c>ok</c>,
/// <c>warning</c>, <c>error</c>.</param>
/// <param name="Parts">The text parts in order, each with an optional tooltip, or null for none.</param>
public sealed record WidgetStatusParameters(long Widget, string State, IReadOnlyList<WidgetStatusPartItem>? Parts =
    null);

/// <summary>The commands of one widget: create, set its state, set its color, set its status line, close.</summary>
public static class WidgetCommands
{
    /// <summary>Longest type id.</summary>
    private const int _MaxText = 256;

    /// <summary><c>widget.create</c>: adds a widget of a registered type.</summary>
    public static CommandDefinition<WidgetCreateParameters, WidgetCreated> Create { get; } = new("widget.create",
        "Adds a widget of a registered type with its typed state; bounded by ui.widgets.", CommandKind.Change,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Type, _MaxText, "type"));

    /// <summary><c>widget.setState</c>: replaces the state of a widget.</summary>
    public static CommandDefinition<WidgetStateParameters, Done> SetState { get; } = new("widget.setState",
        "Replaces the typed state of a widget.", CommandKind.Change, validate: static parameters => DashboardCommands.CheckWidget(parameters.Widget));

    /// <summary><c>widget.setColor</c>: sets the palette color of a widget, stored with the layout.</summary>
    /// <remarks>Security: the color is a bounded integer; no text of the caller reaches the page's CSS (the frame
    /// builds its class
    /// from the checked number).
    /// Sync: <see cref="DashboardColumn.Color"/> (the range), <see cref="DataPalette.Count"/> (the 10 in the
    /// description).</remarks>
    public static CommandDefinition<WidgetColorParameters, Done> SetColor { get; } = new("widget.setColor",
        "Sets the palette color of a widget, 1 to 10, or null for none; the color marks the top edge of its header.", CommandKind.Change,
        validate: static parameters => DashboardCommands.CheckWidget(parameters.Widget) ?? _CheckColor(parameters
            .Color));

    /// <summary><c>widget.setStatus</c>: sets the status line of a widget for every window, as the application does by
    /// widget id;
    /// refused for a widget that does not exist and for a type without a status line.</summary>
    /// <remarks>Security: the texts are shown as text only, one line with an ellipsis; their length and count are
    /// bounded by the
    /// display and by <c>agent.requestSize</c>, not by a limit of their own (the line never grows the frame).</remarks>
    public static CommandDefinition<WidgetStatusParameters, Done> SetStatus { get; } = new("widget.setStatus",
        "Sets the status line of a widget: a state (none, idle, busy, live, ok, warning, error) and text parts with optional tooltips.",
        CommandKind.Change, validate: static parameters => DashboardCommands.CheckWidget(parameters.Widget)
            ?? _CheckStatus(parameters));

    /// <summary><c>widget.close</c>: removes a widget; its id is never given again.</summary>
    public static CommandDefinition<WidgetIdParameters, Done> Close { get; } = new("widget.close",
        "Removes a widget from the dashboard; a dry run only checks it.", CommandKind.Destructive, supportsDryRun: true,
        validate: static parameters => DashboardCommands.CheckWidget(parameters.Widget));

    /// <summary>The refusal of an unknown state word; a part without text never gets here (the strict reader refuses
    /// it).</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns><c>InvalidParameters</c> naming <c>state</c>, or null.</returns>
    private static CommandError? _CheckStatus(WidgetStatusParameters parameters) =>
        WidgetStatusItem.States.Contains(parameters.State ?? string.Empty, StringComparer.Ordinal)
            ? null
            : new CommandError(
                CommandErrorCode.InvalidParameters,
                Invariant(
                    $"The state '{StrictParameters.Clip(parameters.State ?? string.Empty)}' "
                    + $"is none of {string.Join(", ", WidgetStatusItem.States)}."),
                "state");

    /// <summary>The refusal of a color outside the palette.</summary>
    /// <param name="color">The color.</param>
    /// <returns><c>InvalidParameters</c> naming <c>color</c>, or null for 1 to <see cref="DataPalette.Count"/> and
    /// null.</returns>
    private static CommandError? _CheckColor(int? color) => DataPalette.IsColor(color)
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters,
            Invariant($"The color {color} is not in the palette; use 1 to {DataPalette.Count}, or null for none."), "color");
}
