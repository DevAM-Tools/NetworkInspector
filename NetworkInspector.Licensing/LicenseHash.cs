// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>
/// The SHA-256 hash of a set of license entries over the six facts a person accepts: kind, name, version, license,
/// holder, and normalized text. Link and required-by do not count; order, line ends, and trailing white space do not
/// change it. Stateless; thread-safe.
/// </summary>
/// <remarks>
/// Each fact is framed by its UTF-8 byte count as 4 bytes little-endian, so ("ab", "c") and ("a", "bc") differ.
/// Sync: docs/architecture.md § Licensing (hash form).
/// </remarks>
/// <seealso cref="LicenseInventory"/>
public static class LicenseHash
{
    #region Hash

    /// <summary>The length of a hash in hexadecimal characters.</summary>
    private const int _HexLength = 64;

    /// <summary>Computes the hash of the set of entries.</summary>
    /// <param name="entries">The entries; none null; none with null required facts; any order; entries with equal six
    /// facts count once.</param>
    /// <returns>64 lowercase hexadecimal characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> or an element is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An entry has a <see langword="null"/> required fact.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An entry has an undefined
    /// <see cref="LicenseEntryKind"/>.</exception>
    /// <remarks>Cost: O(n log n) for the sort plus one pass over every fact; a cold path (once per start or
    /// acceptance).</remarks>
    public static string Compute(IEnumerable<LicenseEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // Only the six accepted facts take part; the text is normalized first.
        List<HashFacts> facts = [];
        foreach (LicenseEntry? entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(entries));
            if (entry.Name is null
                || entry.Version is null
                || entry.License is null
                || entry.Holder is null
                || entry.Text is null)
            {
                throw new ArgumentException("An entry has a null required fact.", nameof(entries));
            }

            facts.Add(new HashFacts(
                KindName(entry.Kind),
                entry.Name,
                entry.Version,
                entry.License,
                entry.Holder,
                NormalizeText(entry.Text)));
        }

        // A set: sorted in UTF-8 scalar order by kind, name, version, license, holder, text; equal facts once.
        facts.Sort(HashFacts.Compare);
        using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        HashFacts? previous = null;
        foreach (HashFacts item in facts)
        {
            if (previous == item)
            {
                continue;
            }

            _Append(sha, item.Kind);
            _Append(sha, item.Name);
            _Append(sha, item.Version);
            _Append(sha, item.License);
            _Append(sha, item.Holder);
            _Append(sha, item.Text);
            previous = item;
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>Whether <paramref name="hash"/> is 64 lowercase ASCII hexadecimal characters.</summary>
    /// <param name="hash">The candidate hash text.</param>
    /// <returns><see langword="true"/> when <paramref name="hash"/> is a valid canonical hash.</returns>
    public static bool IsValid([NotNullWhen(true)] string? hash) =>
        hash is not null && hash.Length == _HexLength && _IsLowerHex(hash);

    /// <summary>Formats the short form people compare: <c>sha256 9c41…e07b</c> (the first and the last four
    /// characters).</summary>
    /// <param name="hash">The candidate hash text.</param>
    /// <param name="formatted">The short form when <paramref name="hash"/> is valid; otherwise
    /// <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="hash"/> is valid.</returns>
    public static bool TryFormatShort(string? hash, [NotNullWhen(true)] out string? formatted)
    {
        if (!IsValid(hash))
        {
            formatted = null;
            return false;
        }

        formatted = string.Concat("sha256 ", hash.AsSpan(0, 4), "…", hash.AsSpan(_HexLength - 4, 4));
        return true;
    }

    /// <summary>The short form people compare: <c>sha256 9c41…e07b</c> (the first and the last four
    /// characters).</summary>
    /// <param name="hash">64 lowercase hexadecimal characters.</param>
    /// <returns>The short form.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hash"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hash"/> is not 64 lowercase hexadecimal characters
    /// ("A license hash has 64 lowercase hexadecimal characters.").</exception>
    public static string Short(string hash)
    {
        ArgumentNullException.ThrowIfNull(hash);
        return TryFormatShort(hash, out string? formatted)
            ? formatted
            : throw new ArgumentException("A license hash has 64 lowercase hexadecimal characters.", nameof(hash));
    }

    /// <summary>Whether every character is 0–9 or a–f.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for lowercase hexadecimal only.</returns>
    private static bool _IsLowerHex(string value)
    {
        foreach (char character in value)
        {
            if (!char.IsAsciiDigit(character) && character is not (>= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region Normalization

    /// <summary>
    /// The text as it is hashed: CRLF and CR become LF; spaces and tabs at the end of each line are removed; empty
    /// lines at the end are removed (no final line end). Leading white space and inner empty lines stay.
    /// </summary>
    /// <param name="text">The license text.</param>
    /// <returns>The normalized text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string NormalizeText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // One pass over the lines: each line without its trailing blanks, joined by LF.
        StringBuilder builder = new(text.Length);
        ReadOnlySpan<char> rest = text;
        while (true)
        {
            int end = rest.IndexOfAny('\r', '\n');
            ReadOnlySpan<char> line = end < 0
                ? rest
                : rest[..end];
            _ = builder.Append(line.TrimEnd(" \t"));
            if (end < 0)
            {
                break;
            }

            _ = builder.Append('\n');
            int next = rest[end] == '\r' && end + 1 < rest.Length && rest[end + 1] == '\n'
                ? end + 2
                : end + 1;
            rest = rest[next..];
        }

        // Trailing empty lines and the final line end do not count.
        int length = builder.Length;
        while (length > 0 && builder[length - 1] == '\n')
        {
            length--;
        }

        return builder.ToString(0, length);
    }

    /// <summary>
    /// The camelCase wire name of a kind, as the JSON format writes it.
    /// Sync: the JsonStringEnumMemberName attributes of <see cref="LicenseEntryKind"/>.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The camelCase wire name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
    public static string KindName(LicenseEntryKind kind) => kind switch
    {
        LicenseEntryKind.Application => "application",
        LicenseEntryKind.Component => "component",
        LicenseEntryKind.Runtime => "runtime",
        LicenseEntryKind.Asset => "asset",
        LicenseEntryKind.Plugin => "plugin",
        LicenseEntryKind.PluginDependency => "pluginDependency",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown license entry kind."),
    };

    #endregion

    #region Framing

    /// <summary>Appends one framed value: its UTF-8 byte count (4 bytes, little-endian), then its bytes from a pooled
    /// buffer.</summary>
    /// <param name="sha">The running hash.</param>
    /// <param name="value">The fact.</param>
    private static void _Append(IncrementalHash sha, string value)
    {
        int byteCount = Encoding.UTF8.GetByteCount(value);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, byteCount);
        sha.AppendData(length);

        // Perf: a pooled buffer instead of a new array per fact; texts can be tens of kilobytes.
        byte[] rented = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            int written = Encoding.UTF8.GetBytes(value, rented);
            sha.AppendData(rented, 0, written);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>The six hashed facts of one entry.</summary>
    /// <param name="Kind">The camelCase kind name.</param>
    /// <param name="Name">The name.</param>
    /// <param name="Version">The version.</param>
    /// <param name="License">The license expression.</param>
    /// <param name="Holder">The holder line.</param>
    /// <param name="Text">The normalized text.</param>
    private readonly record struct HashFacts(string Kind, string Name, string Version, string License, string Holder,
        string Text)
    {
        /// <summary>UTF-8 scalar order by kind, name, version, license, holder, text.</summary>
        /// <param name="left">The first facts.</param>
        /// <param name="right">The second facts.</param>
        /// <returns>Negative, zero, or positive.</returns>
        internal static int Compare(HashFacts left, HashFacts right)
        {
            int result = LicenseEntryRules.CompareUtf8Ordinal(left.Kind, right.Kind);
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
            return result != 0
                ? result
                : LicenseEntryRules.CompareUtf8Ordinal(left.Text, right.Text);
        }
    }

    #endregion
}
