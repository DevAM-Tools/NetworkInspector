// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>32-bit IPv4 address stored in network byte order.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct IPv4Address
        : IEquatable<IPv4Address>, IComparable<IPv4Address>, IComparable,
      ISpanFormattable, IUtf8SpanFormattable,
      ISpanParsable<IPv4Address>, IParsable<IPv4Address>
{
    #region Constants

    /// <summary>Maximum formatted length: "255.255.255.255" = 15 characters.</summary>
    public const int MaxFormattedLength = 15;

    #endregion

    #region Constructor

    /// <summary>Creates an <see cref="IPv4Address"/> from a raw 32-bit value in network byte order.</summary>
    /// <param name="value">The address; the most significant byte is the first octet (<c>0x0A000001</c> is
    /// 10.0.0.1).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv4Address(uint value) => RawValue = value;

    #endregion

    #region Properties

    /// <summary>The raw 32-bit value in network byte order.</summary>
    public uint RawValue { get; }

    #endregion

    #region Classification

    /// <summary>True if the address is in a private range (10/8, 172.16/12, 192.168/16).</summary>
    /// <remarks>Result is bit-pattern based; assumes a validly constructed IPv4 address.</remarks>
    public bool IsPrivate
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get =>
        ((RawValue & 0xFF000000) == 0x0A000000) || // 10.0.0.0/8
        ((RawValue & 0xFFF00000) == 0xAC100000) || // 172.16.0.0/12
        ((RawValue & 0xFFFF0000) == 0xC0A80000);   // 192.168.0.0/16
    }
    /// <summary>True if the address is in the loopback range (127.0.0.0/8).</summary>
    /// <remarks>Result is bit-pattern based; assumes a validly constructed IPv4 address.</remarks>
    public bool IsLoopback
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (RawValue & 0xFF000000) == 0x7F000000;
    }
    /// <summary>True if the address is in the multicast range (224.0.0.0/4).</summary>
    /// <remarks>Result is bit-pattern based; assumes a validly constructed IPv4 address.</remarks>
    public bool IsMulticast
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (RawValue & 0xF0000000) == 0xE0000000;
    }
    /// <summary>True if the address is in the link-local range (169.254.0.0/16).</summary>
    /// <remarks>Result is bit-pattern based; assumes a validly constructed IPv4 address.</remarks>
    public bool IsLinkLocal
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (RawValue & 0xFFFF0000) == 0xA9FE0000;
    }
    /// <summary>True if the address is the broadcast address (255.255.255.255).</summary>
    /// <remarks>Result is bit-pattern based; assumes a validly constructed IPv4 address.</remarks>
    public bool IsBroadcast
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => RawValue == 0xFFFFFFFF;
    }
    /// <summary>True if the address is all zeros.</summary>
    public bool IsZero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => RawValue == 0;
    }

    #endregion

    #region Factory Methods

    /// <summary>Creates an IPv4 address from a 4-byte big-endian span.</summary>
    /// <param name="bytes">At least 4 bytes in network order; further bytes are ignored.</param>
    /// <param name="address">The address when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when fewer than 4 bytes are available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryFromBytes(ReadOnlySpan<byte> bytes, out IPv4Address address)
    {
        if (bytes.Length < 4)
        {
            address = default;
            return false;
        }

        address = new IPv4Address(BinaryPrimitives.ReadUInt32BigEndian(bytes));
        return true;
    }

    /// <summary>Creates an IPv4 address from a 4-byte big-endian span.</summary>
    /// <param name="bytes">At least 4 bytes in network order; further bytes are ignored.</param>
    /// <returns>The address.</returns>
    /// <exception cref="ArgumentException">Fewer than 4 bytes are available.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IPv4Address FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (!TryFromBytes(bytes, out IPv4Address address))
        {
            throw new ArgumentException("IPv4 address requires at least 4 bytes.", nameof(bytes));
        }

        return address;
    }

    /// <summary>
    /// Parses an IPv4 address from dotted-decimal notation: four decimal octets from 0 to 255 without a leading zero
    /// (<c>010.0.0.1</c> is refused, because other tools read <c>010</c> as octal 8). Space, tab, CR, and LF around the
    /// text are
    /// ignored.
    /// </summary>
    /// <param name="text">Input to parse.</param>
    /// <param name="result">The parsed address when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; <see langword="false"/> for any malformed input.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out IPv4Address result)
    {
        // Whitespace around a value is never significant; inside it the text stays refused.
        text = text.Trim(HexDigits.Surrounding);
        result = default;
        uint value = 0;
        int octet = 0;
        int octetValue = 0;
        bool hasDigit = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= '0' && c <= '9')
            {
                // A leading zero is ambiguous (octal in other tools, RFC 6943 § 3.1.1); only the octet "0" itself
                // starts with one.
                if (hasDigit && octetValue == 0)
                {
                    return false;
                }

                octetValue = octetValue * 10 + (c - '0');
                if (octetValue > 255)
                {
                    return false;
                }

                hasDigit = true;
            }
            else if (c == '.')
            {
                if (!hasDigit || octet >= 3)
                {
                    return false;
                }
                value = (value << 8) | (uint)octetValue;
                octetValue = 0;
                hasDigit = false;
                octet++;
            }
            else
            {
                return false;
            }
        }

        if (!hasDigit || octet != 3)
        {
            return false;
        }
        value = (value << 8) | (uint)octetValue;
        result = new IPv4Address(value);
        return true;
    }

    #endregion

    #region ISpanParsable / IParsable

    /// <inheritdoc/>
    static bool ISpanParsable<IPv4Address>.TryParse(
        ReadOnlySpan<char> s, IFormatProvider? provider, out IPv4Address result)
        => TryParse(s, out result);

    /// <inheritdoc/>
    static IPv4Address ISpanParsable<IPv4Address>.Parse(
        ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (!TryParse(s, out IPv4Address result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid IPv4 address."));
        }
        return result;
    }

    /// <inheritdoc/>
    static bool IParsable<IPv4Address>.TryParse(
        string? s, IFormatProvider? provider, out IPv4Address result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    /// <inheritdoc/>
    static IPv4Address IParsable<IPv4Address>.Parse(
        string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!TryParse(s.AsSpan(), out IPv4Address result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid IPv4 address."));
        }
        return result;
    }

    #endregion

    #region Binary Serialization

    /// <summary>Writes the 4-byte big-endian form into the destination span.</summary>
    /// <param name="destination">Target buffer of at least 4 bytes.</param>
    /// <returns>4; 0 when <paramref name="destination"/> is shorter, and nothing is written then.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToBytes(Span<byte> destination)
    {
        if (destination.Length < 4)
        {
            return 0;
        }
        destination[0] = (byte)(RawValue >> 24);
        destination[1] = (byte)(RawValue >> 16);
        destination[2] = (byte)(RawValue >> 8);
        destination[3] = (byte)RawValue;
        return 4;
    }

    /// <summary>Returns a new 4-byte array with the big-endian representation.</summary>
    /// <returns>The 4 bytes; allocates the array.</returns>
    public byte[] ToBytesArray()
    {
        byte[] r = new byte[4];
        ToBytes(r);
        return r;
    }

    #endregion

    #region Binary Write

    /// <summary>
    /// Writes the 4-byte network-order form; <see langword="false"/> and 0 when the destination is shorter.
    /// A plain method (no interface) because every caller names the concrete type. The FrameBuilder headers call
    /// <see cref="ToBytes"/> on their exact-size slice instead, which needs no second length check.
    /// </summary>
    /// <param name="destination">Target buffer of at least 4 bytes.</param>
    /// <param name="bytesWritten">4 when the method returns <see langword="true"/>; 0 otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="destination"/> is shorter than 4 bytes; nothing is written
    /// then.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWrite(Span<byte> destination, out int bytesWritten)
    {
        if (destination.Length < 4)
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
    /// <exception cref="FormatException"><paramref name="format"/> is not empty: an IPv4 address has no format
    /// options.</exception>
    public bool TryFormat(
        Span<char> destination, out int charsWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        // Read before the length check, as the hex types do, so a wrong specifier fails also on a short buffer.
        HexDigits.RequireNoOptions(format, "An IPv4 address");
        if (!TryGetStringSize(format, provider, out int needed) || destination.Length < needed)
        {
            charsWritten = 0;
            return false;
        }
        int pos = 0;
        pos += _WriteOctet((byte)(RawValue >> 24), destination[pos..]);
        destination[pos++] = '.';
        pos += _WriteOctet((byte)(RawValue >> 16), destination[pos..]);
        destination[pos++] = '.';
        pos += _WriteOctet((byte)(RawValue >> 8), destination[pos..]);
        destination[pos++] = '.';
        pos += _WriteOctet((byte)RawValue, destination[pos..]);
        charsWritten = pos;
        return true;
    }

    #endregion

    #region IUtf8SpanFormattable

    /// <inheritdoc/>
    /// <exception cref="FormatException"><paramref name="format"/> is not empty: an IPv4 address has no format
    /// options.</exception>
    public bool TryFormat(
        Span<byte> utf8Destination, out int bytesWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        HexDigits.RequireNoOptions(format, "An IPv4 address");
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
    /// Character count of the default text (exact here); lets a caller size a buffer once. Kept without an interface
    /// because every caller names the concrete type.
    /// </summary>
    /// <param name="format">Not read: every specifier the type accepts gives the same length; TryFormat checks
    /// it.</param>
    /// <param name="provider">Not read: the text does not depend on a culture.</param>
    /// <param name="size">The exact character count of the text.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool TryGetStringSize(
        ReadOnlySpan<char> format, IFormatProvider? provider, out int size)
    {
        // Exact calculation: digit count of each octet + 3 dots
        size = _OctetLength((byte)(RawValue >> 24)) + 1 +
               _OctetLength((byte)(RawValue >> 16)) + 1 +
               _OctetLength((byte)(RawValue >> 8)) + 1 +
               _OctetLength((byte)RawValue);
        return true;
    }

    #endregion

    #region Convenience Formatting

    /// <summary>Writes the dotted-decimal address into the destination span.</summary>
    /// <param name="destination">Target buffer; <see cref="MaxFormattedLength"/> characters always suffice.</param>
    /// <returns>The characters written; 0 when <paramref name="destination"/> is too short, and nothing is written
    /// then.</returns>
    public int FormatInto(Span<char> destination)
    {
        TryFormat(destination, out int written, default, null);
        return written;
    }

    /// <summary>Returns the formatted IPv4 address as a new string.</summary>
    /// <remarks>
    /// Allocates exactly the result string (the text is built on the stack first). Use <see cref="FormatInto"/> or
    /// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> when the caller owns a
    /// buffer.
    /// </remarks>
    /// <returns>The dotted-decimal text, such as <c>192.168.1.10</c>; 7 to 15 characters.</returns>
    public string Format()
    {
        Span<char> buf = stackalloc char[MaxFormattedLength];
        TryFormat(buf, out int written, default, null);
        return new string(buf[..written]);
    }

    /// <inheritdoc/>
    /// <exception cref="FormatException"><paramref name="format"/> is not empty: an IPv4 address has no format
    /// options.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        HexDigits.RequireNoOptions(format, "An IPv4 address");
        return Format();
    }

    /// <inheritdoc/>
    public override string ToString() => Format();

    #endregion

    #region Equality & Comparison

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(IPv4Address other) => RawValue.CompareTo(other.RawValue);

    /// <inheritdoc/>
    int IComparable.CompareTo(object? obj)
    {
        if (obj is null) { return 1; }
        if (obj is IPv4Address other) { return CompareTo(other); }
        throw new ArgumentException(Invariant($"Object must be of type {nameof(IPv4Address)}."), nameof(obj));
    }

    #endregion

    #region Operators

    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <(IPv4Address left, IPv4Address right) => left.RawValue < right.RawValue;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >(IPv4Address left, IPv4Address right) => left.RawValue > right.RawValue;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <=(IPv4Address left, IPv4Address right) => left.RawValue <= right.RawValue;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >=(IPv4Address left, IPv4Address right) => left.RawValue >= right.RawValue;

    #endregion

    #region Private Helpers

    /// <summary>Writes one octet in decimal without leading zeros.</summary>
    /// <param name="value">The octet.</param>
    /// <param name="dest">Target with room for 3 characters; the caller checked the whole length first.</param>
    /// <returns>The characters written: 1 to 3.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _WriteOctet(byte value, Span<char> dest)
    {
        if (value >= 100)
        {
            dest[0] = (char)('0' + value / 100);
            dest[1] = (char)('0' + (value / 10) % 10);
            dest[2] = (char)('0' + value % 10);
            return 3;
        }
        if (value >= 10)
        {
            dest[0] = (char)('0' + value / 10);
            dest[1] = (char)('0' + value % 10);
            return 2;
        }
        dest[0] = (char)('0' + value);
        return 1;
    }

    /// <summary>The length of an octet written in decimal without leading zeros.</summary>
    /// <param name="value">The octet.</param>
    /// <returns>1 to 3.</returns>
    /// <remarks>Sync: the thresholds of <see cref="_WriteOctet"/>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _OctetLength(byte value)
    {
        if (value >= 100)
        {
            return 3;
        }

        if (value >= 10)
        {
            return 2;
        }

        return 1;
    }
    #endregion
}

