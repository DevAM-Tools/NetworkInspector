// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>128-bit UUID stored as two <see cref="ulong"/> fields.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Uuid :
    IEquatable<Uuid>, IComparable<Uuid>, IComparable,
    ISpanFormattable, IUtf8SpanFormattable,
    ISpanParsable<Uuid>, IParsable<Uuid>
{
    #region Constants

    /// <summary>Formatted length: "XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX" = 36 characters.</summary>
    public const int FormattedLength = 36;

    #endregion

    #region Constructor

    /// <summary>Creates a <see cref="Uuid"/> from two 64-bit halves.</summary>
    /// <param name="high">The first 8 bytes of the text, most significant first.</param>
    /// <param name="low">The last 8 bytes of the text, most significant first.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Uuid(ulong high, ulong low)
    {
        High = high;
        Low = low;
    }

    /// <summary>Creates a UUID from its 128-bit value; the most significant byte is the first byte of the
    /// text.</summary>
    /// <param name="value">The 128-bit value.</param>
    public Uuid(UInt128 value)
        // The casts keep 64 bits each on purpose: the upper and the lower half of the value.
        : this(unchecked((ulong)(value >> 64)), unchecked((ulong)value))
    {
    }

    #endregion

    #region Properties

    /// <summary>The upper 64 bits.</summary>
    public ulong High { get; }
    /// <summary>The lower 64 bits.</summary>
    public ulong Low { get; }

    /// <summary>The 128-bit value; <see cref="High"/> holds its upper 64 bits.</summary>
    public UInt128 RawValue => new(High, Low);

    /// <summary>True if all 128 bits are zero (the nil UUID).</summary>
    public bool IsZero => High == 0 && Low == 0;

    #endregion

    #region Factory Methods

    /// <summary>Creates a UUID from a 16-byte big-endian span.</summary>
    /// <param name="bytes">At least 16 bytes in text order; further bytes are ignored.</param>
    /// <param name="uuid">The UUID when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when fewer than 16 bytes are available.</returns>
    public static bool TryFromBytes(ReadOnlySpan<byte> bytes, out Uuid uuid)
    {
        if (bytes.Length < 16)
        {
            uuid = default;
            return false;
        }

        ulong high = BinaryPrimitives.ReadUInt64BigEndian(bytes);
        ulong low = BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]);
        uuid = new Uuid(high, low);
        return true;
    }

    /// <summary>Creates a UUID from a 16-byte big-endian span.</summary>
    /// <param name="bytes">At least 16 bytes in text order; further bytes are ignored.</param>
    /// <returns>The UUID.</returns>
    /// <exception cref="ArgumentException">Fewer than 16 bytes are available.</exception>
    public static Uuid FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (!TryFromBytes(bytes, out Uuid uuid))
        {
            throw new ArgumentException("UUID requires at least 16 bytes.", nameof(bytes));
        }

        return uuid;
    }

    /// <summary>
    /// Parses a UUID from canonical form "XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX" (case-insensitive); space, tab, CR, and
    /// LF
    /// around the text are ignored.
    /// </summary>
    /// <param name="text">Input to parse; exactly 36 characters after the surrounding whitespace.</param>
    /// <param name="result">The parsed UUID when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; <see langword="false"/> for any malformed input.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out Uuid result)
    {
        // Whitespace around a value is never significant; inside it the text stays refused.
        text = text.Trim(HexDigits.Surrounding);
        result = default;
        if (text.Length != FormattedLength) { return false; }
        // Validate dash positions: 8, 13, 18, 23
        if (text[8] != '-' || text[13] != '-' || text[18] != '-' || text[23] != '-')
        {
            return false;
        }
        ulong high = 0;
        ulong low = 0;
        // Parse 8 hex chars (bytes 0-3 of high)
        for (int i = 0; i < 8; i++)
        {
            int d = _HexDigitValue(text[i]);
            if (d < 0) { return false; }
            high = (high << 4) | (uint)d;
        }
        // Parse 4 hex chars (bytes 4-5 of high), skip dash at 8
        for (int i = 9; i < 13; i++)
        {
            int d = _HexDigitValue(text[i]);
            if (d < 0) { return false; }
            high = (high << 4) | (uint)d;
        }
        // Parse 4 hex chars (bytes 6-7 of high), skip dash at 13
        for (int i = 14; i < 18; i++)
        {
            int d = _HexDigitValue(text[i]);
            if (d < 0) { return false; }
            high = (high << 4) | (uint)d;
        }
        // Parse 4 hex chars (bytes 0-1 of low), skip dash at 18
        for (int i = 19; i < 23; i++)
        {
            int d = _HexDigitValue(text[i]);
            if (d < 0) { return false; }
            low = (low << 4) | (uint)d;
        }
        // Parse 12 hex chars (bytes 2-7 of low), skip dash at 23
        for (int i = 24; i < 36; i++)
        {
            int d = _HexDigitValue(text[i]);
            if (d < 0) { return false; }
            low = (low << 4) | (uint)d;
        }
        result = new Uuid(high, low);
        return true;
    }

    #endregion

    #region ISpanParsable / IParsable

    /// <inheritdoc/>
    static bool ISpanParsable<Uuid>.TryParse(
        ReadOnlySpan<char> s, IFormatProvider? provider, out Uuid result)
        => TryParse(s, out result);

    /// <inheritdoc/>
    static Uuid ISpanParsable<Uuid>.Parse(
        ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (!TryParse(s, out Uuid result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid UUID."));
        }
        return result;
    }

    /// <inheritdoc/>
    static bool IParsable<Uuid>.TryParse(
        string? s, IFormatProvider? provider, out Uuid result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    /// <inheritdoc/>
    static Uuid IParsable<Uuid>.Parse(
        string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!TryParse(s.AsSpan(), out Uuid result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid UUID."));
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
    /// <returns>The 16 bytes.</returns>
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

    #endregion

    #region ISpanFormattable

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination, out int charsWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        // The specifier is read before anything is written, so an invalid one fails even when the buffer is too small.
        ReadOnlySpan<char> hex = HexDigits.Table(HexDigits.ParseCase(format));

        if (destination.Length < FormattedLength)
        {
            charsWritten = 0;
            return false;
        }

        // Extract hex nibbles directly from the ulong fields using shifts and write them through the shared
        // HexDigits helper: no intermediate byte array, no builder. The (int) casts keep the low 32 bits on purpose:
        // WritePair reads only the low byte, so the dropped high bits cannot change the text.
        // Format: XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX
        HexDigits.WritePair(destination, 0, (int)(High >> 56), hex);
        HexDigits.WritePair(destination, 2, (int)(High >> 48), hex);
        HexDigits.WritePair(destination, 4, (int)(High >> 40), hex);
        HexDigits.WritePair(destination, 6, (int)(High >> 32), hex);
        destination[8] = '-';
        HexDigits.WritePair(destination, 9, (int)(High >> 24), hex);
        HexDigits.WritePair(destination, 11, (int)(High >> 16), hex);
        destination[13] = '-';
        HexDigits.WritePair(destination, 14, (int)(High >> 8), hex);
        HexDigits.WritePair(destination, 16, (int)High, hex);
        destination[18] = '-';
        HexDigits.WritePair(destination, 19, (int)(Low >> 56), hex);
        HexDigits.WritePair(destination, 21, (int)(Low >> 48), hex);
        destination[23] = '-';
        HexDigits.WritePair(destination, 24, (int)(Low >> 40), hex);
        HexDigits.WritePair(destination, 26, (int)(Low >> 32), hex);
        HexDigits.WritePair(destination, 28, (int)(Low >> 24), hex);
        HexDigits.WritePair(destination, 30, (int)(Low >> 16), hex);
        HexDigits.WritePair(destination, 32, (int)(Low >> 8), hex);
        HexDigits.WritePair(destination, 34, (int)Low, hex);

        charsWritten = FormattedLength;
        return true;
    }

    #endregion

    #region IUtf8SpanFormattable

    /// <inheritdoc/>
    public bool TryFormat(
        Span<byte> utf8Destination, out int bytesWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        Span<char> chars = stackalloc char[FormattedLength];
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
    /// Character count of the default text (always 36, exact); lets a caller size a buffer once. Kept without an
    /// interface because every caller names the concrete type.
    /// </summary>
    /// <param name="format">Not read: every specifier the type accepts gives the same length; TryFormat checks
    /// it.</param>
    /// <param name="provider">Not read: the text does not depend on a culture.</param>
    /// <param name="size">The exact character count of the text.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public static bool TryGetStringSize(
        ReadOnlySpan<char> format, IFormatProvider? provider, out int size)
    {
        size = FormattedLength;
        return true;
    }

    #endregion

    #region Convenience Formatting

    /// <summary>Writes the formatted UUID into the destination span.</summary>
    /// <param name="destination">Target buffer of at least <see cref="FormattedLength"/> characters.</param>
    /// <param name="hexCase">Letter case of the hex digits; <see cref="HexCase.Upper"/> by default.</param>
    /// <returns>The characters written; 0 when <paramref name="destination"/> is too short, and nothing is written
    /// then.</returns>
    public int FormatInto(Span<char> destination, HexCase hexCase = HexCase.Upper)
    {
        TryFormat(destination, out int written, _Specifier(hexCase), null);
        return written;
    }

    /// <summary>Returns the formatted UUID as a new string.</summary>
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
    /// <returns>The 36-character text, such as <c>01020304-0506-0708-090A-0B0C0D0E0F10</c>.</returns>
    public string Format(HexCase hexCase = HexCase.Upper)
    {
        Span<char> buf = stackalloc char[FormattedLength];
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
    public int CompareTo(Uuid other)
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
        if (obj is Uuid other) { return CompareTo(other); }
        throw new ArgumentException(Invariant($"Object must be of type {nameof(Uuid)}."), nameof(obj));
    }

    #endregion

    #region Operators

    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <(Uuid left, Uuid right) => left.CompareTo(right) < 0;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >(Uuid left, Uuid right) => left.CompareTo(right) > 0;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <=(Uuid left, Uuid right) => left.CompareTo(right) <= 0;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >=(Uuid left, Uuid right) => left.CompareTo(right) >= 0;

    #endregion

    #region Private Helpers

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

