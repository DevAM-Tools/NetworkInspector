// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Turns <c>--param name=value</c> texts into the JSON parameters of a command, by the types of its parameter
/// schema.</summary>
/// <remarks>
/// <c>integer</c> and <c>number</c> are written raw when the text is a valid JSON number, else as a string, so the
/// pipeline names
/// the parameter (<c>amount=x</c> → <c>"x"</c> → InvalidParameters naming amount); <c>boolean</c> raw for
/// <c>true</c>/<c>false</c>,
/// else a string; <c>array</c> from the text split at commas (each item by the item type, same rule); <c>object</c> raw
/// when the
/// text parses as JSON, else a string; an unknown name or no type → a string (the strict reader refuses unknown names).
/// Security: the value texts are untrusted; they are written through Utf8JsonWriter, so no text can change the shape
/// around it.
/// Stateless; thread-safe.
/// </remarks>
internal static class ParameterText
{
    /// <summary>Writes the parameters object.</summary>
    /// <param name="parametersSchemaJson">The descriptor's parameter schema.</param>
    /// <param name="parameters">The --param pairs in order.</param>
    /// <returns>The UTF-8 JSON object.</returns>
    public static byte[] Write(string parametersSchemaJson, IReadOnlyList<KeyValuePair<string, string>> parameters)
    {
        ArgumentNullException.ThrowIfNull(parametersSchemaJson);
        ArgumentNullException.ThrowIfNull(parameters);
        using JsonDocument schema = JsonDocument.Parse(parametersSchemaJson);
        JsonElement properties = schema.RootElement.ValueKind == JsonValueKind.Object && schema.RootElement
            .TryGetProperty("properties", out JsonElement found)
            ? found
            : default;
        ArrayBufferWriter<byte> buffer = new(256);
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            foreach ((string name, string text) in parameters)
            {
                writer.WritePropertyName(name);
                JsonElement property = properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(name,
                    out JsonElement member)
                    ? member
                    : default;
                _WriteValue(writer, property, text);
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Writes one value by the type of its schema.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="schema">The property schema, or default.</param>
    /// <param name="text">The text.</param>
    private static void _WriteValue(Utf8JsonWriter writer, JsonElement schema, string text)
    {
        switch (_TypeOf(schema))
        {
            case "integer" or "number" when _IsNumber(text):
                writer.WriteRawValue(text);
                break;
            case "boolean" when text is "true" or "false":
                writer.WriteBooleanValue(text == "true");
                break;
            case "array":
            {
                JsonElement items = schema.TryGetProperty("items", out JsonElement itemSchema) ? itemSchema : default;
                writer.WriteStartArray();
                foreach (string item in text.Split(',', StringSplitOptions.TrimEntries))
                {
                    _WriteValue(writer, items, item);
                }

                writer.WriteEndArray();
                break;
            }

            case "object" when _IsJsonObject(text):
                writer.WriteRawValue(text);
                break;
            default:
                writer.WriteStringValue(text);
                break;
        }
    }

    /// <summary>The first non-null type of a schema: <c>"type":"integer"</c> or
    /// <c>"type":["integer","null"]</c>.</summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The type word, or null.</returns>
    private static string? _TypeOf(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("type", out JsonElement type))
        {
            return null;
        }

        if (type.ValueKind == JsonValueKind.String)
        {
            return type.GetString();
        }

        return type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Select(static item => item.GetString()).FirstOrDefault(static item =>
                item is not null and not "null")
            : null;
    }

    /// <summary>Whether a text is one JSON number.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for a number.</returns>
    private static bool _IsNumber(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        Utf8JsonReader reader = new(bytes);
        try
        {
            return reader.Read() && reader.TokenType == JsonTokenType.Number && !reader.Read();
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Whether a text parses as one JSON object.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for an object.</returns>
    private static bool _IsJsonObject(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
