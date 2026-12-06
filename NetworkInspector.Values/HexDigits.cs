// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>
/// Hexadecimal digit writer and format-specifier reader shared by <see cref="MacAddress"/>, <see cref="Eui64"/>,
/// <see cref="Uuid"/>, and <see cref="IPv6Address"/>; <see cref="IPv4Address"/> and <see cref="Timestamp"/> use its
/// refusal of a specifier. One table lookup per digit, no allocation. Thread safety: stateless.
/// </summary>
internal static class HexDigits
{
    // The digit tables as spans over the assembly's read-only data: the lookup replaces a branch per digit. Upper case
    // is
    // the default and the text the value types have always produced (the oracle exports lock it in); lower case is the
    // opt-in. The table is chosen once per formatted value, not once per digit, so the choice costs one comparison.
    /// <summary>The upper-case digit table, the default.</summary>
    private static ReadOnlySpan<char> _Upper => "0123456789ABCDEF";

    /// <summary>The lower-case digit table.</summary>
    private static ReadOnlySpan<char> _Lower => "0123456789abcdef";

    /// <summary>Returns the digit table of <paramref name="hexCase"/>.</summary>
    /// <param name="hexCase">The letter case; any value other than <see cref="HexCase.Lower"/> gives upper
    /// case.</param>
    /// <returns>The 16 digits <c>0</c> to <c>F</c> in that case, from the assembly's read-only data.</returns>
    internal static ReadOnlySpan<char> Table(HexCase hexCase) =>
        hexCase == HexCase.Lower
            ? _Lower
            : _Upper;

    /// <summary>
    /// Reads the letter case from a format specifier: empty and <c>X</c> mean <see cref="HexCase.Upper"/>, <c>x</c>
    /// means
    /// <see cref="HexCase.Lower"/>.
    /// </summary>
    /// <param name="format">The format specifier of <c>TryFormat</c> or <c>ToString</c>; empty selects the
    /// default.</param>
    /// <returns>The letter case the specifier selects.</returns>
    /// <exception cref="FormatException">The specifier is neither empty, <c>X</c> nor <c>x</c>. Failing loudly beats
    /// silently ignoring a specifier the caller believes has an effect (for example <c>"D"</c> or <c>"N"</c> of a
    /// GUID).</exception>
    internal static HexCase ParseCase(ReadOnlySpan<char> format)
    {
        if (format.IsEmpty || format is "X")
        {
            return HexCase.Upper;
        }

        if (format is "x")
        {
            return HexCase.Lower;
        }

        throw new FormatException("The format specifier must be empty, \"X\" (upper case) or \"x\" (lower case).");
    }

    /// <summary>The whitespace a parser ignores around its text: space, tab, carriage return, line feed.</summary>
    /// <remarks>
    /// Every <c>TryParse</c> of the value types trims this set first; whitespace inside the text stays refused.
    /// Sync: NetworkInspector.Limits/LimitDefinition.cs TryParseShape and
    /// NetworkInspector.Limits/Utility/TableUnit.cs TryParse (trim the same set around a limit value).
    /// </remarks>
    internal static ReadOnlySpan<char> Surrounding => " \t\r\n";

    /// <summary>Refuses every format specifier of a type that has no text options.</summary>
    /// <param name="format">The specifier of <c>TryFormat</c> or <c>ToString</c>; only empty is accepted.</param>
    /// <param name="subject">The value type with its article, for the message (<c>An IPv4 address</c>).</param>
    /// <exception cref="FormatException">The specifier is not empty: the type has no options, and an ignored one would
    /// mislead.</exception>
    /// <remarks>Same rule as <see cref="ParseCase"/>: a specifier that would have no effect is never ignored
    /// silently.</remarks>
    internal static void RequireNoOptions(ReadOnlySpan<char> format, string subject)
    {
        if (!format.IsEmpty)
        {
            throw new FormatException(Invariant($"{subject} has no format options; the format specifier must be empty."));
        }
    }

    /// <summary>Writes the two hex digits of the low byte of <paramref name="value"/> at
    /// <paramref name="offset"/>.</summary>
    /// <param name="destination">Target buffer.</param>
    /// <param name="offset">Index of the first digit.</param>
    /// <param name="value">Value whose low byte is written; the higher bits are ignored on purpose.</param>
    /// <param name="table">Digit table from <see cref="Table"/>.</param>
    /// <remarks>The caller guarantees <c>offset + 2 &lt;= destination.Length</c>; the indexers throw
    /// otherwise.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WritePair(Span<char> destination, int offset, int value, ReadOnlySpan<char> table)
    {
        destination[offset] = table[(value >> 4) & 0x0F];
        destination[offset + 1] = table[value & 0x0F];
    }
}
