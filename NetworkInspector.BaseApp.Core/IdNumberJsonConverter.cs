// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>Writes an id record struct of the base JSON (<see cref="PopupId"/>, <see cref="WidgetId"/>) as its plain
/// number
/// (<c>"id":7</c>) and reads it back from a number only.</summary>
/// <typeparam name="TId">The id type.</typeparam>
/// <param name="create">Builds the id from its number.</param>
/// <param name="number">Reads the number of an id.</param>
/// <remarks>Why: without it a record struct is written as an object (<c>"id":{"value":7}</c>), while every command
/// parameter
/// (<c>ui.popup.answer</c> <c>{"id":7}</c>, <c>widget.close</c> <c>{"widget":1}</c>) and the agent document use the
/// number, so an
/// agent could not pass back what <c>ui.state</c> lists. Reading takes the number form only: neither id is stored in an
/// older form
/// (popups are never stored, and the UI state file writes the widget number itself). Perf: no allocation per value.
/// Stateless;
/// thread-safe. Related: <see cref="BaseJson.Options"/> (the one setup that adds it).</remarks>
internal sealed class IdNumberJsonConverter<TId>(Func<long, TId> create, Func<TId, long> number) : JsonConverter<TId>
    where TId : struct
{
    /// <inheritdoc/>
    /// <exception cref="JsonException">The value is not a JSON number that fits a 64-bit integer.</exception>
    public override TId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out long value))
        {
            throw new JsonException(Invariant($"A {typeof(TId).Name} is a whole number."));
        }

        return create(value);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(number(value));
    }
}
