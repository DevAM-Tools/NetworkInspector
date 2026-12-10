// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>One license identifier with the number of inventory entries carrying it. Immutable.</summary>
/// <param name="License">The exact license expression or identifier.</param>
/// <param name="Count">How many entries in the inventory carry <paramref name="License"/>.</param>
public sealed record LicenseSummaryItem(string License, int Count);

/// <summary>
/// A set of license entries in one fixed order: UTF-8 scalar order by kind name, name, version, license, holder, text,
/// link, required-by (null first), each equal entry once. Immutable; thread-safe.
/// </summary>
/// <remarks>
/// Architecture: docs/architecture.md § Licensing. The fixed order makes <see cref="Write"/> byte-identical for equal
/// sets, so a build's output is deterministic.
/// </remarks>
/// <example>See README.md § Quickstart.</example>
/// <seealso cref="LicenseHash"/>
/// <seealso cref="LicenseEntry"/>
public sealed class LicenseInventory
{
    #region Form

    /// <summary>
    /// The logical name of the embedded resource.
    /// Sync: NetworkInspector.Licensing.Build.targets (_NiEmbedLicenses LogicalName).
    /// </summary>
    public const string ResourceName = "NetworkInspector.Licenses.json";

    /// <summary>
    /// The standard file name for human-readable plain-text third-party notices shipped alongside binaries and
    /// packages. Sync: NetworkInspector.Licensing.Build.targets (_NiCopyLicenseNotices TargetPath).
    /// </summary>
    public const string NoticesFileName = "THIRD-PARTY-NOTICES.txt";

    /// <summary>The JSON format this version writes and reads.</summary>
    public const int FormatVersion = 1;

    /// <summary>The default maximum byte size accepted for an application license inventory (16 MiB).</summary>
    public const long DefaultMaxInventoryBytes = 16L * 1024 * 1024;

    /// <summary>The maximum number of scalar values kept from an untrusted JSON reader error message.</summary>
    private const int _MaxJsonDetailScalars = 200;

    #endregion

    #region Construction

    /// <summary>An inventory without entries.</summary>
    public static LicenseInventory Empty { get; } = new(Array.Empty<LicenseEntry>());

    /// <summary>Creates an inventory from pre-validated, sorted, deduplicated entries.</summary>
    /// <param name="entries">The canonical entry array.</param>
    private LicenseInventory(LicenseEntry[] entries) => Entries = Array.AsReadOnly(entries);

    /// <summary>Creates an inventory: copies, validates, sorts, and removes duplicates.</summary>
    /// <param name="entries">The entries; none null; each valid by the rules in the parameter docs of
    /// <see cref="LicenseEntry"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> or an element is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An entry breaks a rule; the message is
    /// <c>Entry {index}: {rule}</c>.</exception>
    public LicenseInventory(IReadOnlyList<LicenseEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<LicenseEntry> sorted = new(entries.Count);
        for (int index = 0; index < entries.Count; index++)
        {
            LicenseEntry entry = entries[index] ?? throw new ArgumentNullException(nameof(entries));
            if (!LicenseEntryRules.TryValidate(entry, out string? problem))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Entry {index}: {problem}"),
                    nameof(entries));
            }

            sorted.Add(entry);
        }

        sorted.Sort(_Compare);
        Entries = Array.AsReadOnly(_WithoutDuplicates(sorted));
    }

    /// <summary>Attempts to create an inventory without throwing on invalid entry content.</summary>
    /// <param name="entries">The candidate entries.</param>
    /// <param name="inventory">The canonical inventory when all entries are valid.</param>
    /// <param name="problem"><c>Entry {index}: {rule}</c> when an entry is null or invalid.</param>
    /// <returns><see langword="true"/> when every entry is valid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
    public static bool TryCreate(IReadOnlyList<LicenseEntry> entries,
        [NotNullWhen(true)] out LicenseInventory? inventory, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<LicenseEntry> sorted = new(entries.Count);
        for (int index = 0; index < entries.Count; index++)
        {
            if (entries[index] is not { } entry)
            {
                inventory = null;
                problem = string.Create(CultureInfo.InvariantCulture, $"Entry {index}: an entry is required.");
                return false;
            }

            if (!LicenseEntryRules.TryValidate(entry, out string? rule))
            {
                inventory = null;
                problem = string.Create(CultureInfo.InvariantCulture, $"Entry {index}: {rule}");
                return false;
            }

            sorted.Add(entry);
        }

        sorted.Sort(_Compare);
        inventory = new LicenseInventory(_WithoutDuplicates(sorted));
        problem = null;
        return true;
    }

    /// <summary>The entries in the fixed order.</summary>
    public IReadOnlyList<LicenseEntry> Entries { get; }

    /// <summary>The set union with another inventory; an entry present in both appears once.</summary>
    /// <param name="other">The other inventory.</param>
    /// <returns>A new inventory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public LicenseInventory Merge(LicenseInventory other)
    {
        ArgumentNullException.ThrowIfNull(other);
        List<LicenseEntry> combined = new(Entries.Count + other.Entries.Count);
        combined.AddRange(Entries);
        combined.AddRange(other.Entries);
        combined.Sort(_Compare);
        return new LicenseInventory(_WithoutDuplicates(combined));
    }

    /// <summary>Groups entries by exact <see cref="LicenseEntry.License"/> value, sorted descending by count and then
    /// ascending in UTF-8 scalar order by license.</summary>
    /// <returns>The license counts.</returns>
    public IReadOnlyList<LicenseSummaryItem> Summary()
    {
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        foreach (LicenseEntry entry in Entries)
        {
            counts[entry.License] = counts.TryGetValue(entry.License, out int current)
                ? current + 1
                : 1;
        }

        List<LicenseSummaryItem> items = new(counts.Count);
        foreach (KeyValuePair<string, int> pair in counts)
        {
            items.Add(new LicenseSummaryItem(pair.Key, pair.Value));
        }

        items.Sort(static (left, right) =>
        {
            int byCount = right.Count.CompareTo(left.Count);
            return byCount != 0
                ? byCount
                : LicenseEntryRules.CompareUtf8Ordinal(left.License, right.License);
        });

        return Array.AsReadOnly(items.ToArray());
    }

    /// <summary>Returns the entries matching <paramref name="kind"/> in canonical inventory order.</summary>
    /// <param name="kind">The entry kind to select.</param>
    /// <returns>The matching entries.</returns>
    public IReadOnlyList<LicenseEntry> EntriesByKind(LicenseEntryKind kind)
    {
        List<LicenseEntry> matched = [];
        foreach (LicenseEntry entry in Entries)
        {
            if (entry.Kind == kind)
            {
                matched.Add(entry);
            }
        }

        return Array.AsReadOnly(matched.ToArray());
    }

    /// <summary>Filters entries in canonical order by a case-insensitive substring query over <c>Name</c>,
    /// <c>Version</c>, <c>License</c>, <c>Holder</c>, and <c>RequiredBy</c>.</summary>
    /// <param name="query">The search text; <see langword="null"/> or whitespace returns all entries.</param>
    /// <returns>The matching entries in canonical order.</returns>
    public IReadOnlyList<LicenseEntry> Filter(string? query)
    {
        string trimmed = query?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return Entries;
        }

        List<LicenseEntry> matched = [];
        foreach (LicenseEntry entry in Entries)
        {
            if (entry.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                || entry.Version.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                || entry.License.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                || entry.Holder.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                || (entry.RequiredBy is not null
                    && entry.RequiredBy.Contains(trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                matched.Add(entry);
            }
        }

        return Array.AsReadOnly(matched.ToArray());
    }

    /// <summary>The fixed order: kind name, name, version, license, holder, text, link, required-by; UTF-8 scalar
    /// order; null first.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns>Negative, zero, or positive.</returns>
    private static int _Compare(LicenseEntry left, LicenseEntry right)
    {
        int result = LicenseEntryRules.CompareUtf8Ordinal(LicenseHash.KindName(left.Kind),
            LicenseHash.KindName(right.Kind));
        result = result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.Name, right.Name);
        result = result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.Version, right.Version);
        result = result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.License, right.License);
        result = result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.Holder, right.Holder);
        result = result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.Text, right.Text);
        result = result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.Link, right.Link);
        return result != 0
            ? result
            : LicenseEntryRules.CompareUtf8Ordinal(left.RequiredBy, right.RequiredBy);
    }

    /// <summary>Drops neighbors that are equal records (the list is sorted).</summary>
    /// <param name="sorted">The sorted entries.</param>
    /// <returns>The entries, each equal entry once.</returns>
    private static LicenseEntry[] _WithoutDuplicates(List<LicenseEntry> sorted)
    {
        List<LicenseEntry> kept = new(sorted.Count);
        foreach (LicenseEntry entry in sorted)
        {
            if (kept.Count == 0 || kept[^1] != entry)
            {
                kept.Add(entry);
            }
        }

        return [.. kept];
    }

    #endregion

    #region Reading

    /// <summary>Reads an inventory from UTF-8 JSON of at most <paramref name="maxBytes"/> bytes.</summary>
    /// <param name="utf8Json">The stream; read from its position to its end; not disposed.</param>
    /// <param name="maxBytes">The largest accepted document, at least 1 byte. A stream of unknown length may consume
    /// one extra byte to detect overflow. The caller passes its limit (the base: <c>licenses.inventorySize</c> for the
    /// application, <c>plugins.metadataSize</c> for a plugin).</param>
    /// <param name="inventory">The inventory when the method returns <see langword="true"/>.</param>
    /// <param name="problem">One English sentence when it returns <see langword="false"/>:
    /// <c>The license inventory is larger than {maxBytes} bytes.</c>,
    /// <c>The license inventory is not valid JSON: {sanitized reader message}</c>,
    /// <c>The license inventory has format version {n}; this version reads 1.</c>, or <c>Entry {i}: {rule}</c>.</param>
    /// <returns><see langword="true"/> when the stream held a valid inventory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is below 1.</exception>
    /// <exception cref="IOException">The stream fails; a failing device is not a content problem, the caller's I/O
    /// boundary handles it.</exception>
    public static bool TryRead(Stream utf8Json, long maxBytes,
        [NotNullWhen(true)] out LicenseInventory? inventory, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);

        // A document larger than the bound is rejected. A seekable stream is refused before reading; any other stream
        // is read into a pooled buffer of at most maxBytes + 1 bytes, and the one byte beyond the bound refuses it.
        if (!_TryReadBounded(utf8Json, maxBytes, ArrayPool<byte>.Shared, out byte[]? rented, out int length))
        {
            inventory = null;
            problem = string.Create(CultureInfo.InvariantCulture,
                $"The license inventory is larger than {maxBytes} bytes.");
            return false;
        }

        try
        {
            return _TryParse(rented.AsSpan(0, length), out inventory, out problem);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Reads the embedded resource <see cref="ResourceName"/> of an assembly that is already loaded.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="maxBytes">As <see cref="TryRead"/>.</param>
    /// <param name="inventory">The inventory when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>The assembly {name} has no embedded license inventory.</c> or a problem of
    /// <see cref="TryRead"/>.</param>
    /// <returns><see langword="true"/> when the assembly holds a valid inventory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="assembly"/> is <see langword="null"/>.</exception>
    /// <remarks>The plugin scan reads unloaded plugin files with System.Reflection.Metadata and passes the resource
    /// bytes to <see cref="TryRead"/>.</remarks>
    public static bool TryReadEmbedded(Assembly assembly, long maxBytes,
        [NotNullWhen(true)] out LicenseInventory? inventory, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        using Stream? stream = assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            inventory = null;
            problem = string.Create(CultureInfo.InvariantCulture,
                $"The assembly {assembly.GetName().Name} has no embedded license inventory.");
            return false;
        }

        return TryRead(stream, maxBytes, out inventory, out problem);
    }

    /// <summary>
    /// Deserializes and validates. A <see cref="JsonException"/> becomes a sanitized and capped "not valid JSON"
    /// problem; then the format version, then each entry by <see cref="LicenseEntryRules.TryValidate"/>.
    /// </summary>
    /// <param name="json">The UTF-8 bytes.</param>
    /// <param name="inventory">The inventory when the method returns <see langword="true"/>.</param>
    /// <param name="problem">The problem when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a valid document.</returns>
    private static bool _TryParse(ReadOnlySpan<byte> json,
        [NotNullWhen(true)] out LicenseInventory? inventory, [NotNullWhen(false)] out string? problem)
    {
        inventory = null;
        if (!_TryValidateStrictJson(json, out problem))
        {
            return false;
        }

        LicenseInventoryDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, LicenseJsonContext.Default.LicenseInventoryDocument);
        }
        catch (JsonException exception)
        {
            // Trust boundary: System.Text.Json may echo untrusted property names in exception.Message; neutralize
            // control/bidi characters and cap length before surfacing the diagnostic.
            string sanitized = LicenseEntryRules.SanitizeDetail(exception.Message, _MaxJsonDetailScalars);
            problem = string.Concat("The license inventory is not valid JSON: ", sanitized);
            return false;
        }

        if (document is null)
        {
            problem = "The license inventory is not valid JSON: the document is null.";
            return false;
        }

        if (document.FormatVersion != FormatVersion)
        {
            problem = string.Create(
                CultureInfo.InvariantCulture,
                $"The license inventory has format version {document.FormatVersion}; this version reads {FormatVersion}.");
            return false;
        }

        LicenseEntry[] entries = new LicenseEntry[document.Entries.Count];
        for (int index = 0; index < entries.Length; index++)
        {
            if (document.Entries[index] is not { } item)
            {
                problem = string.Create(CultureInfo.InvariantCulture, $"Entry {index}: an entry is required.");
                return false;
            }

            entries[index] = new LicenseEntry(
                item.Kind,
                item.Name,
                item.Version,
                item.License,
                item.Holder,
                item.Text,
                item.Link,
                item.RequiredBy);
        }

        return TryCreate(entries, out inventory, out problem);
    }

    /// <summary>Enforces strict wire-level JSON rules not enforced by <see cref="JsonSerializer"/>: rejects UTF-8 BOM,
    /// duplicate object keys, non-integer <c>formatVersion</c> tokens, and nesting depth above 8.</summary>
    /// <param name="json">The raw UTF-8 JSON bytes.</param>
    /// <param name="problem">The sanitized diagnostic when validation fails.</param>
    /// <returns><see langword="true"/> when the raw JSON satisfies strict format rules.</returns>
    private static bool _TryValidateStrictJson(ReadOnlySpan<byte> json, [NotNullWhen(false)] out string? problem)
    {
        if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF)
        {
            problem = "The license inventory is not valid JSON: a UTF-8 byte order mark is not allowed.";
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
                        problem = "The license inventory is not valid JSON: formatVersion must be an integer.";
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
                            string safeName = LicenseEntryRules.SanitizeDetail(propertyName, 64);
                            problem = string.Concat(
                                "The license inventory is not valid JSON: duplicate property '", safeName, "'.");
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
            string sanitized = LicenseEntryRules.SanitizeDetail(exception.Message, _MaxJsonDetailScalars);
            problem = string.Concat("The license inventory is not valid JSON: ", sanitized);
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>Whether a raw JSON number token represents an integer (no decimal point or exponent).</summary>
    /// <param name="token">The raw UTF-8 number token bytes.</param>
    /// <returns><see langword="true"/> when every byte is an ASCII digit (with optional leading <c>-</c>).</returns>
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

    /// <summary>Reads at most <paramref name="maxBytes"/> bytes (plus one probe byte for overflow) into a pooled
    /// buffer.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="maxBytes">The most bytes accepted.</param>
    /// <param name="pool">Supplies the scratch buffer. Its ownership transfers to the caller on success.</param>
    /// <param name="rented">The pooled buffer when the method returns <see langword="true"/>; the caller returns
    /// it.</param>
    /// <param name="length">The bytes read.</param>
    /// <returns><see langword="false"/> when the stream holds more than <paramref name="maxBytes"/> bytes (or exceeds
    /// <see cref="Array.MaxLength"/>); the buffer is then returned already.</returns>
    private static bool _TryReadBounded(Stream stream, long maxBytes, ArrayPool<byte> pool,
        [NotNullWhen(true)] out byte[]? rented, out int length)
    {
        if (stream.CanSeek && stream.Length - stream.Position > maxBytes)
        {
            rented = null;
            length = 0;
            return false;
        }

        // Overflow: maxBytes may be long.MaxValue; the cap is computed without adding to it.
        int capacity = maxBytes >= Array.MaxLength
            ? Array.MaxLength
            : (int)(maxBytes + 1);
        int size = stream.CanSeek
            ? (int)Math.Min(capacity, Math.Max(1L, stream.Length - stream.Position + 1))
            : Math.Min(capacity, 81_920);
        byte[] buffer = pool.Rent(size);
        int read = 0;
        try
        {
            while (true)
            {
                if (read == capacity)
                {
                    if (capacity == Array.MaxLength && maxBytes >= Array.MaxLength && stream.ReadByte() == -1)
                    {
                        break;
                    }

                    pool.Return(buffer);
                    rented = null;
                    length = 0;
                    return false;
                }

                if (read == buffer.Length)
                {
                    byte[] larger = pool.Rent((int)Math.Min(capacity, (long)buffer.Length * 2));
                    buffer.AsSpan(0, read).CopyTo(larger);
                    pool.Return(buffer);
                    buffer = larger;
                }

                int count = stream.Read(buffer, read, Math.Min(buffer.Length - read, capacity - read));
                if (count == 0)
                {
                    break;
                }

                read += count;
                if (read > maxBytes)
                {
                    pool.Return(buffer);
                    rented = null;
                    length = 0;
                    return false;
                }
            }
        }
        catch
        {
            pool.Return(buffer);
            throw;
        }

        rented = buffer;
        length = read;
        return true;
    }

    #endregion

    #region Writing

    /// <summary>Writes the JSON form (format version 1) as UTF-8; byte-identical for equal inventories.</summary>
    /// <param name="utf8Json">The target; written at its position; not disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    public void Write(Stream utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        LicenseEntryDocument[] documents = new LicenseEntryDocument[Entries.Count];
        for (int index = 0; index < documents.Length; index++)
        {
            LicenseEntry entry = Entries[index];
            documents[index] = new LicenseEntryDocument(
                entry.Kind,
                entry.Name,
                entry.Version,
                entry.License,
                entry.Holder,
                entry.Text,
                entry.Link,
                entry.RequiredBy);
        }

        JsonSerializer.Serialize(utf8Json, new LicenseInventoryDocument(FormatVersion, documents),
            LicenseJsonContext.Default.LicenseInventoryDocument);
    }

    /// <summary>Formats the complete inventory as deterministic UTF-8 LF plain text suitable for a shipped
    /// <see cref="NoticesFileName"/> file or CLI output.</summary>
    /// <returns>The formatted notices document with LF (<c>\n</c>) line endings.</returns>
    public string FormatNoticesText()
    {
        using StringWriter writer = new(CultureInfo.InvariantCulture) { NewLine = "\n" };
        _WriteNoticesText(writer);
        return writer.ToString();
    }

    /// <summary>Writes the complete inventory as deterministic UTF-8 (without BOM) LF plain text suitable for a
    /// shipped <see cref="NoticesFileName"/> file.</summary>
    /// <param name="utf8Text">The destination stream; written at its current position and left open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Text"/> is <see langword="null"/>.</exception>
    public void WriteNoticesText(Stream utf8Text)
    {
        ArgumentNullException.ThrowIfNull(utf8Text);
        using StreamWriter writer = new(
            utf8Text,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 16_384,
            leaveOpen: true)
        {
            NewLine = "\n",
        };
        _WriteNoticesText(writer);
        writer.Flush();
    }

    /// <summary>Writes the canonical header and every entry in canonical inventory order using LF line
    /// endings.</summary>
    /// <param name="writer">The destination writer configured with <c>\n</c> line endings.</param>
    private void _WriteNoticesText(TextWriter writer)
    {
        string hash = LicenseHash.Compute(Entries);
        writer.WriteLine("THIRD-PARTY SOFTWARE NOTICES AND LICENSES");
        writer.Write("Inventory hash: sha256 ");
        writer.WriteLine(hash);
        writer.Write("Entries: ");
        writer.WriteLine(Entries.Count.ToString(CultureInfo.InvariantCulture));

        foreach (LicenseEntry entry in Entries)
        {
            writer.WriteLine();
            writer.WriteLine("================================================================================");
            writer.Write(entry.Name);
            writer.Write(' ');
            writer.Write(entry.Version);
            writer.Write(" (");
            writer.Write(LicenseHash.KindName(entry.Kind));
            writer.WriteLine(')');
            writer.Write("License: ");
            writer.WriteLine(entry.License);
            writer.Write("Copyright: ");
            writer.WriteLine(entry.Holder);
            if (entry.Link is not null)
            {
                writer.Write("Link: ");
                writer.WriteLine(entry.Link);
            }

            if (entry.RequiredBy is not null)
            {
                writer.Write("Required by: ");
                writer.WriteLine(entry.RequiredBy);
            }

            writer.WriteLine("--------------------------------------------------------------------------------");
            writer.WriteLine(LicenseHash.NormalizeText(entry.Text));
        }
    }

    #endregion
}
