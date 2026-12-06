// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>What an inventory entry stands for. JSON names are camelCase. Sync: LicenseHash.KindName.</summary>
[JsonConverter(typeof(LicenseEntryKindConverter))]
public enum LicenseEntryKind : byte
{
    /// <summary>The application itself.</summary>
    [JsonStringEnumMemberName("application")]
    Application,

    /// <summary>A package or project that the application or a component ships.</summary>
    [JsonStringEnumMemberName("component")]
    Component,

    /// <summary>A shared framework the application runs on (Microsoft.NETCore.App, Microsoft.AspNetCore.App).</summary>
    [JsonStringEnumMemberName("runtime")]
    Runtime,

    /// <summary>A bundled file that is not a package: a font, an icon set.</summary>
    [JsonStringEnumMemberName("asset")]
    Asset,

    /// <summary>A plugin.</summary>
    [JsonStringEnumMemberName("plugin")]
    Plugin,

    /// <summary>A private dependency that a plugin ships.</summary>
    [JsonStringEnumMemberName("pluginDependency")]
    PluginDependency,
}

/// <summary>Reads and writes the exact kind names of inventory format version 1.</summary>
public sealed class LicenseEntryKindConverter : JsonConverter<LicenseEntryKind>
{
    /// <inheritdoc/>
    public override LicenseEntryKind Read(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? reader.GetString() switch
        {
            "application" => LicenseEntryKind.Application,
            "component" => LicenseEntryKind.Component,
            "runtime" => LicenseEntryKind.Runtime,
            "asset" => LicenseEntryKind.Asset,
            "plugin" => LicenseEntryKind.Plugin,
            "pluginDependency" => LicenseEntryKind.PluginDependency,
            _ => throw new JsonException("Unknown license entry kind."),
        } : throw new JsonException("A license entry kind must be a string.");

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, LicenseEntryKind value, JsonSerializerOptions options) =>
        writer.WriteStringValue(LicenseHash.KindName(value));
}

/// <summary>One shipped thing with its license facts. Immutable.</summary>
/// <param name="Kind">What it stands for.</param>
/// <param name="Name">Package id, project name, framework name, or asset name; 1 to 256 characters.</param>
/// <param name="Version">The shipped version; 1 to 128 characters.</param>
/// <param name="License">SPDX expression, or <c>custom</c> for a license file without expression; 1 to 1,024
/// characters.</param>
/// <param name="Holder">The copyright holder line, for example <c>Copyright (c) AvaloniaUI OÜ</c>; 1 to 1,024
/// characters.</param>
/// <param name="Text">The full license text; not empty.</param>
/// <param name="Link">Project or license page (absolute http or https URI, at most 2,048 characters), or
/// <see langword="null"/>; not hashed.</param>
/// <param name="RequiredBy">The direct reference through which the build reached it (1 to 256 characters), or
/// <see langword="null"/>; not hashed.</param>
/// <remarks>Sync: LicenseEntryDocument in LicenseJson.cs (same members, same order).</remarks>
public sealed record LicenseEntry(LicenseEntryKind Kind, string Name, string Version, string License, string Holder,
    string Text, string? Link, string? RequiredBy);
