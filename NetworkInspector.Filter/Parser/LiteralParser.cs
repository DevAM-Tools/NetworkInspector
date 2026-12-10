// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Parser;

/// <summary>
/// Converts literal tokens into <see cref="FieldValueData"/> values and <c>within:</c> tokens
/// into <see cref="FlankWindow"/> values.
/// <para>
/// Literals reuse <see cref="FieldValueData"/> so comparisons against packet field values go
/// through the same cross-type ordering the core already implements, instead of a parallel
/// value union.
/// </para>
/// <para>
/// Cost model: runs at compile time only (one call per literal in the expression), so it allocates freely.
/// Thread safety: static and stateless, safe to call from any thread. Invalid literals are returned as
/// <see cref="FilterError"/> values with the token's span; nothing here throws for bad input.
/// </para>
/// </summary>
internal static class LiteralParser
{
    #region Literals

    /// <summary>
    /// Parses a literal token into a field value. Number typing: a non-negative integer (decimal or radix-prefixed) is
    /// <c>U64</c>, a negative one is <c>I64</c>, a decimal fraction is <c>F64</c>; the cross-type comparison in
    /// <see cref="FieldValueData"/> means the literal's type need not equal the compared field's type.
    /// </summary>
    /// <param name="token">A token for which <see cref="IsLiteralStart"/> is true; any other kind yields a syntax
    /// error.</param>
    /// <returns>The value, or an error positioned on <paramref name="token"/>.</returns>
    public static FilterResult<FieldValueData> Parse(in Token token)
    {
        switch (token.Kind)
        {
            case TokenKind.Integer:
                return _ParseInteger(token);

            case TokenKind.Float:
            {
                string floatText = token.Text.Replace("_", string.Empty, StringComparison.Ordinal);
                if (double.TryParse(floatText, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                    && double.IsFinite(d))
                {
                    return FieldValueData.NewF64(d);
                }
                return FilterError.InvalidValue(
                    Invariant($"Invalid number '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);
            }

            case TokenKind.StringLiteral:
                return FieldValueData.NewString(token.Text);

            case TokenKind.True:
                return FieldValueData.NewBool(true);

            case TokenKind.False:
                return FieldValueData.NewBool(false);

            case TokenKind.MacAddress:
                if (MacAddress.TryParse(token.Text, out MacAddress mac))
                {
                    return FieldValueData.NewMacAddress(mac);
                }
                return FilterError.InvalidValue(
                    Invariant($"Invalid MAC address '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);

            case TokenKind.Ipv4Address:
                if (IPv4Address.TryParse(token.Text, out IPv4Address ipv4))
                {
                    return FieldValueData.NewIPv4(ipv4);
                }
                return FilterError.InvalidValue(
                    Invariant($"Invalid IPv4 address '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);

            case TokenKind.Ipv6Address:
                if (IPv6Address.TryParse(token.Text, out IPv6Address ipv6))
                {
                    return FieldValueData.NewIPv6(ipv6);
                }
                return FilterError.InvalidValue(
                    Invariant($"Invalid IPv6 address '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);

            case TokenKind.HexBytes:
                return _ParseHexBytes(token);

            default:
                return FilterError.Syntax(
                    Invariant($"Expected a literal value but found '{FilterError.Quote(token.Text)}'"),
                    token.Position,
                    token.Length);
        }
    }

    /// <summary>
    /// Whether <paramref name="kind"/> can start a literal value. <see cref="TokenKind.Duration"/> is deliberately not
    /// a
    /// literal: it is valid only as the <c>within:</c> argument of a flank (see <see cref="ParseWindow"/>).
    /// </summary>
    public static bool IsLiteralStart(TokenKind kind) => kind
        is TokenKind.Integer
        or TokenKind.Float
        or TokenKind.StringLiteral
        or TokenKind.True
        or TokenKind.False
        or TokenKind.MacAddress
        or TokenKind.Ipv4Address
        or TokenKind.Ipv6Address
        or TokenKind.HexBytes;

    #endregion

    #region Flank window

    /// <summary>
    /// Parses the <c>within:</c> argument of a flank expression into either a time window in nanoseconds or a packet
    /// count. Time units are <c>ns</c>, <c>us</c>, <c>ms</c>, <c>s</c>, <c>m</c> (minutes) and <c>h</c>; a fractional
    /// amount is allowed for time (<c>1.5s</c>) but not for packets.
    /// </summary>
    /// <param name="token">The token after <c>within:</c>; must be a <see cref="TokenKind.Duration"/>.</param>
    /// <returns>The window, or an error positioned on <paramref name="token"/>.</returns>
    public static FilterResult<FlankWindow> ParseWindow(in Token token)
    {
        if (token.Kind != TokenKind.Duration)
        {
            return FilterError.Syntax(
                Invariant($"'within:' expects a duration such as 5s, 100ms or 10packets, but found '{FilterError.Quote(token.Text)}'"),
                token.Position,
                token.Length);
        }

        // Split "<number><unit>" at the last digit. The lexer guarantees the number part ends in a digit and the unit
        // is a known identifier suffix, so scanning back over the non-digits isolates the unit.
        string text = token.Text;
        int suffixStart = text.Length;
        while (suffixStart > 0 && !char.IsAsciiDigit(text[suffixStart - 1]))
        {
            suffixStart--;
        }

        // The lexer accepts "_" digit separators in durations ("1_000ms") just like in integers. Numeric parsers do
        // not, so separators are removed first.
        string numberPart = text[..suffixStart].Replace("_", string.Empty, StringComparison.Ordinal);
        string suffix = text[suffixStart..];

        // Packet-count window: parse strictly with exact 64-bit integer arithmetic so fractions and negatives fail
        // cleanly, then cap at the largest packet id so "now id - reference id" distance cannot overflow.
        if (suffix is "packet" or "packets")
        {
            if (numberPart.Contains('.', StringComparison.Ordinal)
                || numberPart.StartsWith('-')
                || !ulong.TryParse(numberPart, NumberStyles.None, CultureInfo.InvariantCulture, out ulong packetCount))
            {
                return FilterError.InvalidValue(
                    Invariant($"Invalid window amount '{FilterError.Quote(text)}'"), token.Position, token.Length);
            }

            if (packetCount > (ulong)ArrayIndexIdRange.MaxCount)
            {
                return FilterError.InvalidValue(
                    Invariant($"Packet window must not exceed {ArrayIndexIdRange.MaxCount.ToString(CultureInfo.InvariantCulture)}"),
                    token.Position,
                    token.Length);
            }

            return FlankWindow.FromPackets((int)packetCount);
        }

        // Time window: convert to nanoseconds using exact 64-bit integer arithmetic for whole numbers (avoiding 53-bit
        // double precision loss above 2^53 ns) and exact 28-digit decimal arithmetic for fractional values.
        long nanosPerUnit = suffix switch
        {
            "ns" => 1L,
            "us" => 1_000L,
            "ms" => 1_000_000L,
            "s" => 1_000_000_000L,
            "m" => 60L * 1_000_000_000L,
            "h" => 3_600L * 1_000_000_000L,
            _ => -1L,
        };

        if (nanosPerUnit < 0)
        {
            return FilterError.InvalidValue(
                Invariant($"Unknown duration unit '{FilterError.Quote(suffix)}'"), token.Position, token.Length);
        }

        if (numberPart.StartsWith('-'))
        {
            return FilterError.InvalidValue(
                Invariant($"Invalid window amount '{FilterError.Quote(text)}'"), token.Position, token.Length);
        }

        if (!numberPart.Contains('.', StringComparison.Ordinal))
        {
            if (!ulong.TryParse(numberPart, NumberStyles.None, CultureInfo.InvariantCulture, out ulong whole))
            {
                // Distinguish overflow from syntax corruption: all-digit strings larger than ulong.MaxValue exceed
                // the 292-year range.
                bool allDigits = numberPart.Length > 0;
                for (int i = 0; i < numberPart.Length && allDigits; i++)
                {
                    allDigits = char.IsAsciiDigit(numberPart[i]);
                }

                return allDigits
                    ? FilterError.InvalidValue(
                        Invariant($"Window '{FilterError.Quote(text)}' exceeds the supported range of about 292 years"),
                        token.Position,
                        token.Length)
                    : FilterError.InvalidValue(
                        Invariant($"Invalid window amount '{FilterError.Quote(text)}'"), token.Position, token.Length);
            }

            ulong maxWhole = ((ulong)long.MaxValue - 1UL) / (ulong)nanosPerUnit;
            if (whole > maxWhole)
            {
                return FilterError.InvalidValue(
                    Invariant($"Window '{FilterError.Quote(text)}' exceeds the supported range of about 292 years"),
                    token.Position,
                    token.Length);
            }

            return FlankWindow.FromNanoseconds((long)(whole * (ulong)nanosPerUnit));
        }

        if (!decimal.TryParse(numberPart, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
            out decimal amount) || amount < 0m)
        {
            return FilterError.InvalidValue(
                Invariant($"Invalid window amount '{FilterError.Quote(text)}'"), token.Position, token.Length);
        }

        // Guard decimal multiplication against OverflowException before computing exact scaled nanoseconds.
        decimal maxBeforeScale = ((decimal)long.MaxValue / nanosPerUnit) + 1m;
        if (amount >= maxBeforeScale)
        {
            return FilterError.InvalidValue(
                Invariant($"Window '{FilterError.Quote(text)}' exceeds the supported range of about 292 years"),
                token.Position,
                token.Length);
        }

        decimal scaledNanos = decimal.Truncate(amount * nanosPerUnit);
        if (scaledNanos >= long.MaxValue)
        {
            return FilterError.InvalidValue(
                Invariant($"Window '{FilterError.Quote(text)}' exceeds the supported range of about 292 years"),
                token.Position,
                token.Length);
        }

        return FlankWindow.FromNanoseconds((long)scaledNanos);
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Converts an integer token. Digit separators (<c>_</c>) are removed first. A leading minus gives <c>I64</c>;
    /// everything else is <c>U64</c>, so the full unsigned 64-bit range of hex masks such as <c>0xFFFFFFFFFFFFFFFF</c>
    /// is representable. Values outside the 64-bit range are an error, never wrapped.
    /// </summary>
    private static FilterResult<FieldValueData> _ParseInteger(in Token token)
    {
        string text = token.Text.Replace("_", string.Empty, StringComparison.Ordinal);

        if (text.StartsWith('-'))
        {
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long signed))
            {
                return FieldValueData.NewI64(signed);
            }

            return FilterError.InvalidValue(
                Invariant($"Invalid integer '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);
        }

        // Radix prefixes need at least one digit after them ("0x" alone falls through to the decimal parse and fails).
        if (text.Length > 2 && text[0] == '0')
        {
            char prefix = char.ToLowerInvariant(text[1]);
            string digits = text[2..];
            if (prefix == 'x')
            {
                return _ParseRadix(token, digits, 16);
            }
            if (prefix == 'b')
            {
                return _ParseRadix(token, digits, 2);
            }
            if (prefix == 'o')
            {
                return _ParseRadix(token, digits, 8);
            }
        }

        if (ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong value))
        {
            return FieldValueData.NewU64(value);
        }
        return FilterError.InvalidValue(
            Invariant($"Invalid integer '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);
    }

    /// <summary>
    /// Converts the digits after a <c>0x</c>/<c>0b</c>/<c>0o</c> prefix. The caller guarantees at
    /// least one digit because it only takes this path when the token is longer than the prefix.
    /// </summary>
    private static FilterResult<FieldValueData> _ParseRadix(in Token token, string digits, int radix)
    {
        ulong result = 0;
        foreach (char c in digits)
        {
            int digit = _HexValue(c);
            if (digit < 0 || digit >= radix)
            {
                return FilterError.InvalidValue(
                    Invariant($"Invalid integer '{FilterError.Quote(token.Text)}'"), token.Position, token.Length);
            }

            // Overflow guard: result * radix + digit <= ulong.MaxValue exactly when
            // result <= (ulong.MaxValue - digit) / radix (integer division). Checked before multiplying.
            if (result > (ulong.MaxValue - (ulong)digit) / (ulong)radix)
            {
                return FilterError.InvalidValue(
                    Invariant($"Integer '{FilterError.Quote(token.Text)}' does not fit in 64 bits"),
                    token.Position,
                    token.Length);
            }
            result = (result * (ulong)radix) + (ulong)digit;
        }

        return FieldValueData.NewU64(result);
    }

    /// <summary>
    /// Converts a colon-separated hex byte sequence (<c>00:11:22</c>) into a byte array value. The lexer only
    /// produces this token for two-digit groups, so the validation here is a defensive re-check that keeps the method
    /// correct on its own. The array is allocated once per literal at compile time and is shared by every evaluation.
    /// </summary>
    private static FilterResult<FieldValueData> _ParseHexBytes(in Token token)
    {
        // The number of colons + 1 is the byte count, which sizes the array exactly.
        string text = token.Text;
        int groups = 1;
        foreach (char c in text)
        {
            if (c == ':')
            {
                groups++;
            }
        }

        byte[] bytes = new byte[groups];
        int written = 0;
        int pos = 0;
        while (pos < text.Length)
        {
            if (pos + 1 >= text.Length || written >= bytes.Length)
            {
                return FilterError.InvalidValue(
                    Invariant($"Invalid byte sequence '{FilterError.Quote(text)}'"), token.Position, token.Length);
            }
            int high = _HexValue(text[pos]);
            int low = _HexValue(text[pos + 1]);
            if (high < 0 || low < 0)
            {
                return FilterError.InvalidValue(
                    Invariant($"Invalid byte sequence '{FilterError.Quote(text)}'"), token.Position, token.Length);
            }
            bytes[written++] = (byte)((high << 4) | low);
            pos += 2;
            if (pos < text.Length && text[pos] == ':')
            {
                pos++;
            }
        }

        return FieldValueData.NewBytes(bytes);
    }

    /// <summary>Value of an ASCII hex digit (either case), or -1 for any other character.
    /// Culture-independent.</summary>
    private static int _HexValue(char c)
    {
        if (char.IsAsciiDigit(c))
        {
            return c - '0';
        }
        if (c is >= 'a' and <= 'f')
        {
            return c - 'a' + 10;
        }
        if (c is >= 'A' and <= 'F')
        {
            return c - 'A' + 10;
        }
        return -1;
    }

    #endregion
}
