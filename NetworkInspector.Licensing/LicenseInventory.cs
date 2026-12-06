// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>
/// A set of license entries in one fixed order: ordinal by kind name, name, version, license, holder, text, link,
/// required-by
/// (null first), each equal entry once. Immutable; thread-safe.
/// </summary>
/// <remarks>
/// Architecture: docs/architecture.md § Licensing. The fixed order makes <see cref="Write"/> byte-identical for equal
/// sets, so
/// a build's output is deterministic.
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

    /// <summary>The JSON format this version writes and reads.</summary>
    public const int FormatVersion = 1;

    #endregion

    #region Construction

    /// <summary>An inventory without entries.</summary>
    public static LicenseInventory Empty { get; } = new([]);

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
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Entry {index}: {problem}"), nameof(
                    entries));
            }

            sorted.Add(entry);
        }

        sorted.Sort(_Compare);
        Entries = Array.AsReadOnly(_WithoutDuplicates(sorted));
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
        return new LicenseInventory([.. Entries, .. other.Entries]);
    }

    /// <summary>The fixed order: kind name, name, version, license, holder, text, link, required-by; ordinal; null
    /// first.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns>Negative, zero, or positive.</returns>
    private static int _Compare(LicenseEntry left, LicenseEntry right)
    {
        int result = string.CompareOrdinal(LicenseHash.KindName(left.Kind), LicenseHash.KindName(right.Kind));
        result = result != 0
            ? result
            : string.CompareOrdinal(left.Name, right.Name);
        result = result != 0
            ? result
            : string.CompareOrdinal(left.Version, right.Version);
        result = result != 0
            ? result
            : string.CompareOrdinal(left.License, right.License);
        result = result != 0
            ? result
            : string.CompareOrdinal(left.Holder, right.Holder);
        result = result != 0
            ? result
            : string.CompareOrdinal(left.Text, right.Text);

        // string.CompareOrdinal orders null before every string, which is the "null first" rule.
        result = result != 0
            ? result
            : string.CompareOrdinal(left.Link, right.Link);
        return result != 0
            ? result
            : string.CompareOrdinal(left.RequiredBy, right.RequiredBy);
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
    /// one extra byte to detect overflow.
    /// The caller passes its limit (the base: <c>licenses.inventorySize</c>
    /// for the application, <c>plugins.metadataSize</c> for a plugin).</param>
    /// <param name="inventory">The inventory when the method returns <see langword="true"/>.</param>
    /// <param name="problem">One English sentence when it returns <see langword="false"/>:
    /// <c>The license inventory is larger than {maxBytes} bytes.</c>,
    /// <c>The license inventory is not valid JSON: {reader message}</c> (the reader message may quote a member name:
    /// untrusted),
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
        // is read into a pooled
        // buffer of at most maxBytes + 1 bytes, and the one byte beyond the bound refuses it. Never truncated.
        if (!TryReadBounded(utf8Json, maxBytes, ArrayPool<byte>.Shared, out byte[]? rented, out int length))
        {
            inventory = null;
            problem = string.Create(CultureInfo.InvariantCulture, $"The license inventory is larger than {maxBytes} bytes.");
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
        using Stream? stream = assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            inventory = null;
            problem = string.Create(CultureInfo.InvariantCulture, $"The assembly {assembly.GetName().Name} has no embedded license inventory.");
            return false;
        }

        return TryRead(stream, maxBytes, out inventory, out problem);
    }

    /// <summary>
    /// Deserializes and validates. A <see cref="JsonException"/> (the only exception the reader throws for content)
    /// becomes the
    /// "not valid JSON" problem; then the format version, then each entry by
    /// <see cref="LicenseEntryRules.TryValidate"/>.
    /// </summary>
    /// <param name="json">The UTF-8 bytes.</param>
    /// <param name="inventory">The inventory when the method returns <see langword="true"/>.</param>
    /// <param name="problem">The problem when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a valid document.</returns>
    private static bool _TryParse(ReadOnlySpan<byte> json,
        [NotNullWhen(true)] out LicenseInventory? inventory, [NotNullWhen(false)] out string? problem)
    {
        inventory = null;
        LicenseInventoryDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, LicenseJsonContext.Default.LicenseInventoryDocument);
        }
        catch (JsonException exception)
        {
            // Trust boundary: the reader's message names the place in the document (path, line, byte) and may quote a
            // member name
            // of the document; callers show the problem as untrusted text, as they do every fact of an inventory.
            problem = string.Concat("The license inventory is not valid JSON: ", exception.Message);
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

        // Each entry by the same rules as the constructor, so the problem names the entry instead of throwing.
        LicenseEntry[] entries = new LicenseEntry[document.Entries.Count];
        for (int index = 0; index < entries.Length; index++)
        {
            if (document.Entries[index] is not { } item)
            {
                problem = string.Create(CultureInfo.InvariantCulture, $"Entry {index}: an entry is required.");
                return false;
            }

            LicenseEntry entry = new(item.Kind, item.Name, item.Version, item.License, item.Holder, item.Text, item
                .Link, item.RequiredBy);
            if (!LicenseEntryRules.TryValidate(entry, out string? rule))
            {
                problem = string.Create(CultureInfo.InvariantCulture, $"Entry {index}: {rule}");
                return false;
            }

            entries[index] = entry;
        }

        inventory = new LicenseInventory(entries);
        problem = null;
        return true;
    }

    /// <summary>Reads at most <paramref name="maxBytes"/> + 1 bytes into a pooled buffer.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="maxBytes">The most bytes accepted.</param>
    /// <param name="rented">The pooled buffer when the method returns <see langword="true"/>; the caller returns
    /// it.</param>
    /// <param name="length">The bytes read.</param>
    /// <returns><see langword="false"/> when the stream holds more than <paramref name="maxBytes"/> bytes (the buffer
    /// is then returned already).</returns>
    /// <remarks>
    /// A seekable stream with <c>Length - Position</c> above the bound is refused without reading. The buffer is
    /// <c>Math.Min(maxBytes + 1, Array.MaxLength)</c> bytes: one JSON span cannot be larger than one array, so a bound
    /// above it is
    /// the array bound (FACT of the runtime). The loop reads until 0 or until the buffer is full; full means one byte
    /// too many.
    /// </remarks>
    /// <param name="pool">Supplies the scratch buffer. Its ownership transfers to the caller on success.</param>
    internal static bool TryReadBounded(Stream stream, long maxBytes, ArrayPool<byte> pool, [NotNullWhen(
        true)] out byte[]? rented, out int length)
    {
        // A seekable stream tells its size: refuse before reading anything.
        if (stream.CanSeek && stream.Length - stream.Position > maxBytes)
        {
            rented = null;
            length = 0;
            return false;
        }

        // Overflow: maxBytes may be long.MaxValue; the cap is computed without adding to it.
        long capacity = maxBytes >= Array.MaxLength
            ? Array.MaxLength
            : maxBytes + 1;
        int size = stream.CanSeek
            ? (int)Math.Min(capacity, Math.Max(1, stream.Length - stream.Position + 1))
            : (int)Math.Min(capacity, 81_920);
        byte[] buffer = pool.Rent(size);
        int read = 0;
        try
        {
            while (true)
            {
                if (read == buffer.Length)
                {
                    // Grow the pooled buffer up to the cap; a non-seekable stream does not tell its size in advance.
                    if (buffer.Length >= capacity)
                    {
                        pool.Return(buffer);
                        rented = null;
                        length = 0;
                        return false;
                    }

                    byte[] larger = pool.Rent((int)Math.Min(capacity, (long)buffer.Length * 2));
                    buffer.AsSpan(0, read).CopyTo(larger);
                    pool.Return(buffer);
                    buffer = larger;
                }

                int count = stream.Read(buffer, read, (int)Math.Min(buffer.Length - read, capacity - read));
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
                entry.Kind, entry.Name, entry.Version, entry.License, entry.Holder, entry.Text, entry.Link, entry
                    .RequiredBy);
        }

        JsonSerializer.Serialize(utf8Json, new LicenseInventoryDocument(FormatVersion, documents), LicenseJsonContext
            .Default.LicenseInventoryDocument);
    }

    #endregion
}
