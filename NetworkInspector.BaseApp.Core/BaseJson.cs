// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>The one System.Text.Json setup of the base: strict reading of parameters and answers in camel case.
/// Immutable after the type initializer (MakeReadOnly); thread-safe.</summary>
/// <seealso cref="StrictParameters"/>
public static class BaseJson
{
    /// <summary>The deepest JSON the base reads. A format fact of the base: no command parameter nests deeper; deeper
    /// JSON is
    /// refused with <c>InvalidParameters</c>.</summary>
    internal const int MaxDepth = 64;

    /// <summary>The text written for a secret value in the command log and the journal.</summary>
    internal const string SecretMask = "***";

    /// <summary>Camel case; UnmappedMemberHandling.Disallow; RespectRequiredConstructorParameters;
    /// RespectNullableAnnotations;
    /// AllowDuplicateProperties false; MaxDepth 64; enums as camel-case strings (JsonStringEnumConverter); times as UTC
    /// with
    /// <c>Z</c> (<see cref="UtcTimeJsonConverter"/>); <see cref="PopupId"/> and <see cref="WidgetId"/> as plain numbers
    /// (<see cref="IdNumberJsonConverter{TId}"/>); reflection resolver.</summary>
    public static JsonSerializerOptions Options { get; } = _Create(masked: false);

    /// <summary>The same options, but every property marked <see cref="CommandSecretAttribute"/> is written as
    /// <c>***</c> (log,
    /// journal).</summary>
    internal static JsonSerializerOptions Masked { get; } = _Create(masked: true);

    /// <summary>Builds and freezes one option set.</summary>
    /// <param name="masked">Whether secrets are written as <c>***</c>.</param>
    /// <returns>The read-only options.</returns>
    private static JsonSerializerOptions _Create(bool masked)
    {
        // Security: strict reading is the default for every caller, so an agent's unknown, duplicate, or missing member
        // is an
        // error, never a silently ignored or defaulted value. Rejected: lenient defaults with checks per command (each
        // command
        // would have to repeat them).
        DefaultJsonTypeInfoResolver resolver = new();

        // Security: every result object with foreign text says so (see UntrustedMarks); the one setup covers every
        // surface.
        resolver.Modifiers.Add(UntrustedMarks.Apply);
        if (masked)
        {
            resolver.Modifiers.Add(_MaskSecrets);
        }

        JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            AllowDuplicateProperties = false,
            MaxDepth = MaxDepth,
            NumberHandling = JsonNumberHandling.Strict,
            TypeInfoResolver = resolver,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.Converters.Add(new UtcTimeJsonConverter());

        // The ids an agent passes back as numbers (ui.popup.answer, widget.close) are numbers where the base lists them
        // too.
        options.Converters.Add(new IdNumberJsonConverter<PopupId>(static value => new PopupId(value), static id => id
            .Value));
        options.Converters.Add(new IdNumberJsonConverter<WidgetId>(static value => new WidgetId(value), static id => id
            .Value));
        options.MakeReadOnly();
        return options;
    }

    /// <summary>Writes <c>***</c> for every property marked <see cref="CommandSecretAttribute"/>.</summary>
    /// <param name="typeInfo">The type being described.</param>
    private static void _MaskSecrets(JsonTypeInfo typeInfo)
    {
        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            if (IsSecret(property))
            {
                property.Get = static _ => SecretMask;
            }
        }
    }

    /// <summary>Whether a property is marked <see cref="CommandSecretAttribute"/>.</summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> for a secret.</returns>
    internal static bool IsSecret(JsonPropertyInfo property) =>
        property.AttributeProvider?.IsDefined(typeof(CommandSecretAttribute), inherit: true) == true;
}
