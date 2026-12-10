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

        byte[] rawBytes;
        try
        {
            rawBytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            overrides = null;
            problem = string.Concat(path, ": ", exception.Message);
            return false;
        }

        if (!_TryValidateStrictJson(path, rawBytes, out problem))
        {
            overrides = null;
            return false;
        }

        LicenseOverridesDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(
                rawBytes, LicenseOverridesJsonContext.Default.LicenseOverridesDocument);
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

    /// <summary>Rejects UTF-8 BOM, duplicate object keys, non-integer <c>formatVersion</c>, and depth above
    /// 8.</summary>
    /// <param name="path">The file path for diagnostics.</param>
    /// <param name="json">The raw UTF-8 JSON bytes.</param>
    /// <param name="problem">The diagnostic when validation fails.</param>
    /// <returns><see langword="true"/> when strict wire-level JSON rules hold.</returns>
    private static bool _TryValidateStrictJson(string path, ReadOnlySpan<byte> json,
        [NotNullWhen(false)] out string? problem)
    {
        if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF)
        {
            problem = string.Concat(path, ": not valid JSON: a UTF-8 byte order mark is not allowed.");
            return false;
        }

        JsonReaderOptions options = new()
        {
            MaxDepth = 8,
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
        };
        Stack<HashSet<string>> objectKeys = new();
        bool checkRootFormatVersion = false;
        try
        {
            Utf8JsonReader reader = new(json, options);
            while (reader.Read())
            {
                if (checkRootFormatVersion)
                {
                    checkRootFormatVersion = false;
                    if (reader.TokenType == JsonTokenType.Number && !_IsIntegerToken(reader.ValueSpan))
                    {
                        problem = string.Concat(path, ": not valid JSON: formatVersion must be an integer.");
                        return false;
                    }
                }

                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        objectKeys.Push(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.EndObject:
                        _ = objectKeys.Pop();
                        break;
                    case JsonTokenType.PropertyName:
                        string propertyName = reader.GetString() ?? string.Empty;
                        if (!objectKeys.Peek().Add(propertyName))
                        {
                            problem = string.Concat(path, ": not valid JSON: duplicate property '", propertyName, "'.");
                            return false;
                        }

                        if (objectKeys.Count == 1 && propertyName == "formatVersion")
                        {
                            checkRootFormatVersion = true;
                        }

                        break;
                    default:
                        break;
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            problem = string.Concat(path, ": not valid JSON: ", exception.Message);
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>Whether a raw JSON number token represents an integer without fractional or exponent parts.</summary>
    private static bool _IsIntegerToken(ReadOnlySpan<byte> token)
    {
        if (token.IsEmpty)
        {
            return false;
        }

        int start = token[0] == (byte)'-'
            ? 1
            : 0;
        if (start == token.Length)
        {
            return false;
        }

        for (int index = start; index < token.Length; index++)
        {
            if (token[index] is < (byte)'0' or > (byte)'9')
            {
                return false;
            }
        }

        return true;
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

            if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Version))
            {
                return string.Concat(path, ": an override needs a name and a version.");
            }

            if (_IsBlank(item.License) || _IsBlank(item.Holder) || _IsBlank(item.TextFile) || _IsBlank(item.Link))
            {
                return string.Concat(path, ": override for ", item.Name, " ", item.Version, " has a blank value.");
            }

            if (item.License is null && item.Holder is null && item.TextFile is null && item.Link is null)
            {
                return string.Concat(path, ": override for ", item.Name, " ", item.Version,
                    " must state at least one fact.");
            }

            if (!seen.Add(string.Concat(item.Name.ToUpperInvariant(), "\n", item.Version)))
            {
                return string.Concat(path, ": two overrides for ", item.Name, " ", item.Version, ".");
            }
        }

        return null;
    }

    /// <summary>Whether an optional override string was provided as empty or whitespace only.</summary>
    /// <param name="value">The optional override string.</param>
    /// <returns><see langword="true"/> when non-null and whitespace only.</returns>
    private static bool _IsBlank(string? value) => value is not null && string.IsNullOrWhiteSpace(value);
}
