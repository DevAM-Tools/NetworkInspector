// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>One stated set of facts for one package or project version.</summary>
/// <param name="Name">The package or project name; compared ordinal ignore-case.</param>
/// <param name="Version">The exact version it holds for; compared ordinal.</param>
/// <param name="License">The license, or <see langword="null"/> to keep the determined one.</param>
/// <param name="Holder">The holder line, or <see langword="null"/>.</param>
/// <param name="TextFile">The text file relative to the override file's folder, or <see langword="null"/>.</param>
/// <param name="Link">The link, or <see langword="null"/>.</param>
internal sealed record LicenseOverride(string Name, string Version, string? License, string? Holder, string? TextFile,
    string? Link);

/// <summary>The JSON document of <c>licenses.overrides.json</c>. Every member is required.</summary>
/// <param name="FormatVersion">The format; 1.</param>
/// <param name="Overrides">The overrides.</param>
internal sealed record LicenseOverridesDocument(int FormatVersion, IReadOnlyList<LicenseOverride> Overrides);

/// <summary>Source-generated strict serializer of the override file (camelCase, unknown and missing members refused,
/// depth 8).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    MaxDepth = 8)]
[JsonSerializable(typeof(LicenseOverridesDocument))]
internal sealed partial class LicenseOverridesJsonContext : JsonSerializerContext;

/// <summary>The overrides of one build. Immutable; thread-safe.</summary>
/// <param name="Items">The overrides; each name and version once.</param>
internal sealed class LicenseOverrides(IReadOnlyList<LicenseOverride> Items)
{
    /// <summary>No overrides (no file).</summary>
    internal static LicenseOverrides None { get; } = new([]);

    /// <summary>The overrides in file order.</summary>
    internal IReadOnlyList<LicenseOverride> Items { get; } = Items;

    /// <summary>Reads the override file; a missing file is no overrides.</summary>
    /// <param name="path">The file; <see langword="null"/> means none.</param>
    /// <param name="overrides">The overrides when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>{file}: {problem}</c> when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a missing or valid file.</returns>
    /// <remarks>The file is the project's own build input (trusted like the project file), so its size is not
    /// bounded.</remarks>
    internal static bool TryRead(string? path, [NotNullWhen(true)] out LicenseOverrides? overrides, [NotNullWhen(
        false)] out string? problem)
    {
        overrides = None;
        problem = null;
        if (path is null || !File.Exists(path))
        {
            return true;
        }

        LicenseOverridesDocument? document;
        try
        {
            using FileStream stream = File.OpenRead(path);
            document = JsonSerializer.Deserialize(stream, LicenseOverridesJsonContext.Default.LicenseOverridesDocument);
        }
        catch (JsonException exception)
        {
            overrides = null;
            problem = string.Concat(path, ": not valid JSON: ", exception.Message);
            return false;
        }

        problem = _Check(path, document);
        if (problem is not null)
        {
            overrides = null;
            return false;
        }

        overrides = new LicenseOverrides(document!.Overrides); // Non-null: _Check refuses a null document.
        return true;
    }

    /// <summary>The override of one name and version.</summary>
    /// <param name="name">The name (ordinal ignore-case).</param>
    /// <param name="version">The version (ordinal): an override for another version never applies.</param>
    /// <returns>The override, or <see langword="null"/>.</returns>
    internal LicenseOverride? Find(string name, string version)
    {
        foreach (LicenseOverride item in Items)
        {
            if (string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase) && string.Equals(item.Version,
                version, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>The first problem of a document: version, empty name or version, a name and version stated
    /// twice.</summary>
    /// <param name="path">The file, for the message.</param>
    /// <param name="document">The document.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private static string? _Check(string path, LicenseOverridesDocument? document)
    {
        if (document is null)
        {
            return string.Concat(path, ": the document is null.");
        }

        if (document.FormatVersion != 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{path}: format version {document.FormatVersion}; this version reads 1.");
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int index = 0; index < document.Overrides.Count; index++)
        {
            if (document.Overrides[index] is not { } item)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{path}: override {index} is null.");
            }

            if (string.IsNullOrEmpty(item.Name) || string.IsNullOrEmpty(item.Version))
            {
                return string.Concat(path, ": an override needs a name and a version.");
            }

            if (!seen.Add(string.Concat(item.Name.ToUpperInvariant(), "\n", item.Version)))
            {
                return string.Concat(path, ": two overrides for ", item.Name, " ", item.Version, ".");
            }
        }

        return null;
    }
}
