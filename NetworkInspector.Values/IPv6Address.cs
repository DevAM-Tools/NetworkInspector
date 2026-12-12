// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>128-bit IPv6 address stored as two <see cref="ulong"/> fields.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct IPv6Address
        : IEquatable<IPv6Address>, IComparable<IPv6Address>, IComparable,
      ISpanFormattable, IUtf8SpanFormattable,
      ISpanParsable<IPv6Address>, IParsable<IPv6Address>
{
    #region Constants

    /// <summary>Maximum formatted length: "XXXX:XXXX:XXXX:XXXX:XXXX:XXXX:XXXX:XXXX" = 39 characters.</summary>
    public const int MaxFormattedLength = 39;

    #endregion

    #region Constructor

    /// <summary>Creates an <see cref="IPv6Address"/> from two 64-bit halves.</summary>
    /// <param name="high">Bits 127..64: the first 8 bytes on the wire, most significant first.</param>
    /// <param name="low">Bits 63..0: the last 8 bytes on the wire, most significant first.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv6Address(ulong high, ulong low)
    {
        High = high;
        Low = low;
    }

    /// <summary>Creates an <see cref="IPv6Address"/> from its 128-bit value; the most significant byte is the first
    /// byte on the wire.</summary>
    /// <param name="value">The 128-bit value.</param>
    public IPv6Address(UInt128 value)
        // The casts keep 64 bits each on purpose: the upper and the lower half of the value.
        : this(unchecked((ulong)(value >> 64)), unchecked((ulong)value))
    {
    }

    #endregion

    #region Properties

    /// <summary>The upper 64 bits (bits 127..64).</summary>
    public ulong High { get; }
    /// <summary>The lower 64 bits (bits 63..0).</summary>
    public ulong Low { get; }

    /// <summary>The 128-bit value; <see cref="High"/> holds its upper 64 bits.</summary>
    public UInt128 RawValue => new(High, Low);

    #endregion

    #region Classification

    /// <summary>True if this is the loopback address (::1).</summary>
    public bool IsLoopback
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => High == 0 && Low == 1;
    }
    /// <summary>True if this is a multicast address (ff00::/8).</summary>
    public bool IsMulticast
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (High >> 56) == 0xFF;
    }
    /// <summary>True if this is a link-local address (fe80::/10).</summary>
    public bool IsLinkLocal
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (High >> 54) == (0xFE80UL >> 6);
    }
    /// <summary>True if this is a unique local address (fc00::/7).</summary>
    public bool IsUniqueLocal
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (High >> 57) == (0xFC00UL >> 9);
    }
    /// <summary>True if this is the unspecified address (::).</summary>
    public bool IsUnspecified
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => High == 0 && Low == 0;
    }
    /// <summary>True if all 128 bits are zero; the same as <see cref="IsUnspecified"/>.</summary>
    public bool IsZero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IsUnspecified;
    }
    /// <summary>True if this is an IPv4-mapped address (::ffff:x.x.x.x).</summary>
    public bool IsIPv4Mapped
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => High == 0 && (Low >> 32) == 0xFFFF;
    }

    #endregion

    #region Factory Methods

    /// <summary>Creates an IPv6 address from a 16-byte big-endian span.</summary>
    /// <param name="bytes">At least 16 bytes in network order; further bytes are ignored.</param>
    /// <param name="address">The address when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when fewer than 16 bytes are available.</returns>
    public static bool TryFromBytes(ReadOnlySpan<byte> bytes, out IPv6Address address)
    {
        if (bytes.Length < 16)
        {
            address = default;
            return false;
        }

        ulong high = BinaryPrimitives.ReadUInt64BigEndian(bytes);
        ulong low = BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]);
        address = new IPv6Address(high, low);
        return true;
    }

    /// <summary>Creates an IPv6 address from a 16-byte big-endian span.</summary>
    /// <param name="bytes">At least 16 bytes in network order; further bytes are ignored.</param>
    /// <returns>The address.</returns>
    /// <exception cref="ArgumentException">Fewer than 16 bytes are available.</exception>
    public static IPv6Address FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (!TryFromBytes(bytes, out IPv6Address address))
        {
            throw new ArgumentException("IPv6 address requires at least 16 bytes.", nameof(bytes));
        }

        return address;
    }

    /// <summary>
    /// Parses an IPv6 address in the colon-hex notation of RFC 4291 § 2.2: eight groups of one to four hex digits, or
    /// fewer with
    /// one <c>::</c> for one or more zero groups, in either letter case. The dotted IPv4 tail and a zone index
    /// (<c>%eth0</c>)
    /// are refused. Space, tab, CR, and LF around the text are ignored.
    /// </summary>
    /// <param name="text">Input to parse.</param>
    /// <param name="result">The parsed address when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; <see langword="false"/> for any malformed input.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out IPv6Address result)
    {
        // Whitespace around a value is never significant; inside it the text stays refused.
        text = text.Trim(HexDigits.Surrounding);
        result = default;

        // Perf: the full grammar (eight 4-digit hex groups + 7 colons) is at most 39 chars;
        // reject impossible lengths before scanning.
        if (text.Length > MaxFormattedLength)
        {
            return false;
        }

        // Locate a '::' expansion, if present.
        int colonColon = -1;
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (text[i] == ':' && text[i + 1] == ':')
            {
                if (colonColon >= 0) { return false; } // only one '::' allowed
                colonColon = i;
            }
        }

        Span<ushort> groups = stackalloc ushort[8];
        int groupsFilled;

        if (colonColon < 0)
        {
            // No '::' — must have exactly 8 colon-separated groups
            groupsFilled = _ParseGroups(text, groups);
            if (groupsFilled != 8) { return false; }
        }
        else
        {
            // Split on '::'
            ReadOnlySpan<char> left = text[..colonColon];
            ReadOnlySpan<char> right = colonColon + 2 < text.Length
                ? text[(colonColon + 2)..]
                : ReadOnlySpan<char>.Empty;

            Span<ushort> leftGroups = stackalloc ushort[8];
            Span<ushort> rightGroups = stackalloc ushort[8];

            int leftCount = left.IsEmpty ? 0 : _ParseGroups(left, leftGroups);
            int rightCount = right.IsEmpty ? 0 : _ParseGroups(right, rightGroups);

            if (leftCount < 0 || rightCount < 0) { return false; }
            if (leftCount + rightCount > 7) { return false; } // at least one zero group needed

            for (int i = 0; i < leftCount; i++) { groups[i] = leftGroups[i]; }
            // Explicitly clear the compressed gap so correctness does not rely on implicit stack zeroing.
            groups.Slice(leftCount, 8 - leftCount - rightCount).Clear();
            for (int i = 0; i < rightCount; i++) { groups[8 - rightCount + i] = rightGroups[i]; }
            groupsFilled = 8;
        }

        ulong high = ((ulong)groups[0] << 48) | ((ulong)groups[1] << 32) |
                     ((ulong)groups[2] << 16) | groups[3];
        ulong low = ((ulong)groups[4] << 48) | ((ulong)groups[5] << 32) |
                    ((ulong)groups[6] << 16) | groups[7];
        result = new IPv6Address(high, low);
        return true;
    }

    #endregion

    #region ISpanParsable / IParsable

    /// <inheritdoc/>
    static bool ISpanParsable<IPv6Address>.TryParse(
        ReadOnlySpan<char> s, IFormatProvider? provider, out IPv6Address result)
        => TryParse(s, out result);

    /// <inheritdoc/>
    static IPv6Address ISpanParsable<IPv6Address>.Parse(
        ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (!TryParse(s, out IPv6Address result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid IPv6 address."));
        }
        return result;
    }

    /// <inheritdoc/>
    static bool IParsable<IPv6Address>.TryParse(
        string? s, IFormatProvider? provider, out IPv6Address result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    /// <inheritdoc/>
    static IPv6Address IParsable<IPv6Address>.Parse(
        string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!TryParse(s.AsSpan(), out IPv6Address result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid IPv6 address."));
        }
        return result;
    }

    #endregion

    #region Binary Serialization

    /// <summary>Writes the 16-byte big-endian form into the destination span.</summary>
    /// <param name="destination">Target buffer of at least 16 bytes.</param>
    /// <returns>16; 0 when <paramref name="destination"/> is shorter, and nothing is written then.</returns>
    public int ToBytes(Span<byte> destination)
    {
        if (destination.Length < 16)
        {
            return 0;
        }
        BinaryPrimitives.WriteUInt64BigEndian(destination, High);
        BinaryPrimitives.WriteUInt64BigEndian(destination[8..], Low);
        return 16;
    }

    /// <summary>Returns a new 16-byte array with the big-endian representation.</summary>
    /// <returns>The 16 bytes; allocates the array.</returns>
    public byte[] ToBytesArray()
    {
        byte[] result = new byte[16];
        ToBytes(result);
        return result;
    }

    #endregion

    #region Binary Write

    /// <summary>
    /// Writes the 16-byte network-order form; <see langword="false"/> and 0 when the destination is shorter.
    /// A plain method (no interface) because every caller names the concrete type. The FrameBuilder headers call
    /// <see cref="ToBytes"/> on their exact-size slice instead, which needs no second length check.
    /// </summary>
    /// <param name="destination">Target buffer of at least 16 bytes.</param>
    /// <param name="bytesWritten">16 when the method returns <see langword="true"/>; 0 otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="destination"/> is shorter than 16 bytes; nothing is
    /// written then.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWrite(Span<byte> destination, out int bytesWritten)
    {
        if (destination.Length < 16)
        {
            bytesWritten = 0;
            return false;
        }
        bytesWritten = ToBytes(destination);
        return true;
    }

    /// <summary>
    /// Writes the 8 groups of 16-bit values into the destination span.
    /// </summary>
    /// <param name="groups">Destination span, must have length &gt;= 8.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="groups"/> is too small.</exception>
    public void GetGroups(Span<ushort> groups)
    {
        if (!TryGetGroups(groups))
        {
            throw new ArgumentException("Destination span must have at least 8 elements.", nameof(groups));
        }
    }

    /// <summary>
    /// Writes the 8 groups of 16-bit values into the destination span.
    /// Returns <see langword="false"/> without throwing when the span is too small.
    /// </summary>
    /// <param name="groups">Destination span; must have length &gt;= 8.</param>
    /// <returns><see langword="true"/> if the groups were written; <see langword="false"/> when the span is too
    /// small.</returns>
    public bool TryGetGroups(Span<ushort> groups)
    {
        if (groups.Length < 8) { return false; }
        groups[0] = (ushort)(High >> 48);
        groups[1] = (ushort)(High >> 32);
        groups[2] = (ushort)(High >> 16);
        groups[3] = (ushort)High;
        groups[4] = (ushort)(Low >> 48);
        groups[5] = (ushort)(Low >> 32);
        groups[6] = (ushort)(Low >> 16);
        groups[7] = (ushort)Low;
        return true;
    }

    #endregion

    #region ISpanFormattable

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination, out int charsWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        // The specifier is read before anything is written, so an invalid one fails even when the buffer is too small.
        ReadOnlySpan<char> hex = HexDigits.Table(HexDigits.ParseCase(format));

        // One split and one zero-run search serve both the length check and the text. Perf: TryGetStringSize would
        // split
        // and search a second time; the format is per field on the export path. The longest run of zero groups is the
        // one
        // written as "::" (RFC 5952 section 4.2.3).
        Span<ushort> groups = stackalloc ushort[8];
        GetGroups(groups);
        _FindLongestZeroRun(groups, out int bestStart, out int bestLen);
        int needed = _TextLength(groups, bestStart, bestLen);
        if (destination.Length < needed)
        {
            charsWritten = 0;
            return false;
        }

        int pos = 0;
        for (int i = 0; i < 8;)
        {
            if (i == bestStart)
            {
                // Always write "::" for zero-group compression (RFC 5952 section 4.2.3)
                destination[pos++] = ':';
                destination[pos++] = ':';
                i += bestLen;
                continue;
            }
            // Separator colon between groups, but not before the first group
            // and not directly after "::" (which already ends with ':')
            if (i > 0 && !(bestStart >= 0 && i == bestStart + bestLen))
            {
                destination[pos++] = ':';
            }
            pos += _WriteHexGroup(groups[i], destination[pos..], hex);
            i++;
        }
        charsWritten = pos;
        return true;
    }

    #endregion

    #region IUtf8SpanFormattable

    /// <inheritdoc/>
    public bool TryFormat(
        Span<byte> utf8Destination, out int bytesWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        Span<char> chars = stackalloc char[MaxFormattedLength];
        if (!TryFormat(chars, out int written, format, provider))
        {
            bytesWritten = 0;
            return false;
        }
        if (utf8Destination.Length < written)
        {
            bytesWritten = 0;
            return false;
        }
        // All output is ASCII — safe to narrow directly
        for (int i = 0; i < written; i++)
        {
            utf8Destination[i] = (byte)chars[i];
        }
        bytesWritten = written;
        return true;
    }

    #endregion

    #region String Size

    /// <summary>
    /// Character count of the default (compressed) text, exact for this type; lets a caller size a buffer once. Kept
    /// without an interface because every caller names the concrete type.
    /// </summary>
    /// <param name="format">Not read: every specifier the type accepts gives the same length; TryFormat checks
    /// it.</param>
    /// <param name="provider">Not read: the text does not depend on a culture.</param>
    /// <param name="size">The exact character count of the text.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool TryGetStringSize(
        ReadOnlySpan<char> format, IFormatProvider? provider, out int size)
    {
        Span<ushort> groups = stackalloc ushort[8];
        GetGroups(groups);
        _FindLongestZeroRun(groups, out int bestStart, out int bestLen);
        size = _TextLength(groups, bestStart, bestLen);
        return true;
    }

    /// <summary>The exact length of the compressed text for the given groups and zero run.</summary>
    /// <param name="groups">The eight groups.</param>
    /// <param name="bestStart">Start of the run written as <c>::</c>, or -1.</param>
    /// <param name="bestLen">Length of that run.</param>
    /// <returns>The number of characters
    /// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> writes.</returns>
    /// <remarks>
    /// Sync: the walk mirrors the write loop of TryFormat (same separators, same skip of the zero run).
    /// </remarks>
    private static int _TextLength(ReadOnlySpan<ushort> groups, int bestStart, int bestLen)
    {
        int size = 0;
        for (int i = 0; i < 8;)
        {
            if (i == bestStart)
            {
                // "::" is always 2 chars regardless of position
                size += 2;
                i += bestLen;
                continue;
            }
            if (i > 0 && !(bestStart >= 0 && i == bestStart + bestLen))
            {
                size++; // colon separator
            }
            size += _HexGroupLength(groups[i]);
            i++;
        }

        return size;
    }

    #endregion

    #region Convenience Formatting

    /// <summary>Writes the compressed IPv6 address into the destination span.</summary>
    /// <param name="destination">Target buffer; <see cref="MaxFormattedLength"/> characters always suffice.</param>
    /// <param name="hexCase">Letter case of the hex digits; <see cref="HexCase.Upper"/> by default.</param>
    /// <returns>The characters written; 0 when <paramref name="destination"/> is too short, and nothing is written
    /// then.</returns>
    public int FormatInto(Span<char> destination, HexCase hexCase = HexCase.Upper)
    {
        TryFormat(destination, out int written, _Specifier(hexCase), null);
        return written;
    }

    /// <summary>Returns the compressed IPv6 address as a new string.</summary>
    /// <remarks>
    /// Allocates exactly the result string (the text is built on the stack first). Use <see cref="FormatInto"/> or
    /// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> when the caller owns a
    /// buffer.
    /// </remarks>
    /// <param name="hexCase">
    /// Letter case of the hex digits; <see cref="HexCase.Upper"/> by default. The format specifier <c>x</c> of
    /// <c>ToString</c> and of
    /// interpolation selects <see cref="HexCase.Lower"/>.
    /// </param>
    /// <returns>The compressed text, such as <c>2001:DB8::1</c>; 2 to 39 characters.</returns>
    public string Format(HexCase hexCase = HexCase.Upper)
    {
        Span<char> buf = stackalloc char[MaxFormattedLength];
        TryFormat(buf, out int written, _Specifier(hexCase), null);
        return new string(buf[..written]);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider) => Format(HexDigits.ParseCase(format));

    /// <inheritdoc/>
    public override string ToString() => Format();

    /// <summary>Maps a letter case to the format specifier that <see cref="HexDigits.ParseCase"/> reads back.</summary>
    /// <param name="hexCase">The letter case.</param>
    /// <returns><c>x</c> for lower case, <c>X</c> otherwise; literals, so nothing is allocated.</returns>
    private static string _Specifier(HexCase hexCase) =>
        hexCase == HexCase.Lower
            ? "x"
            : "X";

    #endregion

    #region Equality & Comparison

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(IPv6Address other)
    {
        int c = High.CompareTo(other.High);
        if (c != 0)
        {
            return c;
        }

        return Low.CompareTo(other.Low);
    }

    /// <inheritdoc/>
    int IComparable.CompareTo(object? obj)
    {
        if (obj is null) { return 1; }
        if (obj is IPv6Address other) { return CompareTo(other); }
        throw new ArgumentException(Invariant($"Object must be of type {nameof(IPv6Address)}."), nameof(obj));
    }

    #endregion

    #region Operators

    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <(IPv6Address left, IPv6Address right) => left.CompareTo(right) < 0;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >(IPv6Address left, IPv6Address right) => left.CompareTo(right) > 0;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <=(IPv6Address left, IPv6Address right) => left.CompareTo(right) <= 0;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >=(IPv6Address left, IPv6Address right) => left.CompareTo(right) >= 0;

    #endregion

    #region Private Helpers

    /// <summary>Finds the longest run of consecutive zero groups for :: compression.</summary>
    /// <param name="groups">The eight groups.</param>
    /// <param name="bestStart">Index of the first group of the run; -1 when no run of two or more zero groups
    /// exists.</param>
    /// <param name="bestLen">Length of that run; the first of equal runs wins (RFC 5952 § 4.2.3).</param>
    private static void _FindLongestZeroRun(
        ReadOnlySpan<ushort> groups, out int bestStart, out int bestLen)
    {
        bestStart = -1;
        bestLen = 0;
        int curStart = -1;
        int curLen = 0;
        for (int i = 0; i < 8; i++)
        {
            if (groups[i] == 0)
            {
                if (curStart < 0)
                {
                    curStart = i;
                    curLen = 1;
                }
                else
                {
                    curLen++;
                }
                if (curLen > bestLen)
                {
                    bestStart = curStart;
                    bestLen = curLen;
                }
            }
            else
            {
                curStart = -1;
                curLen = 0;
            }
        }
        // RFC 5952 section 4.2.2: don't compress a single zero group
        if (bestLen < 2)
        {
            bestStart = -1;
        }
    }

    /// <summary>Writes one group without leading zeros.</summary>
    /// <param name="value">The group.</param>
    /// <param name="dest">Target with room for 4 characters; the caller checked the whole length first.</param>
    /// <param name="hex">Digit table from <see cref="HexDigits.Table"/>.</param>
    /// <returns>The characters written: 1 to 4.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _WriteHexGroup(ushort value, Span<char> dest, ReadOnlySpan<char> hex)
    {
        if (value >= 0x1000)
        {
            dest[0] = hex[value >> 12];
            dest[1] = hex[(value >> 8) & 0xF];
            dest[2] = hex[(value >> 4) & 0xF];
            dest[3] = hex[value & 0xF];
            return 4;
        }
        if (value >= 0x100)
        {
            dest[0] = hex[(value >> 8) & 0xF];
            dest[1] = hex[(value >> 4) & 0xF];
            dest[2] = hex[value & 0xF];
            return 3;
        }
        if (value >= 0x10)
        {
            dest[0] = hex[(value >> 4) & 0xF];
            dest[1] = hex[value & 0xF];
            return 2;
        }
        dest[0] = hex[value & 0xF];
        return 1;
    }

    /// <summary>The length of a group written without leading zeros.</summary>
    /// <param name="value">The group.</param>
    /// <returns>1 to 4.</returns>
    /// <remarks>Sync: the thresholds of <see cref="_WriteHexGroup"/>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _HexGroupLength(ushort value)
    {
        if (value >= 0x1000)
        {
            return 4;
        }

        if (value >= 0x100)
        {
            return 3;
        }

        if (value >= 0x10)
        {
            return 2;
        }

        return 1;
    }

    /// <summary>Parses colon-separated hex groups from one side of a <c>::</c>, or from a text without one.</summary>
    /// <param name="text">The groups, without <c>::</c>; empty groups and groups of more than four digits are
    /// refused.</param>
    /// <param name="groups">Target of eight groups.</param>
    /// <returns>The number of groups parsed; -1 on malformed input or more groups than <paramref name="groups"/>
    /// holds.</returns>
    private static int _ParseGroups(ReadOnlySpan<char> text, Span<ushort> groups)
    {
        int count = 0;
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] == ':')
            {
                int len = i - start;
                if (len == 0 || len > 4) { return -1; }
                ushort v = 0;
                for (int j = start; j < i; j++)
                {
                    int d = _HexDigitValue(text[j]);
                    if (d < 0) { return -1; }
                    v = (ushort)((v << 4) | d);
                }
                if (count >= groups.Length) { return -1; }
                groups[count++] = v;
                start = i + 1;
            }
        }
        return count;
    }

    /// <summary>Reads one hex digit in either letter case.</summary>
    /// <param name="c">The character.</param>
    /// <returns>0 to 15; -1 when <paramref name="c"/> is no hex digit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _HexDigitValue(char c)
    {
        if (c >= '0' && c <= '9') { return c - '0'; }
        if (c >= 'a' && c <= 'f') { return c - 'a' + 10; }
        if (c >= 'A' && c <= 'F') { return c - 'A' + 10; }
        return -1;
    }
    #endregion
}

