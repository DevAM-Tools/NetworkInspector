// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The query of a deep link (<c>/counter?instance=2</c>) ↔ the parameters JSON of a page
/// (<c>{"instance":2}</c>).</summary>
/// <remarks>Thread-safe: the property lists are built once per type and cached in a concurrent dictionary, so a
/// navigation does no
/// reflection after the first. The query is untrusted browser input: every key must name a public property of the
/// page's
/// parameters type, and every value must parse as that property's type; the JSON then still passes the strict reading
/// of
/// <c>ui.navigate</c>.</remarks>
internal static class PageQuery
{
    /// <summary>
    /// The longest query a deep link may carry; longer ones are refused. PRESENT: a deep link is a short address a
    /// person shares,
    /// and the parameter types of pages hold a few scalar properties; Kestrel bounds the request line before this, and
    /// the strict
    /// reading of <c>ui.navigate</c> checks every value. Not a limit: no host or data makes a longer link useful.
    /// </summary>
    private const int _MaxQuery = 2048;

    /// <summary>The property kinds by camel-case JSON name, per parameters type.</summary>
    private static readonly ConcurrentDictionary<Type, FrozenDictionary<string, Type>> _Properties = new();

    /// <summary>Maps a query to the parameters JSON of a page.</summary>
    /// <param name="pageId">The page id (for the problem sentence).</param>
    /// <param name="parametersType">The page's parameters type, or null for a page without parameters.</param>
    /// <param name="query">The query with or without the leading <c>?</c>; empty means none.</param>
    /// <param name="json">The JSON object, or null when the query is empty.</param>
    /// <param name="problem"><c>Page {id}: query parameter {key} is not valid.</c></param>
    /// <returns><see langword="false"/> when a key is unknown or a value does not parse.</returns>
    internal static bool TryToJson(string pageId, Type? parametersType, string? query, out string? json, [NotNullWhen(
        false)] out string? problem)
    {
        json = null;
        problem = null;
        string text = (query ?? string.Empty).TrimStart('?');
        if (text.Length == 0)
        {
            return true;
        }

        if (text.Length > _MaxQuery || parametersType is null)
        {
            problem = Invariant($"Page {pageId}: query parameter {WebMessages.Clip(text)} is not valid.");
            return false;
        }

        FrozenDictionary<string, Type> properties = _Properties.GetOrAdd(parametersType, _Read);
        JsonObject result = [];
        foreach (string pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            string key = Uri.UnescapeDataString(equals < 0 ? pair : pair[..equals]);
            string value = equals < 0
                ? string.Empty
                : Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
            if (!properties.TryGetValue(key, out Type? type) || result.ContainsKey(key) || _ToNode(type,
                value) is not { } node)
            {
                problem = Invariant($"Page {pageId}: query parameter {WebMessages.Clip(key)} is not valid.");
                return false;
            }

            result[key] = node;
        }

        json = result.ToJsonString();
        return true;
    }

    /// <summary>Writes the query of a parameters JSON: <c>?instance=2</c>; empty for null or an empty object.</summary>
    /// <param name="parametersJson">The JSON object, or null.</param>
    /// <returns>The query with its <c>?</c>, or empty.</returns>
    internal static string ToQuery(string? parametersJson)
    {
        if (string.IsNullOrEmpty(parametersJson))
        {
            return string.Empty;
        }

        using JsonDocument document = JsonDocument.Parse(parametersJson);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        StringBuilder query = new();
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            string? value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null,
            };
            if (value is null)
            {
                continue;
            }

            _ = query.Append(query.Length == 0
                ? '?'
                : '&').Append(Uri.EscapeDataString(property.Name)).Append('=').Append(Uri.EscapeDataString(value));
        }

        return query.ToString();
    }

    /// <summary>The JSON value of one query value for a property type, or null when it does not parse.</summary>
    /// <param name="type">The property type (nullable unwrapped).</param>
    /// <param name="value">The text.</param>
    /// <returns>The node, or null.</returns>
    private static JsonValue? _ToNode(Type type, string value)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        if (type == typeof(int))
        {
            return int.TryParse(value, NumberStyles.AllowLeadingSign, invariant, out int number)
                ? JsonValue.Create(number)
                : null;
        }

        if (type == typeof(long))
        {
            return long.TryParse(value, NumberStyles.AllowLeadingSign, invariant, out long number)
                ? JsonValue.Create(number)
                : null;
        }

        if (type == typeof(double))
        {
            return double.TryParse(value, NumberStyles.Float, invariant, out double number) && double.IsFinite(number)
                ? JsonValue.Create(number)
                : null;
        }

        if (type == typeof(bool))
        {
            return value switch
            {
                "true" => JsonValue.Create(true),
                "false" => JsonValue.Create(false),
                _ => null,
            };
        }

        if (type == typeof(string) || type.IsEnum)
        {
            return JsonValue.Create(value);
        }

        return null;
    }

    /// <summary>Reads the public properties of a parameters type by their camel-case JSON name.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The property types, nullable unwrapped.</returns>
    private static FrozenDictionary<string, Type> _Read(Type type) => type.GetProperties(BindingFlags.Public
        | BindingFlags.Instance)
        .Where(static property => property.CanRead && property.GetIndexParameters().Length == 0)
        .ToFrozenDictionary(static property => JsonNamingPolicy.CamelCase.ConvertName(property.Name),
            static property => Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType,
                StringComparer.Ordinal);
}
