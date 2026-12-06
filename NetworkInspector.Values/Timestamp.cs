// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values;

/// <summary>Nanosecond-precision timestamp (nanoseconds since Unix epoch).</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Timestamp :
    IEquatable<Timestamp>, IComparable<Timestamp>, IComparable,
    ISpanFormattable, IUtf8SpanFormattable,
    ISpanParsable<Timestamp>, IParsable<Timestamp>
{
    #region Constants

    /// <summary>Maximum formatted length: yyyy-MM-ddTHH:mm:ss.nnnnnnnnnZ = 30.</summary>
    public const int MaxFormattedLength = 30;

    /// <summary>Nanoseconds per second.</summary>
    private const long _NanosPerSecond = 1_000_000_000;

    /// <summary>Nanoseconds per millisecond.</summary>
    private const long _NanosPerMilli = 1_000_000;

    /// <summary>Nanoseconds per microsecond.</summary>
    private const long _NanosPerMicro = 1_000;

    #endregion

    #region Constructor

    /// <summary>Creates a <see cref="Timestamp"/> from nanoseconds since Unix epoch.</summary>
    /// <param name="nanos">Nanoseconds since 1970-01-01T00:00:00Z; negative before. Every value is valid (1677 to
    /// 2262).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Timestamp(long nanos) => AsNanos = nanos;

    #endregion

    #region Properties

    /// <summary>Current UTC time as a timestamp.</summary>
    /// <remarks>
    /// Resolution is constrained by the underlying OS clock. On Windows, <see cref="DateTimeOffset.UtcNow"/>
    /// typically has ~15 ms resolution; the nanosecond sub-millisecond digits are therefore zero-padded.
    /// On Linux and macOS, resolution is typically 1 µs or better.
    /// </remarks>
    public static Timestamp Now
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            long ticks = DateTimeOffset.UtcNow.Ticks - DateTimeOffset.UnixEpoch.Ticks;
            return new Timestamp(ticks * 100);
        }
    }

    /// <summary>The raw nanosecond value.</summary>
    /// <remarks>
    /// Negative values represent timestamps before the Unix epoch (January 1, 1970 UTC).
    /// Hashing and comparison treat negative values correctly (consistent with <see cref="long"/> semantics).
    /// </remarks>
    public long AsNanos { get; }
    /// <summary>True if the timestamp is the epoch, 1970-01-01T00:00:00Z.</summary>
    public bool IsZero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => AsNanos == 0;
    }
    /// <summary>The value in microseconds, cut toward zero: −1,500 ns gives −1.</summary>
    public long AsMicros
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => AsNanos / _NanosPerMicro;
    }
    /// <summary>The value in milliseconds, cut toward zero: −1.5 ms gives −1.</summary>
    public long AsMillis
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => AsNanos / _NanosPerMilli;
    }
    /// <summary>The whole seconds, cut toward zero: −1.5 s gives −1.</summary>
    public long Secs
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => AsNanos / _NanosPerSecond;
    }
    /// <summary>
    /// The nanoseconds within the second, with the sign of the timestamp: −1.5 s gives −500,000,000. <see cref="Secs"/>
    /// times
    /// 10^9 plus this value is <see cref="AsNanos"/>.
    /// </summary>
    public int SubsecNanos
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (int)(AsNanos % _NanosPerSecond);
    }

    #endregion

    #region Factory Methods

    /// <summary>Creates a timestamp from nanoseconds.</summary>
    /// <param name="nanos">Nanoseconds since 1970-01-01T00:00:00Z; negative before.</param>
    /// <returns>The timestamp; the same as the constructor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Timestamp FromNanos(long nanos) => new(nanos);

    /// <summary>Creates a timestamp from microseconds when representable in nanoseconds.</summary>
    /// <param name="micros">Microseconds since the epoch; negative before 1970.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="micros"/> overflows the nanosecond range.</returns>
    public static bool TryFromMicros(long micros, out Timestamp timestamp) => _TryScale(micros, _NanosPerMicro,
        out timestamp);

    /// <summary>Creates a timestamp from microseconds.</summary>
    /// <param name="micros">Microseconds since the epoch; negative before 1970.</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="OverflowException"><paramref name="micros"/> overflows the nanosecond range.</exception>
    public static Timestamp FromMicros(long micros)
    {
        if (!TryFromMicros(micros, out Timestamp timestamp))
        {
            throw new OverflowException("Microseconds overflow the nanosecond timestamp range.");
        }
        return timestamp;
    }

    /// <summary>Creates a timestamp from milliseconds when representable in nanoseconds.</summary>
    /// <param name="millis">Milliseconds since the epoch; negative before 1970.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="millis"/> overflows the nanosecond range.</returns>
    public static bool TryFromMillis(long millis, out Timestamp timestamp) => _TryScale(millis, _NanosPerMilli,
        out timestamp);

    /// <summary>Creates a timestamp from milliseconds.</summary>
    /// <param name="millis">Milliseconds since the epoch; negative before 1970.</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="OverflowException"><paramref name="millis"/> overflows the nanosecond range.</exception>
    public static Timestamp FromMillis(long millis)
    {
        if (!TryFromMillis(millis, out Timestamp timestamp))
        {
            throw new OverflowException("Milliseconds overflow the nanosecond timestamp range.");
        }
        return timestamp;
    }

    /// <summary>Creates a timestamp from seconds when representable in nanoseconds.</summary>
    /// <param name="secs">Seconds since the epoch; negative before 1970.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="secs"/> overflows the nanosecond range.</returns>
    public static bool TryFromSecs(long secs, out Timestamp timestamp) => _TryScale(secs, _NanosPerSecond,
        out timestamp);

    /// <summary>Creates a timestamp from seconds.</summary>
    /// <param name="secs">Seconds since the epoch; negative before 1970.</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="OverflowException"><paramref name="secs"/> overflows the nanosecond range.</exception>
    public static Timestamp FromSecs(long secs)
    {
        if (!TryFromSecs(secs, out Timestamp timestamp))
        {
            throw new OverflowException("Seconds overflow the nanosecond timestamp range.");
        }
        return timestamp;
    }

    /// <summary>Creates a timestamp from seconds and nanoseconds when representable.</summary>
    /// <param name="secs">Seconds since the epoch.</param>
    /// <param name="nanos">Nanoseconds added as given; may be negative or 10^9 and more (1 s and 1,500,000,000 ns give
    /// 2.5 s).</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when the combined value overflows the nanosecond range.</returns>
    public static bool TryFromSecsAndNanos(long secs, int nanos, out Timestamp timestamp) =>
        _TryFromWide(((Int128)secs * _NanosPerSecond) + nanos, out timestamp);

    /// <summary>Creates a timestamp from seconds and nanoseconds.</summary>
    /// <param name="secs">Seconds since the epoch.</param>
    /// <param name="nanos">Nanoseconds added as given; may be negative or 10^9 and more (1 s and 1,500,000,000 ns give
    /// 2.5 s).</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="OverflowException">The combined value overflows the nanosecond range.</exception>
    public static Timestamp FromSecsAndNanos(long secs, int nanos)
    {
        if (!TryFromSecsAndNanos(secs, nanos, out Timestamp timestamp))
        {
            throw new OverflowException("Seconds and nanoseconds overflow the nanosecond timestamp range.");
        }
        return timestamp;
    }

    /// <summary>
    /// Parses a timestamp from ISO 8601 UTC nanosecond format <c>yyyy-MM-ddTHH:mm:ss.nnnnnnnnnZ</c>; <c>T</c> and
    /// <c>Z</c> may
    /// be lower case (RFC 3339 § 5.6), and space, tab, CR, and LF around the text are ignored.
    /// </summary>
    /// <param name="text">Input to parse; exactly 30 characters after the surrounding whitespace.</param>
    /// <param name="result">The parsed timestamp when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; <see langword="false"/> for any malformed input.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out Timestamp result)
    {
        // Whitespace around a value is never significant; inside it the text stays refused.
        text = text.Trim(HexDigits.Surrounding);
        result = default;
        if (text.Length != MaxFormattedLength) { return false; }
        // Expected format: yyyy-MM-ddTHH:mm:ss.nnnnnnnnnZ
        // Positions:       0123456789012345678901234567890
        // Letters compare ignoring case, as in every parser of this package and in RFC 3339 § 5.6.
        if (text[4] != '-' || text[7] != '-' || text[10] is not ('T' or 't') ||
            text[13] != ':' || text[16] != ':' || text[19] != '.' ||
            text[29] is not ('Z' or 'z'))
        {
            return false;
        }
        if (!_TryParse4Digits(text[0..4], out int year)) { return false; }
        if (!_TryParse2Digits(text[5..7], out int month)) { return false; }
        if (!_TryParse2Digits(text[8..10], out int day)) { return false; }
        if (!_TryParse2Digits(text[11..13], out int hour)) { return false; }
        if (!_TryParse2Digits(text[14..16], out int minute)) { return false; }
        if (!_TryParse2Digits(text[17..19], out int second)) { return false; }
        if (!_TryParse9Digits(text[20..29], out int nanos)) { return false; }

        // Validate calendar bounds before the date is built, so no exception can occur: year 0 and a day past the end
        // of its
        // month (February 30) are refused here. Perf: refused input from an untrusted source costs a few comparisons,
        // not a
        // thrown and caught exception.
        if (month < 1 || month > 12 || day < 1 || day > 31) { return false; }
        if (hour > 23 || minute > 59 || second > 59) { return false; }
        if (year < 1 || day > DateTime.DaysInMonth(year, month)) { return false; }

        long epochSecs = (new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc).Ticks
            - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerSecond;
        return _TryFromWide(((Int128)epochSecs * _NanosPerSecond) + nanos, out result);
    }

    /// <summary>Multiplies a count by a unit factor in 128 bits and refuses a result outside the signed 64-bit
    /// range.</summary>
    /// <param name="count">The count in the unit.</param>
    /// <param name="factor">Nanoseconds per unit.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the nanoseconds do not fit.</returns>
    /// <remarks>
    /// Perf: the 128-bit product cannot overflow (|count| and factor are below 2⁶³ and 2³⁰), so the range check
    /// replaces a <c>checked</c> multiplication that would throw and be caught on every refused value.
    /// </remarks>
    private static bool _TryScale(long count, long factor, out Timestamp timestamp) =>
        _TryFromWide((Int128)count * factor, out timestamp);

    /// <summary>Narrows a nanosecond count computed in 128 bits to a timestamp.</summary>
    /// <param name="nanos">Nanoseconds since the epoch, possibly outside the signed 64-bit range.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="nanos"/> does not fit a signed 64-bit integer.</returns>
    private static bool _TryFromWide(Int128 nanos, out Timestamp timestamp)
    {
        if (nanos < long.MinValue || nanos > long.MaxValue)
        {
            timestamp = default;
            return false;
        }

        timestamp = new Timestamp((long)nanos);
        return true;
    }

    #endregion

    #region ISpanParsable / IParsable

    /// <inheritdoc/>
    static bool ISpanParsable<Timestamp>.TryParse(
        ReadOnlySpan<char> s, IFormatProvider? provider, out Timestamp result)
        => TryParse(s, out result);

    /// <inheritdoc/>
    static Timestamp ISpanParsable<Timestamp>.Parse(
        ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (!TryParse(s, out Timestamp result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid Timestamp."));
        }
        return result;
    }

    /// <inheritdoc/>
    static bool IParsable<Timestamp>.TryParse(
        string? s, IFormatProvider? provider, out Timestamp result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    /// <inheritdoc/>
    static Timestamp IParsable<Timestamp>.Parse(
        string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!TryParse(s.AsSpan(), out Timestamp result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(s)}' is not a valid Timestamp."));
        }
        return result;
    }

    #endregion

    #region Arithmetic

    /// <summary>Adds a <see cref="TimeSpan"/> to the timestamp.</summary>
    public static Timestamp operator +(Timestamp ts, TimeSpan duration) => Add(ts, duration);
    /// <summary>Subtracts a <see cref="TimeSpan"/> from the timestamp.</summary>
    public static Timestamp operator -(Timestamp ts, TimeSpan duration) => Subtract(ts, duration);
    /// <summary>Returns the duration between two timestamps, cut toward zero to 100 ns ticks; see
    /// <see cref="Subtract(Timestamp, Timestamp)"/>.</summary>
    public static TimeSpan operator -(Timestamp a, Timestamp b) => Subtract(a, b);

    /// <summary>Adds a <see cref="TimeSpan"/> to a timestamp.</summary>
    /// <param name="ts">The timestamp.</param>
    /// <param name="duration">The duration; negative moves back.</param>
    /// <returns><paramref name="ts"/> plus <paramref name="duration"/>.</returns>
    /// <remarks>Uses <c>Ticks * 100</c> for exact nanosecond conversion (1 tick = 100 ns).</remarks>
    /// <exception cref="OverflowException">The result overflows the nanosecond range.</exception>
    public static Timestamp Add(Timestamp ts, TimeSpan duration)
    {
        long deltaNanos = checked(duration.Ticks * 100);
        return new Timestamp(checked(ts.AsNanos + deltaNanos));
    }

    /// <summary>Subtracts a <see cref="TimeSpan"/> from a timestamp.</summary>
    /// <param name="ts">The timestamp.</param>
    /// <param name="duration">The duration; negative moves forward.</param>
    /// <returns><paramref name="ts"/> minus <paramref name="duration"/>.</returns>
    /// <remarks>Uses <c>Ticks * 100</c> for exact nanosecond conversion (1 tick = 100 ns).</remarks>
    /// <exception cref="OverflowException">The result overflows the nanosecond range.</exception>
    public static Timestamp Subtract(Timestamp ts, TimeSpan duration)
    {
        long deltaNanos = checked(duration.Ticks * 100);
        return new Timestamp(checked(ts.AsNanos - deltaNanos));
    }
    /// <summary>Returns the duration between two timestamps as a <see cref="TimeSpan"/>.</summary>
    /// <param name="a">The later timestamp for a positive duration.</param>
    /// <param name="b">The earlier timestamp for a positive duration.</param>
    /// <returns><paramref name="a"/> − <paramref name="b"/>, cut toward zero to whole 100 ns ticks.</returns>
    /// <remarks>
    /// A <see cref="TimeSpan"/> counts 100 ns ticks, so the nanoseconds below 100 are cut toward zero (150 ns gives 100
    /// ns). Use
    /// <see cref="SubtractNanos"/> for the exact difference.
    /// </remarks>
    /// <exception cref="OverflowException">The nanosecond delta overflows a signed 64-bit integer.</exception>
    public static TimeSpan Subtract(Timestamp a, Timestamp b) => TimeSpan.FromTicks(SubtractNanos(a, b) / 100);

    /// <summary>Returns the exact difference <paramref name="a"/> − <paramref name="b"/> in nanoseconds.</summary>
    /// <param name="a">The later timestamp for a positive result.</param>
    /// <param name="b">The earlier timestamp for a positive result.</param>
    /// <returns>The signed difference; negative when <paramref name="b"/> is later.</returns>
    /// <exception cref="OverflowException">The difference does not fit a signed 64-bit integer.</exception>
    public static long SubtractNanos(Timestamp a, Timestamp b) => checked(a.AsNanos - b.AsNanos);

    #endregion

    #region Binary Form

    /// <summary>Creates a timestamp from the first 8 bytes of <paramref name="bytes"/>: nanoseconds, big-endian two's
    /// complement.</summary>
    /// <param name="bytes">At least 8 bytes; further bytes are ignored.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when fewer than 8 bytes are available.</returns>
    /// <remarks>Reads the form <see cref="TryWrite"/> writes.</remarks>
    public static bool TryFromBytes(ReadOnlySpan<byte> bytes, out Timestamp timestamp)
    {
        if (bytes.Length < 8)
        {
            timestamp = default;
            return false;
        }

        timestamp = new Timestamp(BinaryPrimitives.ReadInt64BigEndian(bytes));
        return true;
    }

    /// <summary>Creates a timestamp from the first 8 bytes of <paramref name="bytes"/>.</summary>
    /// <param name="bytes">At least 8 bytes.</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="ArgumentException">Fewer than 8 bytes are available.</exception>
    public static Timestamp FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (!TryFromBytes(bytes, out Timestamp timestamp))
        {
            throw new ArgumentException("Timestamp requires at least 8 bytes.", nameof(bytes));
        }

        return timestamp;
    }

    /// <summary>
    /// Writes the raw nanosecond value as 8-byte big-endian; <see langword="false"/> and 0 when the destination is
    /// shorter. A plain method (no interface) because every caller names the concrete type. <see cref="TryFromBytes"/>
    /// reads it.
    /// </summary>
    /// <param name="destination">Target buffer of at least 8 bytes.</param>
    /// <param name="bytesWritten">8 when the method returns <see langword="true"/>; 0 otherwise.</param>
    /// <returns><see langword="false"/> when <paramref name="destination"/> is shorter than 8 bytes; nothing is written
    /// then.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWrite(Span<byte> destination, out int bytesWritten)
    {
        if (destination.Length < 8)
        {
            bytesWritten = 0;
            return false;
        }
        BinaryPrimitives.WriteInt64BigEndian(destination, AsNanos);
        bytesWritten = 8;
        return true;
    }

    #endregion

    #region ISpanFormattable

    /// <inheritdoc/>
    /// <exception cref="FormatException"><paramref name="format"/> is not empty: a timestamp has no format
    /// options.</exception>
    public bool TryFormat(
        Span<char> destination, out int charsWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        // Read before the length check, as the hex types do, so a wrong specifier fails also on a short buffer.
        HexDigits.RequireNoOptions(format, "A timestamp");
        if (destination.Length < MaxFormattedLength)
        {
            charsWritten = 0;
            return false;
        }

        long secs = Secs;
        int nanos = SubsecNanos;

        // Normalize so nanos is always in [0, 999_999_999]
        if (nanos < 0)
        {
            secs -= 1;
            nanos += (int)_NanosPerSecond;
        }

        // Invariant: ±2^63 ns span 1677-09-21 to 2262-04-11, inside the DateTimeOffset range, so the tick sum neither
        // overflows
        // nor leaves the range for any timestamp.
        DateTimeOffset dto = new(DateTimeOffset.UnixEpoch.Ticks + (secs * TimeSpan.TicksPerSecond), TimeSpan.Zero);

        // Write UTC as yyyy-MM-ddTHH:mm:ss.nnnnnnnnnZ: 'T' between date and time, nine fraction digits, 'Z' for UTC.
        int pos = 0;
        _Write4Digits(dto.Year, destination[pos..]);
        pos += 4;
        destination[pos++] = '-';
        _Write2Digits(dto.Month, destination[pos..]);
        pos += 2;
        destination[pos++] = '-';
        _Write2Digits(dto.Day, destination[pos..]);
        pos += 2;
        // ISO 8601 'T' separator between date and time
        destination[pos++] = 'T';
        _Write2Digits(dto.Hour, destination[pos..]);
        pos += 2;
        destination[pos++] = ':';
        _Write2Digits(dto.Minute, destination[pos..]);
        pos += 2;
        destination[pos++] = ':';
        _Write2Digits(dto.Second, destination[pos..]);
        pos += 2;
        destination[pos++] = '.';
        _WriteNanos(nanos, destination[pos..]);
        pos += 9;
        // Trailing 'Z' indicates UTC (ISO 8601)
        destination[pos++] = 'Z';

        charsWritten = pos;
        return true;
    }

    #endregion

    #region IUtf8SpanFormattable

    /// <inheritdoc/>
    /// <exception cref="FormatException"><paramref name="format"/> is not empty: a timestamp has no format
    /// options.</exception>
    public bool TryFormat(
        Span<byte> utf8Destination, out int bytesWritten,
        ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        HexDigits.RequireNoOptions(format, "A timestamp");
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
    /// Character count of the default text (always 30, exact); lets a caller size a buffer once. Kept without an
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
        // UTC ISO 8601 format is always exactly 30 chars: yyyy-MM-ddTHH:mm:ss.nnnnnnnnnZ
        size = MaxFormattedLength;
        return true;
    }

    #endregion

    #region Convenience Formatting

    /// <summary>Writes the ISO 8601 UTC timestamp into the destination span.</summary>
    /// <param name="destination">Target buffer of at least <see cref="MaxFormattedLength"/> characters.</param>
    /// <returns>The characters written; 0 when <paramref name="destination"/> is too short, and nothing is written
    /// then.</returns>
    public int FormatInto(Span<char> destination)
    {
        TryFormat(destination, out int written, default, null);
        return written;
    }

    /// <summary>Returns the formatted timestamp as a new string.</summary>
    /// <remarks>
    /// Allocates exactly the result string (the text is built on the stack first). Use <see cref="FormatInto"/> or
    /// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> when the caller owns a
    /// buffer.
    /// </remarks>
    /// <returns>The 30-character text, such as <c>2023-11-14T22:13:20.000000000Z</c>.</returns>
    public string Format()
    {
        Span<char> buf = stackalloc char[MaxFormattedLength];
        TryFormat(buf, out int written, default, null);
        return new string(buf[..written]);
    }

    /// <inheritdoc/>
    /// <exception cref="FormatException"><paramref name="format"/> is not empty: a timestamp has no format
    /// options.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        HexDigits.RequireNoOptions(format, "A timestamp");
        return Format();
    }

    /// <inheritdoc/>
    public override string ToString() => Format();

    #endregion

    #region Equality & Comparison

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(Timestamp other) => AsNanos.CompareTo(other.AsNanos);

    /// <inheritdoc/>
    int IComparable.CompareTo(object? obj)
    {
        if (obj is null) { return 1; }
        if (obj is Timestamp other) { return CompareTo(other); }
        throw new ArgumentException(Invariant($"Object must be of type {nameof(Timestamp)}."), nameof(obj));
    }

    #endregion

    #region Operators

    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <(Timestamp left, Timestamp right) => left.AsNanos < right.AsNanos;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >(Timestamp left, Timestamp right) => left.AsNanos > right.AsNanos;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is less than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator <=(Timestamp left, Timestamp right) => left.AsNanos <= right.AsNanos;
    /// <summary>Returns <see langword="true"/> if <paramref name="left"/> is greater than or equal to
    /// <paramref name="right"/>.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true"/> if the condition holds; otherwise <see langword="false"/>.</returns>
    public static bool operator >=(Timestamp left, Timestamp right) => left.AsNanos >= right.AsNanos;

    #endregion

    #region Private Helpers

    /// <summary>Writes exactly 4 decimal digits, zero-padded.</summary>
    /// <param name="value">0 to 9999; the year of a timestamp lies within 1677 to 2262.</param>
    /// <param name="dest">Target with room for 4 characters; the caller checked the whole length first.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _Write4Digits(int value, Span<char> dest)
    {
        dest[0] = (char)('0' + value / 1000);
        dest[1] = (char)('0' + (value / 100) % 10);
        dest[2] = (char)('0' + (value / 10) % 10);
        dest[3] = (char)('0' + value % 10);
    }

    /// <summary>Writes exactly 2 decimal digits, zero-padded.</summary>
    /// <param name="value">0 to 99: a month, day, hour, minute, or second.</param>
    /// <param name="dest">Target with room for 2 characters; the caller checked the whole length first.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _Write2Digits(int value, Span<char> dest)
    {
        dest[0] = (char)('0' + value / 10);
        dest[1] = (char)('0' + value % 10);
    }

    /// <summary>Writes the nanoseconds of a second as exactly 9 digits, zero-padded.</summary>
    /// <param name="nanos">0 to 999,999,999; the caller normalized a negative fraction first.</param>
    /// <param name="dest">Target with room for 9 characters; the caller checked the whole length first.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _WriteNanos(int nanos, Span<char> dest)
    {
        // Always write exactly 9 digits, zero-padded
        for (int i = 8; i >= 0; i--)
        {
            dest[i] = (char)('0' + nanos % 10);
            nanos /= 10;
        }
    }

    /// <summary>Parses exactly 4 decimal digits.</summary>
    /// <param name="s">At least 4 characters; the caller checked the text length.</param>
    /// <param name="value">The number when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when one of the 4 characters is no digit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _TryParse4Digits(ReadOnlySpan<char> s, out int value)
    {
        value = 0;
        for (int i = 0; i < 4; i++)
        {
            char c = s[i];
            if (c < '0' || c > '9') { return false; }
            value = value * 10 + (c - '0');
        }
        return true;
    }

    /// <summary>Parses exactly 2 decimal digits.</summary>
    /// <param name="s">At least 2 characters; the caller checked the text length.</param>
    /// <param name="value">The number when the method returns <see langword="true"/>; 0 otherwise.</param>
    /// <returns><see langword="false"/> when one of the 2 characters is no digit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _TryParse2Digits(ReadOnlySpan<char> s, out int value)
    {
        char c0 = s[0]; char c1 = s[1];
        if (c0 < '0' || c0 > '9' || c1 < '0' || c1 > '9') { value = 0; return false; }
        value = (c0 - '0') * 10 + (c1 - '0');
        return true;
    }

    /// <summary>Parses exactly 9 decimal digits: the nanoseconds of a second.</summary>
    /// <param name="s">At least 9 characters; the caller checked the text length.</param>
    /// <param name="value">The number, 0 to 999,999,999, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when one of the 9 characters is no digit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _TryParse9Digits(ReadOnlySpan<char> s, out int value)
    {
        value = 0;
        for (int i = 0; i < 9; i++)
        {
            char c = s[i];
            if (c < '0' || c > '9') { return false; }
            value = value * 10 + (c - '0');
        }
        return true;
    }
    #endregion
}

