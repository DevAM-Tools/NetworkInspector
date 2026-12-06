// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>The JSON document of an inventory, as written and read. Every member is required.</summary>
/// <param name="FormatVersion">The format; this version writes and reads 1.</param>
/// <param name="Entries">The entries in the inventory's order.</param>
internal sealed record LicenseInventoryDocument(int FormatVersion, IReadOnlyList<LicenseEntryDocument> Entries);

/// <summary>One entry in JSON. Sync: LicenseEntry (same members, same order).</summary>
/// <param name="Kind">See <see cref="LicenseEntry.Kind"/>.</param>
/// <param name="Name">See <see cref="LicenseEntry.Name"/>.</param>
/// <param name="Version">See <see cref="LicenseEntry.Version"/>.</param>
/// <param name="License">See <see cref="LicenseEntry.License"/>.</param>
/// <param name="Holder">See <see cref="LicenseEntry.Holder"/>.</param>
/// <param name="Text">See <see cref="LicenseEntry.Text"/>.</param>
/// <param name="Link">See <see cref="LicenseEntry.Link"/>.</param>
/// <param name="RequiredBy">See <see cref="LicenseEntry.RequiredBy"/>.</param>
internal sealed record LicenseEntryDocument(LicenseEntryKind Kind, string Name, string Version, string License,
    string Holder,
    string Text, string? Link, string? RequiredBy);

/// <summary>
/// Source-generated serializer of the inventory. Strict: an unknown member, a missing member, and null in a
/// non-nullable
/// member are errors; depth at most 8. Output: two-space indent, LF line ends, null members written.
/// </summary>
/// <remarks>
/// Security: a plugin's embedded inventory is read before any acceptance. Strict reading refuses a damaged or crafted
/// document
/// instead of guessing. Rejected: lenient reading with defaults (a crafted file could hide a fact as an empty default).
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    MaxDepth = 8,
    WriteIndented = true,
    IndentSize = 2,
    NewLine = "\n")]
[JsonSerializable(typeof(LicenseInventoryDocument))]
internal sealed partial class LicenseJsonContext : JsonSerializerContext;
