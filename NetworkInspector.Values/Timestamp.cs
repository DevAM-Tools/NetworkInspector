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

    /// <summary>Minimum representable timestamp (<c>1677-09-21T00:12:43.145224192Z</c>).</summary>
    public static Timestamp MinValue => new(long.MinValue);

    /// <summary>Maximum representable timestamp (<c>2262-04-11T23:47:16.854775807Z</c>).</summary>
    public static Timestamp MaxValue => new(long.MaxValue);

    /// <summary>Nanoseconds per second.</summary>
    private const long _NanosPerSecond = 1_000_000_000;

    /// <summary>Nanoseconds per minute.</summary>
    private const long _NanosPerMinute = 60L * _NanosPerSecond;

    /// <summary>Seconds in one 24-hour day.</summary>
    private const long _SecondsPerDay = 86_400L;

    /// <summary>Nanoseconds per millisecond.</summary>
    private const long _NanosPerMilli = 1_000_000;

    /// <summary>Nanoseconds per microsecond.</summary>
    private const long _NanosPerMicro = 1_000;

    /// <summary>Shortest valid timestamp text (<c>yyyy-MM-dd HH:mm:ss</c>).</summary>
    private const int _MinTextLength = 19;

    /// <summary>Longest valid timestamp text (<c>yyyy-MM-ddTHH:mm:ss.nnnnnnnnn+HH:mm</c>).</summary>
    private const int _MaxTextLength = 35;

    /// <summary>Length of the fixed head <c>yyyy-MM-ddTHH:mm:ss</c>.</summary>
    private const int _HeadLength = 19;

    /// <summary>Maximum number of fractional second digits accepted.</summary>
    private const int _MaxFractionDigits = 9;

    /// <summary>Powers of ten used to right-pad 1..9 fraction digits to nanoseconds.</summary>
    private static readonly int[] _Pow10 =
    [
        1, 10, 100, 1_000, 10_000, 100_000, 1_000_000, 10_000_000, 100_000_000, 1_000_000_000,
    ];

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

    /// <summary>Creates a timestamp from UTC calendar fields when valid and within the nanosecond range.</summary>
    /// <param name="civil">UTC calendar fields.</param>
    /// <param name="timestamp">The timestamp when the method returns <see langword="true"/>; <see langword="default"/>
    /// otherwise.</param>
    /// <returns><see langword="true"/> when all fields are valid and inside the timestamp range.</returns>
    public static bool TryFromCivil(CivilTime civil, out Timestamp timestamp)
    {
        if (civil.Year is < 1677 or > 2262 || !CivilTime.TryCheckFields(civil, out _))
        {
            timestamp = default;
            return false;
        }

        return _TryFromWide(CivilTime.LocalNanos(civil), out timestamp);
    }

    /// <summary>Creates a timestamp from UTC calendar fields.</summary>
    /// <param name="civil">UTC calendar fields.</param>
    /// <returns>The timestamp.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A calendar field or the resulting instant is out of
    /// range.</exception>
    public static Timestamp FromCivil(CivilTime civil)
    {
        if (civil.Year is < 1677 or > 2262)
        {
            throw new ArgumentOutOfRangeException(nameof(civil), civil.Year, "Year is outside the timestamp range.");
        }

        if (!CivilTime.TryCheckFields(civil, out string? invalidField))
        {
            throw new ArgumentOutOfRangeException(
                invalidField,
                Invariant($"Calendar field '{invalidField}' is out of range."));
        }

        if (!_TryFromWide(CivilTime.LocalNanos(civil), out Timestamp timestamp))
        {
            throw new ArgumentOutOfRangeException(nameof(civil), "Civil time overflows the nanosecond timestamp range.");
        }

        return timestamp;
    }

    /// <summary>Converts this timestamp to UTC calendar fields in the proleptic Gregorian calendar.</summary>
    /// <returns>UTC calendar fields with non-negative time-of-day and nanosecond fields even before 1970.</returns>
    public CivilTime ToCivil()
    {
        long secs = Secs;
        int nanos = SubsecNanos;
        if (nanos < 0)
        {
            secs -= 1;
            nanos += (int)_NanosPerSecond;
        }

        long days = secs / _SecondsPerDay;
        long secOfDay = secs % _SecondsPerDay;
        if (secOfDay < 0)
        {
            days -= 1;
            secOfDay += _SecondsPerDay;
        }

        (int year, int month, int day) = CivilTime.CivilFromDays(days);
        int hour = (int)(secOfDay / 3600);
        int rem = (int)(secOfDay % 3600);
        int minute = rem / 60;
        int second = rem % 60;
        return new CivilTime(year, month, day, hour, minute, second, nanos);
    }

    /// <summary>
    /// Parses an RFC 3339 date-time (<c>yyyy-MM-ddTHH:mm:ss[.fraction](Z|±HH:mm)</c>); <c>T</c> and <c>Z</c> may be
    /// lower case, fractional seconds may carry 1 to 9 digits, and space, tab, CR, and LF around the text are ignored.
    /// </summary>
    /// <param name="text">Input text to parse under <see cref="TimeParseOptions.Rfc3339"/>.</param>
    /// <param name="result">The parsed timestamp when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; <see langword="false"/> for any malformed input.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out Timestamp result) =>
        TryParse(text, TimeParseOptions.Rfc3339, out result);

    /// <summary>
    /// Parses a timestamp using explicit <paramref name="options"/> (<see cref="TimeParseOptions.Rfc3339"/> or
    /// <see cref="TimeParseOptions.ShortForms"/>).
    /// </summary>
    /// <param name="text">Input text to parse.</param>
    /// <param name="options">Parsing options for separator and optional zone.</param>
    /// <param name="result">The parsed timestamp when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; <see langword="false"/> otherwise.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, TimeParseOptions options, out Timestamp result)
    {
        text = text.Trim(HexDigits.Surrounding);
        result = default;
        if (text.Length is < _MinTextLength or > _MaxTextLength)
        {
            return false;
        }

        char separator = text[10];
        bool validSeparator = separator is 'T' or 't' || (options.AllowShortForms && separator == ' ');
        if (text[4] != '-' || text[7] != '-' || !validSeparator || text[13] != ':' || text[16] != ':')
        {
            return false;
        }

        if (!_TryParse4Digits(text[0..4], out int year)
            || !_TryParse2Digits(text[5..7], out int month)
            || !_TryParse2Digits(text[8..10], out int day)
            || !_TryParse2Digits(text[11..13], out int hour)
            || !_TryParse2Digits(text[14..16], out int minute)
            || !_TryParse2Digits(text[17..19], out int second))
        {
            return false;
        }

        ReadOnlySpan<char> tail = text[_HeadLength..];
        if (!_TryParseFraction(tail, out int nanos, out ReadOnlySpan<char> zone))
        {
            return false;
        }

        if (!_TryParseZone(zone, options, out int offsetMinutes))
        {
            return false;
        }

        CivilTime civil = new(year, month, day, hour, minute, second, nanos);
        if (!CivilTime.TryCheckFields(civil, out _))
        {
            return false;
        }

        Int128 instant = CivilTime.LocalNanos(civil) - ((Int128)offsetMinutes * _NanosPerMinute);
        return _TryFromWide(instant, out result);
    }

    /// <summary>Parses a timestamp using explicit <paramref name="options"/>.</summary>
    /// <param name="text">Input text to parse.</param>
    /// <param name="options">Parsing options.</param>
    /// <returns>The parsed timestamp.</returns>
    /// <exception cref="FormatException"><paramref name="text"/> is not a valid timestamp.</exception>
    public static Timestamp Parse(ReadOnlySpan<char> text, TimeParseOptions options)
    {
        if (!TryParse(text, options, out Timestamp result))
        {
            throw new FormatException(Invariant($"Input '{InputQuote.Of(text)}' is not a valid Timestamp."));
        }

        return result;
    }

    /// <summary>Parses a timestamp string using explicit <paramref name="options"/>.</summary>
    /// <param name="text">Input text to parse.</param>
    /// <param name="options">Parsing options.</param>
    /// <returns>The parsed timestamp.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not a valid timestamp.</exception>
    public static Timestamp Parse(string text, TimeParseOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Parse(text.AsSpan(), options);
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
        return TryFormat(destination, out charsWritten, TimeTextOptions.Default);
    }

    /// <summary>Formats this timestamp into <paramref name="destination"/> using <paramref name="options"/>.</summary>
    /// <param name="destination">Target buffer of at least <see cref="GetFormattedLength(TimeTextOptions)"/>
    /// characters.</param>
    /// <param name="charsWritten">Characters written on success; 0 when <paramref name="destination"/> is too
    /// short.</param>
    /// <param name="options">Formatting switches.</param>
    /// <returns><see langword="true"/> when formatted; <see langword="false"/> without modifying
    /// <paramref name="destination"/> when too short.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten, TimeTextOptions options)
    {
        int needed = GetFormattedLength(options);
        if (destination.Length < needed)
        {
            charsWritten = 0;
            return false;
        }

        CivilTime civil = ToCivil();
        int pos = 0;
        _Write4Digits(civil.Year, destination[pos..]);
        pos += 4;
        destination[pos++] = '-';
        _Write2Digits(civil.Month, destination[pos..]);
        pos += 2;
        destination[pos++] = '-';
        _Write2Digits(civil.Day, destination[pos..]);
        pos += 2;
        destination[pos++] = options.SpaceSeparator
            ? ' '
            : 'T';
        _Write2Digits(civil.Hour, destination[pos..]);
        pos += 2;
        destination[pos++] = ':';
        _Write2Digits(civil.Minute, destination[pos..]);
        pos += 2;
        destination[pos++] = ':';
        _Write2Digits(civil.Second, destination[pos..]);
        pos += 2;
        destination[pos++] = '.';
        _WriteNanos(civil.Nanosecond, destination[pos..]);
        pos += 9;
        if (!options.NoZoneMark)
        {
            destination[pos++] = 'Z';
        }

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
        return TryFormat(utf8Destination, out bytesWritten, TimeTextOptions.Default);
    }

    /// <summary>Formats this timestamp as ASCII UTF-8 bytes using <paramref name="options"/>.</summary>
    /// <param name="utf8Destination">Target buffer of at least <see cref="GetFormattedLength(TimeTextOptions)"/>
    /// bytes.</param>
    /// <param name="bytesWritten">Bytes written on success; 0 when <paramref name="utf8Destination"/> is too
    /// short.</param>
    /// <param name="options">Formatting switches.</param>
    /// <returns><see langword="true"/> when formatted; <see langword="false"/> without modifying
    /// <paramref name="utf8Destination"/> when too short.</returns>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, TimeTextOptions options)
    {
        int needed = GetFormattedLength(options);
        if (utf8Destination.Length < needed)
        {
            bytesWritten = 0;
            return false;
        }

        Span<char> chars = stackalloc char[MaxFormattedLength];
        _ = TryFormat(chars, out int written, options);
        for (int i = 0; i < written; i++)
        {
            utf8Destination[i] = (byte)chars[i];
        }

        bytesWritten = written;
        return true;
    }

    #endregion

    #region String Size

    /// <summary>Returns the exact character/UTF-8 byte length for <paramref name="options"/>: 30, or 29 without the
    /// zone mark.</summary>
    /// <param name="options">Formatting switches.</param>
    /// <returns>Exact formatted length.</returns>
    public static int GetFormattedLength(TimeTextOptions options) => options.NoZoneMark
        ? MaxFormattedLength - 1
        : MaxFormattedLength;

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
    public int FormatInto(Span<char> destination) => FormatInto(destination, TimeTextOptions.Default);

    /// <summary>Writes the timestamp into <paramref name="destination"/> using <paramref name="options"/>.</summary>
    /// <param name="destination">Target buffer of at least <see cref="GetFormattedLength(TimeTextOptions)"/>
    /// characters.</param>
    /// <param name="options">Formatting switches.</param>
    /// <returns>The characters written; 0 when <paramref name="destination"/> is too short.</returns>
    public int FormatInto(Span<char> destination, TimeTextOptions options)
    {
        _ = TryFormat(destination, out int written, options);
        return written;
    }

    /// <summary>Returns the formatted timestamp as a new string.</summary>
    /// <remarks>
    /// Allocates exactly the result string (the text is built on the stack first). Use
    /// <see cref="FormatInto(Span{char})"/> or
    /// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> when the caller owns a
    /// buffer.
    /// </remarks>
    /// <returns>The 30-character text, such as <c>2023-11-14T22:13:20.000000000Z</c>.</returns>
    public string Format() => Format(TimeTextOptions.Default);

    /// <summary>Returns the formatted timestamp as a new string using <paramref name="options"/>.</summary>
    /// <param name="options">Formatting switches.</param>
    /// <returns>The formatted text (30 characters, or 29 without the zone mark).</returns>
    public string Format(TimeTextOptions options)
    {
        Span<char> buf = stackalloc char[MaxFormattedLength];
        _ = TryFormat(buf, out int written, options);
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

    /// <summary>Parses an optional fractional second (<c>.</c> followed by 1 to 9 ASCII digits).</summary>
    private static bool _TryParseFraction(ReadOnlySpan<char> tail, out int nanos, out ReadOnlySpan<char> zone)
    {
        if (tail.IsEmpty || tail[0] != '.')
        {
            nanos = 0;
            zone = tail;
            return true;
        }

        ReadOnlySpan<char> digits = tail[1..];
        int value = 0;
        int count = 0;
        while (count < digits.Length)
        {
            char c = digits[count];
            if (c is < '0' or > '9')
            {
                break;
            }

            if (count == _MaxFractionDigits)
            {
                nanos = 0;
                zone = default;
                return false;
            }

            value = (value * 10) + (c - '0');
            count++;
        }

        if (count == 0)
        {
            nanos = 0;
            zone = default;
            return false;
        }

        nanos = value * _Pow10[_MaxFractionDigits - count];
        zone = digits[count..];
        return true;
    }

    /// <summary>Parses the trailing RFC 3339 zone (<c>Z</c>/<c>z</c>, <c>±HH:mm</c>, or empty in short
    /// forms).</summary>
    private static bool _TryParseZone(ReadOnlySpan<char> zone, TimeParseOptions options, out int offsetMinutes)
    {
        if (zone.Length == 1 && zone[0] is 'Z' or 'z')
        {
            offsetMinutes = 0;
            return true;
        }

        if (zone.IsEmpty && options.AllowShortForms)
        {
            offsetMinutes = 0;
            return true;
        }

        if (zone.Length == 6 && zone[0] is '+' or '-' && zone[3] == ':'
            && _TryParse2Digits(zone[1..3], out int hours)
            && _TryParse2Digits(zone[4..6], out int minutes)
            && hours <= 23 && minutes <= 59)
        {
            int magnitude = (hours * 60) + minutes;
            offsetMinutes = zone[0] == '-'
                ? -magnitude
                : magnitude;
            return true;
        }

        offsetMinutes = 0;
        return false;
    }
    #endregion
}

