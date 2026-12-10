// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Widgets;

/// <summary>The web half of one widget type: renders its view with a typed state and runs its creation route.</summary>
/// <remarks>Immutable; thread-safe.</remarks>
/// <param name="type">The core type.</param>
internal abstract class WidgetRegistration(WidgetType type)
{
    /// <summary>The core type: id, title, minimum width, owner.</summary>
    internal WidgetType Type { get; } = type;

    /// <summary>Renders the view of <paramref name="widget"/> with its stored state.</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="stateJson">The stored state; empty for the type's default state.</param>
    /// <returns>The fragment.</returns>
    internal abstract RenderFragment Render(WidgetId widget, string stateJson);

    /// <summary>The add control's route: the creation popup when the type has one, else the default state; then one
    /// <c>widget.create</c> with origin Ui.</summary>
    /// <param name="popups">The window's popups.</param>
    /// <param name="commands">The window's commands.</param>
    /// <param name="cancellationToken">Ends the wait for the popup (the page went away).</param>
    /// <returns>The command's answer, or null when the person cancelled the popup.</returns>
    internal abstract Task<JsonCommandAnswer?> CreateAsync(PopupLauncher popups, ShellCommands commands,
        CancellationToken cancellationToken);

    /// <summary>The parameters of <c>widget.create</c>, written with <see cref="Utf8JsonWriter"/> (never by
    /// concatenation).</summary>
    /// <param name="typeId">The type.</param>
    /// <param name="state">The state as JSON.</param>
    /// <returns>The JSON.</returns>
    internal static string CreateParameters(string typeId, JsonElement? state)
    {
        ArrayBufferWriter<byte> buffer = new(256);
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", typeId);
            if (state is { } value)
            {
                writer.WritePropertyName("state");
                value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}

/// <summary>The registration of a type with its view <typeparamref name="TComponent"/> and state
/// <typeparamref name="TState"/>.</summary>
/// <typeparam name="TComponent">The view.</typeparam>
/// <typeparam name="TState">The state.</typeparam>
/// <param name="type">The core type.</param>
internal sealed class WidgetRegistration<TComponent, TState>(WidgetType<TState> type) : WidgetRegistration(type)
    where TComponent : WidgetView<TState>
    where TState : class
{
    /// <summary>The typed core type.</summary>
    private readonly WidgetType<TState> _Type = type;

    /// <inheritdoc/>
    /// <exception cref="JsonException">A stored state that no longer fits <typeparamref name="TState"/>: the frame's
    /// boundary shows the
    /// failure panel (the core checked the state at create and restore, so this is a defect).</exception>
    /// <remarks>An empty state is the type's default state: a plain widget of a plugin whose kept states were not
    /// restored (the base's
    /// <c>dashboard.restoreKept</c> was refused) has none. Security: the state is read with the strict options of the
    /// pipeline (unknown, duplicate, or
    /// missing members refuse), never with lenient defaults, so a tampered layout file cannot smuggle values past the
    /// type. The read
    /// runs inside the frame's error boundary, so a refusal fails this widget only.</remarks>
    internal override RenderFragment Render(WidgetId widget, string stateJson) => builder =>
    {
        TState state = stateJson.Length == 0
            ? _Type.DefaultState
            : JsonSerializer.Deserialize<TState>(stateJson, BaseJson.Options)
                ?? throw new JsonException("The widget state is null.");
        builder.OpenComponent<TComponent>(0);
        builder.AddComponentParameter(1, nameof(WidgetView<TState>.Widget), widget);
        builder.AddComponentParameter(2, nameof(WidgetView<TState>.State), state);
        builder.CloseComponent();
    };

    /// <inheritdoc/>
    internal override async Task<JsonCommandAnswer?> CreateAsync(PopupLauncher popups, ShellCommands commands,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(popups);
        ArgumentNullException.ThrowIfNull(commands);
        TState state = _Type.DefaultState;
        if (_Type.CreationPopup is { } popup)
        {
            PopupOutcome<TState> outcome = await popups.OpenAsync(popup, _Type.DefaultState, cancellationToken)
                .ConfigureAwait(true);
            if (!outcome.Answered || outcome.Value is not { } answered)
            {
                return null;
            }

            state = answered;
        }

        JsonElement json = JsonSerializer.SerializeToElement(state, BaseJson.Options);
        return await commands.RunAsync(WidgetCommands.Create.Name, CreateParameters(_Type.Id, json),
            cancellationToken: cancellationToken).ConfigureAwait(true);
    }
}
