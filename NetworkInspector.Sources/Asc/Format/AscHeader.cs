// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc.Format;

/// <summary>
/// Parsed representation of an ASC file header.
/// Contains metadata extracted from the header lines before the first data event.
/// Not thread-safe: one scan thread feeds it line by line through <see cref="TryParseLine"/> and only reads it
/// afterwards.
/// </summary>
internal sealed class AscHeader
{
    #region Properties

    /// <summary>
    /// Base for numeric values in the file: 16 for hex, 10 for dec.
    /// Default is hex (16) if not specified in the file.
    /// </summary>
    internal int NumericBase { get; set; } = 16;

    /// <summary>
    /// Timestamp format: <c>"absolute"</c> (offsets from trigger block start)
    /// or <c>"relative"</c> (deltas between events).
    /// Default is <c>"absolute"</c>.
    /// </summary>
    internal string TimestampFormat { get; set; } = "absolute";

    /// <summary>
    /// Whether internal events are logged in this file.
    /// </summary>
    internal bool InternalEventsLogged
    {
        get; set;
    }

    /// <summary>
    /// The date/time string from the <c>date</c> header line.
    /// Null if no date line was present.
    /// </summary>
    internal string? DateString
    {
        get; set;
    }

    /// <summary>
    /// Parsed start timestamp in nanoseconds since the Unix epoch, derived from the date header; a parsable date on the
    /// <c>Begin Triggerblock</c> line replaces it. Zero if the date could not be parsed or was not present.
    /// </summary>
    internal long StartUnixNanos
    {
        get; set;
    }

    /// <summary>
    /// Absolute log time from <c>// &lt;time&gt; previous log file:</c>, when that comment is present.
    /// Used as the starting clock only when timestamps are relative.
    /// </summary>
    internal AscTimestamp? PreviousLogAbsolute
    {
        get; private set;
    }

    /// <summary>
    /// Timezone used to interpret the SYSTEMTIME-style fields parsed from the
    /// <c>date</c> header line. Defaults to <see cref="TimeZoneInfo.Utc"/> for
    /// machine-independent reproducibility; callers (AscSource / AscStreamSource)
    /// override this from <c>AscSourceOptions.TimestampTimeZone</c> before feeding lines.
    /// </summary>
    internal TimeZoneInfo TimestampTimeZone { get; set; } = TimeZoneInfo.Utc;

    /// <summary>
    /// File format version string (from <c>// version X.Y.Z</c> comment).
    /// Null if not present.
    /// </summary>
    internal string? Version
    {
        get; set;
    }

    #endregion

    #region Parsing

    /// <summary>
    /// Attempts to parse a single header line from raw ASCII bytes and update this header instance.
    /// Returns <c>true</c> if the line was consumed as a header line,
    /// <c>false</c> if it is a data line (the header section is over).
    /// </summary>
    /// <param name="line">A trimmed ASC line as raw ASCII bytes.</param>
    /// <returns><c>true</c> if the line was a header line; <c>false</c> if the header section ended.</returns>
    internal bool TryParseLine(ReadOnlySpan<byte> line)
    {
        // Strip leading UTF-8 BOM (EF BB BF) if present on line 1.
        if (line.Length >= 3 && line[0] == 0xEF && line[1] == 0xBB && line[2] == 0xBF)
        {
            line = AscTokenizerBytes.TrimAscii(line[3..]);
        }

        if (line.IsEmpty)
        {
            return true; // blank lines in the header are allowed
        }

        // Comment lines (// or ;) are part of the header
        if (line[0] == (byte)';')
        {
            return true;
        }

        if (line.Length >= 2 && line[0] == (byte)'/' && line[1] == (byte)'/')
        {
            _ParseComment(line);
            return true;
        }

        // "date <datetime_string>" (space or tab separator)
        if (_StartsWithKeyword(line, "date"u8))
        {
            ReadOnlySpan<byte> datePart = AscTokenizerBytes.TrimAscii(line[5..]);
            // Decode UTF-8 when valid (preserving UTF-8 "Mär"), falling back to Latin-1 for Windows-1252 "Mär" (0xE4).
            DateString = _DecodeDateBytes(datePart);
            StartUnixNanos = AscDateParser.TryParseToUnixNanos(DateString, TimestampTimeZone);
            return true;
        }

        // "base hex|dec [timestamps absolute|relative]" (space or tab separator)
        if (_StartsWithKeyword(line, "base"u8))
        {
            _ParseBaseLine(line);
            return true;
        }

        // "[no] internal events logged"
        if (_EndsWithAsciiIgnoreCase(line, "internal events logged"u8))
        {
            InternalEventsLogged = !_StartsWithKeyword(line, "no"u8);
            return true;
        }

        // "Begin Triggerblock" ends the header; optional date on the same line updates StartUnixNanos.
        // Zero means the date did not parse, so a missing trigger date leaves the header date in place.
        if (AscLineClassifier.StartsWithAsciiIgnoreCase(line, "Begin Triggerblock"u8))
        {
            ReadOnlySpan<byte> rest = AscTokenizerBytes.TrimStartAscii(line[18..]);
            if (!rest.IsEmpty)
            {
                string triggerDate = _DecodeDateBytes(rest);
                long triggerNanos = AscDateParser.TryParseToUnixNanos(triggerDate, TimestampTimeZone);
                if (triggerNanos != 0)
                {
                    StartUnixNanos = triggerNanos;
                }
            }

            return false; // Header section ends here
        }

        // A line starting with a digit or '-' is a data line → header is over
        if ((line[0] >= (byte)'0' && line[0] <= (byte)'9') || line[0] == (byte)'-')
        {
            return false;
        }

        // Unknown header line — consume and ignore
        return true;
    }

    /// <summary>
    /// Parses the <c>base</c> line: <c>base hex|dec [timestamps absolute|relative]</c>.
    /// </summary>
    private void _ParseBaseLine(ReadOnlySpan<byte> line)
    {
        // Skip "base " and any additional leading whitespace
        ReadOnlySpan<byte> rest = AscTokenizerBytes.TrimStartAscii(line[5..]);

        // First token: "hex" or "dec"
        int spaceIdx = rest.IndexOfAny((byte)' ', (byte)'\t');
        ReadOnlySpan<byte> baseToken = spaceIdx >= 0 ? rest[..spaceIdx] : rest;

        if (baseToken.Length == 3 && AscLineClassifier.StartsWithAsciiIgnoreCase(baseToken, "hex"u8))
        {
            NumericBase = 16;
        }
        else if (baseToken.Length == 3 && AscLineClassifier.StartsWithAsciiIgnoreCase(baseToken, "dec"u8))
        {
            NumericBase = 10;
        }

        // Optional: "timestamps absolute|relative"
        if (spaceIdx >= 0)
        {
            ReadOnlySpan<byte> remaining = AscTokenizerBytes.TrimStartAscii(rest[(spaceIdx + 1)..]);
            if (AscLineClassifier.StartsWithAsciiIgnoreCase(remaining, "timestamps"u8))
            {
                ReadOnlySpan<byte> tsRest = AscTokenizerBytes.TrimStartAscii(remaining[10..]);
                if (AscLineClassifier.StartsWithAsciiIgnoreCase(tsRest, "absolute"u8))
                {
                    TimestampFormat = "absolute";
                }
                else if (AscLineClassifier.StartsWithAsciiIgnoreCase(tsRest, "relative"u8))
                {
                    TimestampFormat = "relative";
                }
            }
        }
    }

    /// <summary>
    /// Parses a <c>//</c> comment line for version information.
    /// </summary>
    private void _ParseComment(ReadOnlySpan<byte> line)
    {
        // Skip "//" and leading whitespace
        ReadOnlySpan<byte> content = AscTokenizerBytes.TrimStartAscii(line[2..]);
        if (_StartsWithKeyword(content, "version"u8))
        {
            Version = _ByteSpanToString(AscTokenizerBytes.TrimAscii(content[8..]));
            return;
        }

        // "// <time> previous log file: <filename>" — the time is absolute seconds, even in a relative file.
        int space = content.IndexOfAny((byte)' ', (byte)'\t');
        if (space <= 0)
        {
            return;
        }

        ReadOnlySpan<byte> timeToken = content[..space];
        ReadOnlySpan<byte> rest = AscTokenizerBytes.TrimStartAscii(content[(space + 1)..]);
        if (AscTimestamp.TryParse(timeToken, out AscTimestamp stamp)
            && AscLineClassifier.StartsWithAsciiIgnoreCase(rest, "previous log file:"u8))
        {
            PreviousLogAbsolute = stamp;
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Case-insensitive ASCII suffix check on byte spans.
    /// </summary>
    private static bool _EndsWithAsciiIgnoreCase(ReadOnlySpan<byte> span, ReadOnlySpan<byte> suffix)
    {
        if (span.Length < suffix.Length)
        {
            return false;
        }

        return AscLineClassifier.StartsWithAsciiIgnoreCase(span[^suffix.Length..], suffix);
    }

    /// <summary>
    /// Converts a pure-ASCII byte span to a managed string.
    /// Called only for header-level strings (date, version) that are allocated once per file open
    /// — the one-time allocation is acceptable here.
    /// </summary>
    private static string _ByteSpanToString(ReadOnlySpan<byte> span) =>
        System.Text.Encoding.ASCII.GetString(span);

    /// <summary>
    /// Returns true when <paramref name="span"/> starts with <paramref name="keyword"/> followed by space or tab.
    /// </summary>
    private static bool _StartsWithKeyword(ReadOnlySpan<byte> span, ReadOnlySpan<byte> keyword) =>
        span.Length > keyword.Length
        && (span[keyword.Length] == (byte)' ' || span[keyword.Length] == (byte)'\t')
        && AscLineClassifier.StartsWithAsciiIgnoreCase(span, keyword);

    /// <summary>
    /// Decodes header date bytes as UTF-8 when valid (preserving UTF-8 <c>Mär</c>), falling back to Latin-1 for
    /// Windows-1252 single-byte <c>Mär</c> (0xE4).
    /// </summary>
    private static string _DecodeDateBytes(ReadOnlySpan<byte> span)
    {
        bool hasHighByte = false;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i] >= 0x80)
            {
                hasHighByte = true;
                break;
            }
        }

        if (!hasHighByte)
        {
            return _Latin1ToString(span);
        }

        try
        {
            return _StrictUtf8.GetString(span);
        }
        catch (DecoderFallbackException)
        {
            return _Latin1ToString(span);
        }
    }

    private static readonly UTF8Encoding _StrictUtf8 =
        new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Decodes header date bytes as Latin-1 so the German month <c>Mär</c> (byte 0xE4) survives.
    /// </summary>
    private static string _Latin1ToString(ReadOnlySpan<byte> span)
    {
        // The text comes from the file, so its length is not trusted: only up to 128 chars (256 bytes) use the stack;
        // anything longer takes the heap path so a hostile header line cannot exhaust the stack. The short path builds
        // the
        // string with one allocation (the result) and no intermediate array.
        if (span.Length > 128)
        {
            return System.Text.Encoding.Latin1.GetString(span);
        }

        // Latin-1 maps byte value to code point one to one, so a plain widening cast is the decoding.
        Span<char> chars = stackalloc char[span.Length];
        for (int i = 0; i < span.Length; i++)
        {
            chars[i] = (char)span[i];
        }

        return new string(chars);
    }

    #endregion
}
