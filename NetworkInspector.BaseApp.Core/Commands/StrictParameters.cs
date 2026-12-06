// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>
/// What the strict reader knows about one parameters type: its type info, its JSON member names in declaration order,
/// the
/// required ones, a kind word per member, and the secret members. Built once per type at registration; immutable;
/// thread-safe.
/// </summary>
internal class ParameterShape
{
    /// <summary>Builds the shape of <paramref name="typeInfo"/>.</summary>
    /// <param name="typeInfo">The type info from <see cref="BaseJson.Options"/>.</param>
    private protected ParameterShape(JsonTypeInfo typeInfo)
    {
        TypeInfo = typeInfo;
        List<string> names = [];
        Dictionary<string, string> kinds = new(StringComparer.Ordinal);
        HashSet<string> required = new(StringComparer.Ordinal);
        HashSet<string> secrets = new(StringComparer.Ordinal);
        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            names.Add(property.Name);
            kinds[property.Name] = ChoiceWord(property.PropertyType) ?? KindWord(property.PropertyType);
            // A constructor parameter without a default value is required, though the property itself does not say so.
            if (property.IsRequired || property.AssociatedParameter is { HasDefaultValue: false })
            {
                _ = required.Add(property.Name);
            }

            if (BaseJson.IsSecret(property))
            {
                _ = secrets.Add(property.Name);
            }
        }

        Names = [.. names];
        Kinds = kinds.ToFrozenDictionary(StringComparer.Ordinal);
        Required = required.ToFrozenSet(StringComparer.Ordinal);
        SecretNames = secrets.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>The type info from <see cref="BaseJson.Options"/>.</summary>
    internal JsonTypeInfo TypeInfo { get; }

    /// <summary>The JSON member names in declaration order.</summary>
    internal IReadOnlyList<string> Names { get; }

    /// <summary>The kind word of each member (<c>a whole number</c>, <c>text</c>, …); for an enum or a list of an enum
    /// the allowed
    /// values (<see cref="ChoiceWord"/>).</summary>
    internal FrozenDictionary<string, string> Kinds { get; }

    /// <summary>The members a call must pass.</summary>
    internal FrozenSet<string> Required { get; }

    /// <summary>The members marked <see cref="CommandSecretAttribute"/>.</summary>
    internal FrozenSet<string> SecretNames { get; }

    /// <summary>The shape of a type known at run time.</summary>
    /// <param name="type">The parameters type.</param>
    /// <returns>The shape.</returns>
    internal static ParameterShape For(Type type) => new(BaseJson.Options.GetTypeInfo(type));

    /// <summary>The word for what a member of <paramref name="type"/> expects.</summary>
    /// <param name="type">The member type.</param>
    /// <returns>The kind word.</returns>
    internal static string KindWord(Type type)
    {
        Type actual = Nullable.GetUnderlyingType(type) ?? type;
        if (actual == typeof(string) || actual.IsEnum || actual == typeof(char) || actual == typeof(Guid) || actual
            == typeof(DateTimeOffset)
            || actual == typeof(DateTime) || actual == typeof(TimeSpan))
        {
            return "text";
        }

        if (actual == typeof(bool))
        {
            return "true or false";
        }

        if (actual == typeof(byte) || actual == typeof(sbyte) || actual == typeof(short) || actual == typeof(ushort)
            || actual == typeof(int)
            || actual == typeof(uint) || actual == typeof(long) || actual == typeof(ulong))
        {
            return "a whole number";
        }

        if (actual == typeof(float) || actual == typeof(double) || actual == typeof(decimal))
        {
            return "a number";
        }

        return typeof(System.Collections.IEnumerable).IsAssignableFrom(actual)
            ? "a list"
            : "an object";
    }

    /// <summary>The words for what a member of an enum or of a list of an enum expects, naming every allowed value as
    /// the JSON
    /// text spells it: <c>one of: info, warning, error</c> or <c>a list of: pending, running, …</c>.</summary>
    /// <param name="type">The member type.</param>
    /// <returns>The words, or null for a member of any other type (then <see cref="KindWord"/> applies).</returns>
    /// <remarks>Cost: runs once per member at registration (the shape is built once per type); it serializes each enum
    /// value with
    /// <see cref="BaseJson.Options"/>, so a renamed JSON value stays in step with the sentence. An agent that sent a
    /// value the
    /// enum lacks reads the values it may send instead of only "text".</remarks>
    internal static string? ChoiceWord(Type type)
    {
        Type actual = Nullable.GetUnderlyingType(type) ?? type;
        if (actual.IsEnum)
        {
            return "one of: " + _JsonNames(actual);
        }

        Type? element = actual.IsArray
            ? actual.GetElementType()
            : Array.Find(actual.GetInterfaces(), static candidate =>
                candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                    ?.GetGenericArguments()[0];
        Type? enumElement = element is null
            ? null
            : Nullable.GetUnderlyingType(element) ?? element;
        return enumElement is { IsEnum: true }
            ? "a list of: " + _JsonNames(enumElement)
            : null;
    }

    /// <summary>The JSON texts of every value of an enum, in declaration order, joined with commas.</summary>
    /// <param name="enumType">The enum.</param>
    /// <returns>For example <c>pending, running, completed, cancelled, failed</c>.</returns>
    private static string _JsonNames(Type enumType)
    {
        Array values = Enum.GetValuesAsUnderlyingType(enumType);
        List<string> names = new(values.Length);
        foreach (object value in values)
        {
            // The serializer's text of the value, without its quotes: the converter of the options decides the
            // spelling.
            string json = JsonSerializer.Serialize(Enum.ToObject(enumType, value), enumType, BaseJson.Options);
            names.Add(json.Trim('"'));
        }

        return string.Join(", ", names);
    }
}

/// <summary>The shape of one parameters type known at compile time.</summary>
/// <typeparam name="T">The parameters type.</typeparam>
internal sealed class ParameterShape<T> : ParameterShape
    where T : class
{
    /// <summary>Builds the shape of <typeparamref name="T"/>.</summary>
    internal ParameterShape()
        : base(BaseJson.Options.GetTypeInfo(typeof(T))) => Typed = (JsonTypeInfo<T>)TypeInfo;

    /// <summary>The typed type info.</summary>
    internal JsonTypeInfo<T> Typed { get; }

    /// <summary>The typed type info of the masked options, for the command log.</summary>
    internal JsonTypeInfo<T> Masked { get; } = (JsonTypeInfo<T>)BaseJson.Masked.GetTypeInfo(typeof(T));
}

/// <summary>
/// Reads one parameters object with the strict rules of the base: an object, no unknown or duplicate member, every
/// required
/// member, each value of its kind. Stateless; thread-safe.
/// </summary>
/// <remarks>Security: the serializer's message, positions, and type names never reach the answer (threat: parser
/// internals and
/// positions leak to agents; rejected: passing <see cref="JsonException.Message"/>; residual risk: none). A member name
/// from
/// the client is clipped to 64 characters.</remarks>
internal static class StrictParameters
{
    /// <summary>Longest client text echoed in an answer.</summary>
    private const int _EchoLength = 64;

    /// <summary>The most member names an unknown-member sentence lists.</summary>
    private const int _ListedNames = 20;

    /// <summary>The empty object, the meaning of an empty body.</summary>
    private static readonly byte[] _EmptyObject = "{}"u8.ToArray();

    /// <summary>Reads one parameters object with the strict rules; empty input counts as <c>{}</c>.</summary>
    /// <typeparam name="T">The parameters type.</typeparam>
    /// <param name="utf8">The UTF-8 JSON.</param>
    /// <param name="shape">The shape of <typeparamref name="T"/>.</param>
    /// <param name="subject">What the parameters belong to, named in the sentence of an unknown member: the command
    /// name for a
    /// command, otherwise a short phrase such as <c>page {id}</c>.</param>
    /// <param name="value">The parameters when the method returns <see langword="true"/>.</param>
    /// <param name="error">The refusal: <see cref="CommandErrorCode.InvalidParameters"/> naming the member or
    /// <c>parameters</c>, or
    /// <see cref="CommandErrorCode.Failed"/> when a converter threw.</param>
    /// <returns><see langword="true"/> when the parameters were read.</returns>
    internal static bool TryRead<T>(ReadOnlySpan<byte> utf8, ParameterShape<T> shape, string subject, [NotNullWhen(
        true)] out T? value,
        out CommandError error)
        where T : class => TryRead(utf8, shape, subject, out value, out error, out _);

    /// <summary>The same as the overload above, with the exception of a converter that threw.</summary>
    /// <typeparam name="T">The parameters type.</typeparam>
    /// <param name="utf8">The UTF-8 JSON.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="subject">The subject of the sentences.</param>
    /// <param name="value">The parameters.</param>
    /// <param name="error">The refusal.</param>
    /// <param name="fault">The exception of a converter that threw (code <see cref="CommandErrorCode.Failed"/>), else
    /// null.</param>
    /// <returns><see langword="true"/> when the parameters were read.</returns>
    internal static bool TryRead<T>(ReadOnlySpan<byte> utf8, ParameterShape<T> shape, string subject, [NotNullWhen(
        true)] out T? value,
        out CommandError error, out Exception? fault)
        where T : class
    {
        value = null;
        fault = null;
        ReadOnlySpan<byte> body = utf8.IsEmpty
            ? _EmptyObject
            : utf8;
        if (!_TryCheckShape(body, shape, subject, out error))
        {
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize(body, shape.Typed);
        }
        catch (JsonException exception)
        {
            error = _ValueError(exception.Path, shape);
            return false;
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or NotSupportedException
            or ArgumentException
            or FormatException or OverflowException)
        {
            fault = exception;
            error = new CommandError(CommandErrorCode.Failed, Invariant($"The parameters of {subject} could not be read: see the Messages page"),
                "parameters");
            return false;
        }

        if (value is null)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, "Parameters must be a JSON object.", "parameters");
            return false;
        }

        error = default;
        return true;
    }

    /// <summary>The same for a type known at run time (page parameters, popup parameters, widget states).</summary>
    /// <param name="utf8">The UTF-8 JSON.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="subject">The subject of the sentences.</param>
    /// <param name="value">The parameters.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when the parameters were read.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> utf8, ParameterShape shape, string subject, [NotNullWhen(
        true)] out object? value,
        out CommandError error)
    {
        value = null;
        ReadOnlySpan<byte> body = utf8.IsEmpty
            ? _EmptyObject
            : utf8;
        if (!_TryCheckShape(body, shape, subject, out error))
        {
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize(body, shape.TypeInfo);
        }
        catch (JsonException exception)
        {
            error = _ValueError(exception.Path, shape);
            return false;
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or NotSupportedException
            or ArgumentException
            or FormatException or OverflowException)
        {
            error = new CommandError(CommandErrorCode.Failed, Invariant($"The parameters of {subject} could not be read."), "parameters");
            return false;
        }

        if (value is null)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, "Parameters must be a JSON object.", "parameters");
            return false;
        }

        error = default;
        return true;
    }

    /// <summary>The reader pass: an object, known and unique members, nothing after the object, every required
    /// member.</summary>
    /// <param name="utf8">The UTF-8 JSON.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="subject">The subject of the sentences.</param>
    /// <param name="error">The first problem.</param>
    /// <returns><see langword="true"/> when the shape holds.</returns>
    private static bool _TryCheckShape(ReadOnlySpan<byte> utf8, ParameterShape shape, string subject,
        out CommandError error)
    {
        Utf8JsonReader reader = new(utf8, new JsonReaderOptions
        {
            MaxDepth = BaseJson.MaxDepth,
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,

            // A second top-level value is read as such, so it is refused as "one JSON object" instead of "not valid
            // JSON".
            AllowMultipleValues = true,
        });
        HashSet<string> seen = new(StringComparer.Ordinal);
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                error = new CommandError(CommandErrorCode.InvalidParameters, "Parameters must be a JSON object.", "parameters");
                return false;
            }

            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                string name = reader.GetString() ?? string.Empty;
                if (!shape.Kinds.ContainsKey(name))
                {
                    error = new CommandError(CommandErrorCode.InvalidParameters, _UnknownMember(name, shape, subject),
                        Clip(name));
                    return false;
                }

                if (!seen.Add(name))
                {
                    error = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Parameter '{name}' appears twice."), name);
                    return false;
                }

                // The value of a member, whatever its depth.
                _ = reader.Read();
                reader.Skip();
            }

            if (reader.Read())
            {
                error = new CommandError(CommandErrorCode.InvalidParameters, "Parameters must be one JSON object.", "parameters");
                return false;
            }
        }
        catch (JsonException)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, "Parameters are not valid JSON.", "parameters");
            return false;
        }

        foreach (string name in shape.Names)
        {
            if (shape.Required.Contains(name) && !seen.Contains(name))
            {
                error = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Missing required parameter '{name}'."), name);
                return false;
            }
        }

        error = default;
        return true;
    }

    /// <summary>The sentence of an unknown member: the known members in declaration order, at most 20 and then an
    /// ellipsis.</summary>
    /// <param name="name">The unknown member.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="subject">The subject.</param>
    /// <returns>The sentence.</returns>
    private static string _UnknownMember(string name, ParameterShape shape, string subject)
    {
        if (shape.Names.Count == 0)
        {
            return Invariant($"Unknown parameter '{Clip(name)}'; {subject} takes no parameters.");
        }

        string names = string.Join(", ", shape.Names.Take(_ListedNames));
        string more = shape.Names.Count > _ListedNames
            ? ", …"
            : string.Empty;
        return Invariant($"Unknown parameter '{Clip(name)}'; {subject} takes: {names}{more}.");
    }

    /// <summary>The error of a value the serializer refused: the first path segment names the member.</summary>
    /// <param name="path">The <see cref="JsonException.Path"/>, for example <c>$.amount</c>.</param>
    /// <param name="shape">The shape.</param>
    /// <returns>The error.</returns>
    private static CommandError _ValueError(string? path, ParameterShape shape)
    {
        string member = _FirstSegment(path);
        return shape.Kinds.TryGetValue(member, out string? kind)
            ? new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Parameter '{member}' expects {kind}."), member)
            : new CommandError(CommandErrorCode.InvalidParameters, "Parameters must be a JSON object.", "parameters");
    }

    /// <summary>The first member of a JSON path (<c>$.a.b</c> → <c>a</c>, <c>$['a b']</c> → <c>a b</c>); empty for
    /// <c>$</c>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The member.</returns>
    private static string _FirstSegment(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length < 2)
        {
            return string.Empty;
        }

        ReadOnlySpan<char> rest = path.AsSpan(1);
        if (rest.StartsWith("['", StringComparison.Ordinal))
        {
            int end = rest.IndexOf("']", StringComparison.Ordinal);
            return end < 0
                ? string.Empty
                : rest[2..end].ToString();
        }

        rest = rest.TrimStart('.');
        int stop = rest.IndexOfAny('.', '[');
        return (stop < 0
            ? rest
            : rest[..stop]).ToString();
    }

    /// <summary>Clips client text for an answer without splitting a UTF-16 surrogate pair.</summary>
    /// <param name="text">The text.</param>
    /// <returns>At most 64 characters.</returns>
    internal static string Clip(string text) => TextClip.Within(text, _EchoLength);
}

/// <summary>The parameters text of one command log entry with its mark.</summary>
/// <param name="Json">The log text: compact JSON with secrets masked; when cut, the kept part, <c>…</c>, and the hit
/// sentence.</param>
/// <param name="Bytes">The UTF-8 size of the compact text before any cut; without a cut, the size of
/// <paramref name="Json"/>.</param>
/// <param name="Shortened">Whether the text was cut at <c>commands.logEntrySize</c>.</param>
/// <seealso cref="CommandLogEntry"/>
internal readonly record struct ParameterLogText(string Json, long Bytes, bool Shortened);

/// <summary>The parameters text of a command log entry: compact JSON with secrets masked, cut at
/// <c>commands.logEntrySize</c>.
/// Stateless; thread-safe.</summary>
internal static class ParameterLog
{
    /// <summary>The writer options of the log text: compact, and letters of every language stay readable (only
    /// characters that
    /// HTML or JSON need are escaped), so the Messages and command log pages show what the caller sent.</summary>
    private static readonly JsonWriterOptions _LogWriter = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        MaxDepth = BaseJson.MaxDepth,
    };

    /// <summary>The parameters of a call that was refused before its parameters were read.</summary>
    /// <param name="bytes">The size of the body.</param>
    /// <returns>A JSON string.</returns>
    internal static string NotRead(long bytes) => Invariant($"\"(not read: {bytes} B)\"");

    /// <summary>A log text that is kept whole: a stand-in such as <see cref="NotRead"/> or <c>null</c>, never
    /// cut.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The text, not shortened, with its own UTF-8 size.</returns>
    internal static ParameterLogText Whole(string json) => new(json, Encoding.UTF8.GetByteCount(json),
        Shortened: false);

    /// <summary>Typed parameters, serialized with <see cref="BaseJson.Masked"/>.</summary>
    /// <typeparam name="T">The parameters type.</typeparam>
    /// <param name="value">The parameters.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="entrySize">Live <c>commands.logEntrySize</c>.</param>
    /// <returns>The log text with its size before any cut and whether it was cut.</returns>
    internal static ParameterLogText FromTyped<T>(T value, ParameterShape<T> shape, Limit entrySize)
        where T : class
    {
        ArrayBufferWriter<byte> buffer = new(256);
        using (Utf8JsonWriter writer = new(buffer, _LogWriter))
        {
            JsonSerializer.Serialize(writer, value, shape.Masked);
        }

        return _Cut(buffer.WrittenSpan, entrySize);
    }

    /// <summary>Raw parameters, copied compactly with the values of secret members written as <c>***</c>.</summary>
    /// <param name="utf8">The UTF-8 body.</param>
    /// <param name="secretNames">The secret members of the command.</param>
    /// <param name="entrySize">Live <c>commands.logEntrySize</c>.</param>
    /// <returns>The log text with its size before any cut and whether it was cut; <c>"(not JSON: n B)"</c>, whole, for
    /// a body that
    /// is not JSON.</returns>
    internal static ParameterLogText FromRaw(ReadOnlySpan<byte> utf8, FrozenSet<string> secretNames, Limit entrySize)
    {
        if (utf8.IsEmpty)
        {
            return Whole("{}");
        }

        ArrayBufferWriter<byte> buffer = new(Math.Min(utf8.Length + 16, 4_096));
        try
        {
            Utf8JsonReader reader = new(utf8, new JsonReaderOptions { MaxDepth = BaseJson.MaxDepth });
            using Utf8JsonWriter writer = new(buffer, _LogWriter);
            while (reader.Read())
            {
                // A top-level secret member: its whole value becomes the mask.
                if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1 && secretNames.Contains(
                    reader.GetString() ?? string.Empty))
                {
                    writer.WritePropertyName(reader.ValueSpan);
                    _ = reader.Read();
                    reader.Skip();
                    writer.WriteStringValue(BaseJson.SecretMask);
                    continue;
                }

                _CopyToken(ref reader, writer);
            }

            writer.Flush();
        }
        catch (JsonException)
        {
            return Whole(Invariant($"\"(not JSON: {utf8.Length} B)\""));
        }
        catch (InvalidOperationException)
        {
            return Whole(Invariant($"\"(not JSON: {utf8.Length} B)\""));
        }

        return _Cut(buffer.WrittenSpan, entrySize);
    }

    /// <summary>Copies the current token of <paramref name="reader"/> to <paramref name="writer"/>.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="writer">The writer.</param>
    private static void _CopyToken(ref Utf8JsonReader reader, Utf8JsonWriter writer)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
                writer.WriteStartObject();
                break;
            case JsonTokenType.EndObject:
                writer.WriteEndObject();
                break;
            case JsonTokenType.StartArray:
                writer.WriteStartArray();
                break;
            case JsonTokenType.EndArray:
                writer.WriteEndArray();
                break;
            case JsonTokenType.PropertyName:
                writer.WritePropertyName(reader.GetString() ?? string.Empty);
                break;
            case JsonTokenType.String:
                writer.WriteStringValue(reader.GetString());
                break;
            case JsonTokenType.Number:
                writer.WriteRawValue(reader.ValueSpan, skipInputValidation: true);
                break;
            case JsonTokenType.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonTokenType.False:
                writer.WriteBooleanValue(false);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }

    /// <summary>The text of <paramref name="utf8"/>, cut at a character boundary with the hit sentence when it passes
    /// the limit.</summary>
    /// <param name="utf8">The compact UTF-8 text.</param>
    /// <param name="entrySize">Live <c>commands.logEntrySize</c>.</param>
    /// <returns>The log text, the compact size before any cut, and whether it was cut.</returns>
    /// <remarks>Invariant: a text of exactly the ceiling is kept whole; one byte more is cut. The pages and agents read
    /// the mark,
    /// never the sentence, to tell a cut entry.</remarks>
    private static ParameterLogText _Cut(ReadOnlySpan<byte> utf8, Limit entrySize)
    {
        long ceiling = entrySize.Ceiling;
        if (utf8.Length <= ceiling)
        {
            return new(Encoding.UTF8.GetString(utf8), utf8.Length, Shortened: false);
        }

        // Back up from the ceiling to the first byte of a character (a continuation byte is 10xxxxxx).
        int cut = (int)ceiling;
        while (cut > 0 && (utf8[cut] & 0xC0) == 0x80)
        {
            cut--;
        }

        string sentence = BaseAppLimits.HitMessage(entrySize,
            Invariant($"The parameters of {entrySize.Definition.Format(LimitValue.Of(utf8.Length))} are shortened"));
        return new(Encoding.UTF8.GetString(utf8[..cut]) + "… " + sentence, utf8.Length, Shortened: true);
    }
}
