// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc.Format;

/// <summary>
/// Parses a Vector Ethernet ASC 1.3.1 section 4.2 packet.
/// The line is <c>&lt;time&gt; ETH &lt;channel&gt; &lt;dir&gt; &lt;DataLen&gt;:&lt;hex&gt;</c>.
/// <c>TxFwd</c> is a forwarded packet and uses the same payload.
/// An AFDX data line is
/// <c>&lt;time&gt; AFDX &lt;channel&gt; &lt;dir&gt; &lt;afdxChannel&gt; &lt;flags&gt; &lt;bag&gt;
/// &lt;DataLen&gt;:&lt;hex&gt;</c>.
/// The three fields after the direction are not part of the Ethernet bytes.
/// <c>DataLen</c> uses the file numeric base. Data bytes are always hex, start at the
/// destination MAC, and do not include the Ethernet CRC. A short hex tail continues
/// on the following physical lines until the byte count matches.
/// <c>ETH STAT</c>, <c>ETH RxEr</c>, <c>AFDX STAT</c>, and <c>AFDX BUS</c> are not packets.
/// Stateless; safe to call from multiple threads.
/// </summary>
internal static class AscEthernetParser
{
    #region Constants

    /// <summary>
    /// Bytes a hex continuation line may contain: hex digits, space, tab, and CR. A <see cref="SearchValues{T}"/> set,
    /// built
    /// once, so <c>IndexOfAnyExcept</c> checks a whole line with vectorized code instead of a byte loop (run for each
    /// line
    /// that follows a packet line). CR counts as a blank, as in the hex scan (<c>_MoveToHexDigit</c>): a CRLF file has
    /// one
    /// before every LF, and a reader that sees the line with it (the hex scan, a disk read window) must classify the
    /// line like
    /// a reader that dropped it (the line splitters), or a wrapped packet of a CRLF file would end after its first
    /// line.
    /// </summary>
    private static readonly SearchValues<byte> _HexOrBlankBytes = SearchValues.Create("0123456789abcdefABCDEF \t\r"u8);

    /// <summary>Hex digits; a continuation line needs at least one.</summary>
    private static readonly SearchValues<byte> _HexDigitBytes = SearchValues.Create("0123456789abcdefABCDEF"u8);

    /// <summary>
    /// Largest Ethernet <c>DataLen</c> accepted by the ASC Ethernet parser (9,018 bytes: covers 1,522-byte 802.1Q VLAN
    /// frames and jumbo frames up to 9,000-byte MTU + 18-byte VLAN header, bounded by
    /// <see cref="AscSource.MaxEthernetRecordSizeLimit"/>).
    /// </summary>
    internal const int MaxDataLength = 9018;

    /// <summary>
    /// Threshold below which Ethernet hex decoding uses stack scratch instead of <see cref="ArrayPool{T}"/>.
    /// </summary>
    private const int _StackDecodeThreshold = 2048;

    /// <summary>The highest Ethernet and AFDX channel the readers accept: 255 (the Ethernet ASC channel
    /// rule).</summary>
    private const int _MaxEthernetChannel = 255;

    #endregion

    #region Public API

    /// <summary>
    /// Parses one Ethernet packet. <paramref name="record"/> may contain newline-joined
    /// continuation lines. Bytes after the packet, up to the next logging event, are not copied.
    /// </summary>
    /// <param name="record">Packet line plus any continuation text already joined with newlines.</param>
    /// <param name="numericBase">16 when the header says <c>base hex</c>, 10 when it says <c>base dec</c>.</param>
    /// <param name="timestamp">Line timestamp. Not the file clock.</param>
    /// <param name="channel">Decimal channel in <c>1..255</c>.</param>
    /// <param name="frame">Exactly <c>DataLen</c> bytes. Empty when this method returns <c>false</c>, or when
    /// <c>DataLen</c> is 0.</param>
    /// <returns><c>false</c> when the line is not a section 4.2 packet or the hex count does not match.</returns>
    internal static bool TryParse(
        ReadOnlySpan<byte> record,
        int numericBase,
        out AscTimestamp timestamp,
        out int channel,
        out byte[] frame)
        => FrameSlabAllocator.ToArray(
            TryParse(record, numericBase, null, out timestamp, out channel, out ReadOnlyMemory<byte> memory), memory,
                out frame);

    /// <inheritdoc cref="TryParse(ReadOnlySpan{byte}, int, out AscTimestamp, out int, out byte[])"/>
    /// <param name="record">Packet line plus any continuation text already joined with newlines.</param>
    /// <param name="numericBase">16 when the header says <c>base hex</c>, 10 when it says <c>base dec</c>.</param>
    /// <param name="slabs">Frame slab allocator of the sequential reader, or null for a new array.</param>
    /// <param name="timestamp">Line timestamp. Not the file clock.</param>
    /// <param name="channel">Decimal channel in <c>1..255</c>.</param>
    /// <param name="frame">Exactly <c>DataLen</c> bytes. Empty on failure or when <c>DataLen</c> is 0.</param>
    internal static bool TryParse(
        ReadOnlySpan<byte> record,
        int numericBase,
        FrameSlabAllocator? slabs,
        out AscTimestamp timestamp,
        out int channel,
        out ReadOnlyMemory<byte> frame)
    {
        frame = default;
        if (!_TryParseHeader(record, numericBase, out timestamp, out channel, out ReadOnlySpan<byte> hexText,
            out int dataLen))
        {
            return false;
        }

        // DataLen 0 is an empty frame: legal only when no hex follows (before the next logging event).
        if (dataLen == 0)
        {
            return !_HasExtraHex(hexText);
        }

        // Decode and validate the hex payload into scratch before renting slab/array space so malformed packets never
        // consume slab memory. Small frames use stack scratch; larger jumbo frames borrow from ArrayPool.
        byte[]? rented = null;
        Span<byte> scratch = dataLen <= _StackDecodeThreshold
            ? stackalloc byte[_StackDecodeThreshold]
            : (rented = ArrayPool<byte>.Shared.Rent(dataLen));
        try
        {
            Span<byte> decoded = scratch[..dataLen];
            if (!_TryCopyHex(hexText, decoded))
            {
                return false;
            }

            // The decoded bytes overwrite every byte of the rented region, so RentZeroed is not needed here.
            Memory<byte> buffer = slabs is null
                ? new byte[dataLen]
                : slabs.Allocate(dataLen);
            decoded.CopyTo(buffer.Span);
            frame = buffer;
            return true;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// True when the packet header — time, bus, channel, direction (AFDX: three more tokens), and <c>DataLen:</c> —
    /// parses from <paramref name="line"/> alone. Then the header tokens of the full record are the same tokens and
    /// the hex scan starts on this line, so the record ends at the first line for which <see cref="EndsPacket"/> is
    /// true. When it is false, the packet has no valid header (the format writes the header and <c>DataLen:</c> on the
    /// packet
    /// line), so every reader parses such a packet from its first line alone, where it fails and is reported; no reader
    /// lets a
    /// header token reach into the next line.
    /// </summary>
    /// <param name="line">The packet's first physical line without its line terminator.</param>
    /// <param name="numericBase">16 when the header says <c>base hex</c>, 10 when it says <c>base dec</c>.</param>
    internal static bool HeaderFitsLine(ReadOnlySpan<byte> line, int numericBase) =>
        _TryParseHeader(line, numericBase, out _, out _, out _, out _);

    /// <summary>
    /// Whether the hex scan of a packet stops at <paramref name="physicalLine"/> (a following line, without its LF):
    /// null for a blank line (spaces, tabs, CR only), which the scan skips; true for a logging event or any line that
    /// is not a hex continuation; false for a hex continuation line. The same rule <c>_MoveToHexDigit</c> applies.
    /// </summary>
    internal static bool? EndsPacket(ReadOnlySpan<byte> physicalLine)
    {
        // The scan skips spaces, tabs, and CR before it looks at a line, and then checks the rest up to the LF.
        int start = physicalLine.IndexOfAnyExcept((byte)' ', (byte)'\t', (byte)'\r');
        if (start < 0)
        {
            return null;
        }

        ReadOnlySpan<byte> line = physicalLine[start..];
        return IsNewLoggingEvent(line) || !IsHexContinuation(line);
    }

    /// <summary>
    /// A continuation line has no timestamp-plus-token prefix. Logging events stop the hex join. A line is a logging
    /// event when its first blank-delimited token is a timestamp and at least one more token follows. A timestamp has a
    /// decimal point (<c>0.039255</c>): a hex payload group such as <c>12</c> or <c>0042</c> is all decimal digits too,
    /// so
    /// digits alone must not count, or a wrapped payload line written with blanks (<c>12 34 56</c>) would end the
    /// packet
    /// early and cut the frame. A genuine event with an integer first token always carries a word that is not hex
    /// (the bus or event name), so <see cref="IsHexContinuation"/> still ends the packet on it.
    /// </summary>
    internal static bool IsNewLoggingEvent(ReadOnlySpan<byte> line)
    {
        ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(line);
        if (trimmed.IsEmpty)
        {
            return false;
        }

        int space = _IndexOfSpaceOrTab(trimmed);
        if (space <= 0)
        {
            return false;
        }

        // The decimal point separates a timestamp from a payload group (see the summary): digits and dots alone are not
        // enough.
        ReadOnlySpan<byte> firstToken = trimmed[..space];
        if (!firstToken.Contains((byte)'.') || !AscLineClassifier.LooksLikeTimestamp(firstToken))
        {
            return false;
        }

        return !AscTokenizerBytes.TrimStartAscii(trimmed[(space + 1)..]).IsEmpty;
    }

    /// <summary>Parses the channel column of an Ethernet or AFDX line: the whole token, a decimal number of
    /// 1..255.</summary>
    /// <param name="token">The channel column.</param>
    /// <param name="channel">The channel; 0 when the method returns false.</param>
    /// <returns>False for any other token.</returns>
    internal static bool TryParseEthernetChannel(ReadOnlySpan<byte> token, out int channel)
    {
        if (AscCanParser.TryParseChannel(token, out channel) && channel <= _MaxEthernetChannel)
        {
            return true;
        }

        channel = 0;
        return false;
    }

    /// <summary>
    /// Finds the text of the Ethernet record that starts <paramref name="data"/>: the packet line and every following
    /// blank or
    /// hex continuation line, up to the first line for which <see cref="EndsPacket"/> is true. The rule of every reader
    /// (the
    /// in-memory and disk backends of <see cref="AscSource"/> walk with it; <see cref="AscStreamSource"/> collects the
    /// same
    /// lines), so the parser sees the same record and a refusal names the same size in every reader.
    /// </summary>
    /// <param name="data">The bytes from the start of the packet line: the rest of the file, or a read window.</param>
    /// <param name="dataReachesEnd">
    /// True when <paramref name="data"/> runs to the end of the file. When false (a full read window), a last line that
    /// has no
    /// LF inside the data is cut, so it is not part of the record (the scan ended the record before it).
    /// </param>
    /// <param name="maxLineLength">Ceiling of <see cref="AscSource.MaxLineLengthLimit"/>: a longer line ends the record
    /// (it was
    /// skipped and reported by the scan).</param>
    /// <param name="maxRecordSize">Ceiling of <see cref="AscSource.MaxEthernetRecordSizeLimit"/>.</param>
    /// <param name="recordLength">Bytes of <paramref name="data"/> that form the record (without the ending
    /// line).</param>
    /// <param name="recordSize">
    /// The record measure: the lengths of its lines without line ends, plus one per joining line feed; on refusal, the
    /// measure at the first line that crossed <paramref name="maxRecordSize"/>.
    /// </param>
    /// <returns>False when the record is larger than <paramref name="maxRecordSize"/>.</returns>
    /// <remarks>
    /// Cost: one pass over the record and its ending line; the walk stops at the first line that crosses the limit, so
    /// a
    /// packet whose text never ends costs at most the limit plus one line.
    /// </remarks>
    internal static bool TryFindRecord(
        ReadOnlySpan<byte> data, bool dataReachesEnd, long maxLineLength, long maxRecordSize, out int recordLength,
        out long recordSize)
    {
        // The packet line: always part of the record (the scan indexed it within the line limit).
        int newline = data.IndexOf((byte)'\n');
        recordLength = newline >= 0 ? newline : data.Length;
        recordSize = _ContentLength(data[..recordLength]);
        if (recordSize > maxRecordSize)
        {
            return false;
        }

        // The continuation lines: each adds its length and the line feed that joins it.
        int position = newline >= 0 ? newline + 1 : data.Length;
        while (position < data.Length)
        {
            ReadOnlySpan<byte> rest = data[position..];
            int next = rest.IndexOf((byte)'\n');
            if (next < 0 && !dataReachesEnd)
            {
                break;
            }

            ReadOnlySpan<byte> line = next >= 0 ? rest[..next] : rest;
            long content = _ContentLength(line);
            if (content > maxLineLength || EndsPacket(line) == true)
            {
                break;
            }

            recordSize += 1 + content;
            if (recordSize > maxRecordSize)
            {
                return false;
            }

            recordLength = position + line.Length;
            position = next >= 0 ? position + next + 1 : data.Length;
        }

        return true;
    }

    /// <summary>Length of a line without its LF and without one trailing CR (the measure of every line
    /// splitter).</summary>
    /// <param name="line">A line without its LF.</param>
    /// <returns>The length.</returns>
    private static int _ContentLength(ReadOnlySpan<byte> line) =>
        !line.IsEmpty && line[^1] == (byte)'\r'
            ? line.Length - 1
            : line.Length;

    #endregion

    #region Hex scan

    /// <summary>
    /// Parses the packet header of <paramref name="record"/>: time, bus (<c>ETH</c> or <c>AFDX</c>), channel 1..255, a
    /// packet direction, the three AFDX fields, and <c>DataLen:</c>. <paramref name="hexText"/> is the text after the
    /// colon.
    /// </summary>
    private static bool _TryParseHeader(
        ReadOnlySpan<byte> record,
        int numericBase,
        out AscTimestamp timestamp,
        out int channel,
        out ReadOnlySpan<byte> hexText,
        out int dataLen)
    {
        timestamp = default;
        channel = 0;
        hexText = default;
        dataLen = 0;

        AscTokenizerBytes tokenizer = new(record);
        if (!tokenizer.TryNextToken(out ReadOnlySpan<byte> timeToken)
            || !AscTimestamp.TryParse(timeToken, out timestamp))
        {
            return false;
        }

        if (!tokenizer.TryNextToken(out ReadOnlySpan<byte> busToken))
        {
            return false;
        }

        bool afdx = busToken.Length == 4
            && AscLineClassifier.StartsWithAsciiIgnoreCase(busToken, "AFDX"u8);
        bool eth = busToken.Length == 3
            && AscLineClassifier.StartsWithAsciiIgnoreCase(busToken, "ETH"u8);
        if (!afdx && !eth)
        {
            return false;
        }

        if (!tokenizer.TryNextToken(out ReadOnlySpan<byte> channelToken)
            || !TryParseEthernetChannel(channelToken, out channel))
        {
            return false;
        }

        // Rx, Tx, TxRq, and TxFwd are accepted and discarded. STAT / RxEr / BUS are not packets.
        if (!tokenizer.TryNextToken(out ReadOnlySpan<byte> direction)
            || !_IsPacketDirection(direction))
        {
            return false;
        }

        // AFDX inserts virtual-link channel, flags, and BAG before the Ethernet length.
        if (afdx)
        {
            for (int skipped = 0; skipped < 3; skipped++)
            {
                if (!tokenizer.TryNextToken(out _))
                {
                    return false;
                }
            }
        }

        ReadOnlySpan<byte> rest = tokenizer.Remaining;
        if (!_TryParseDataLength(rest, numericBase, out dataLen, out int hexStart))
        {
            return false;
        }

        hexText = rest[hexStart..];
        return true;
    }

    /// <summary>
    /// Finds <c>DataLen:</c> in the text after the header tokens. The colon must lie on the first line, the digits
    /// before
    /// it (at most four: 1518 is four decimal digits and three hex digits) must start after a blank or at the start,
    /// and
    /// the value must not exceed <see cref="MaxDataLength"/>. <paramref name="hexStart"/> is the index after the colon.
    /// </summary>
    private static bool _TryParseDataLength(
        ReadOnlySpan<byte> rest,
        int numericBase,
        out int dataLen,
        out int hexStart)
    {
        dataLen = 0;
        hexStart = 0;
        int colon = rest.IndexOf((byte)':');
        if (colon < 0)
        {
            return false;
        }

        int lineBreak = rest.IndexOf((byte)'\n');
        if (lineBreak >= 0 && colon > lineBreak)
        {
            return false;
        }

        int digitStart = colon;
        while (digitStart > 0 && _IsLengthDigit(rest[digitStart - 1], numericBase))
        {
            digitStart--;
        }

        int digitCount = colon - digitStart;
        if (digitCount < 1 || digitCount > 4)
        {
            return false;
        }

        if (digitStart > 0)
        {
            byte before = rest[digitStart - 1];
            if (before != (byte)' ' && before != (byte)'\t')
            {
                return false;
            }
        }

        ReadOnlySpan<byte> digits = rest.Slice(digitStart, digitCount);
        if (numericBase == 16)
        {
            if (!System.Buffers.Text.Utf8Parser.TryParse(digits, out uint hex, out int consumed, 'X')
                || consumed != digits.Length
                || hex > (uint)MaxDataLength)
            {
                return false;
            }

            dataLen = (int)hex;
        }
        else
        {
            if (!System.Buffers.Text.Utf8Parser.TryParse(digits, out int dec, out int consumed)
                || consumed != digits.Length
                || dec < 0
                || dec > MaxDataLength)
            {
                return false;
            }

            dataLen = dec;
        }

        hexStart = colon + 1;
        return true;
    }

    /// <summary>
    /// Fills <paramref name="destination"/> from the hex text, two digits per byte. The two digits of one byte must be
    /// adjacent (a line break between them fails the parse); blanks and wrapped lines are allowed between bytes. The
    /// hex count must match exactly: too few bytes fail, and further hex digits after the last byte fail too (unless a
    /// new
    /// logging event follows).
    /// </summary>
    private static bool _TryCopyHex(ReadOnlySpan<byte> text, Span<byte> destination)
    {
        int index = 0;
        bool atLineStart = false;
        for (int written = 0; written < destination.Length; written++)
        {
            if (!_MoveToHexDigit(text, ref index, ref atLineStart, out bool atEvent))
            {
                return false;
            }

            if (atEvent)
            {
                return false;
            }

            int high = _HexValue(text[index]);
            index++;
            if (index >= text.Length)
            {
                return false;
            }

            int low = _HexValue(text[index]);
            if (low < 0)
            {
                return false;
            }

            index++;
            destination[written] = (byte)((high << 4) | low);
        }

        return !_HasExtraHex(text[index..]);
    }

    /// <summary>
    /// True when another hex digit follows in <paramref name="text"/> before its end or the next logging event, i.e.
    /// the
    /// packet carries more data than its DataLen says. A non-hex character stops the scan and does not count.
    /// </summary>
    private static bool _HasExtraHex(ReadOnlySpan<byte> text)
    {
        int index = 0;
        bool atLineStart = false;
        if (!_MoveToHexDigit(text, ref index, ref atLineStart, out bool atEvent))
        {
            return false;
        }

        return !atEvent;
    }

    /// <summary>
    /// Advances to the next hex digit. Whitespace and continuation lines are skipped.
    /// A new logging event stops the scan without consuming it.
    /// </summary>
    /// <param name="text">The hex text of the record (the part after <c>DataLen:</c>), lines separated by LF.</param>
    /// <param name="index">Scan position; on <c>true</c> without <paramref name="atEvent"/> it points at the hex
    /// digit.</param>
    /// <param name="atLineStart">True after an LF until the first non-blank character of that line has been
    /// classified.</param>
    /// <param name="atEvent">True when the scan stopped at a line that ends the packet.</param>
    /// <returns>
    /// <c>true</c> when a hex digit was found or the packet ended (<paramref name="atEvent"/>); <c>false</c> at the end
    /// of
    /// the text or at a character that is not a hex digit.
    /// </returns>
    private static bool _MoveToHexDigit(
        ReadOnlySpan<byte> text,
        ref int index,
        ref bool atLineStart,
        out bool atEvent)
    {
        atEvent = false;
        while (index < text.Length)
        {
            byte current = text[index];
            if (current == (byte)' ' || current == (byte)'\t' || current == (byte)'\r')
            {
                index++;
                continue;
            }

            if (current == (byte)'\n')
            {
                atLineStart = true;
                index++;
                continue;
            }

            if (atLineStart)
            {
                int lineEnd = text[index..].IndexOf((byte)'\n');
                ReadOnlySpan<byte> line = lineEnd < 0 ? text[index..] : text.Slice(index, lineEnd);
                // A logging event, or any line that is not a hex continuation (End TriggerBlock,
                // comments), ends the packet. Only hex lines keep supplying payload bytes.
                if (IsNewLoggingEvent(line) || !IsHexContinuation(line))
                {
                    atEvent = true;
                    return true;
                }

                atLineStart = false;
            }

            if (_HexValue(current) >= 0)
            {
                return true;
            }

            return false;
        }

        return false;
    }

    #endregion

    #region Helpers

    /// <summary>
    /// A wrapped payload line is only hexadecimal digits and ASCII whitespace.
    /// </summary>
    internal static bool IsHexContinuation(ReadOnlySpan<byte> line)
    {
        // Vectorised: only hex digits and blanks, and at least one hex digit. Trimming leaves a non-blank first byte.
        ReadOnlySpan<byte> trimmed = AscTokenizerBytes.TrimAscii(line);
        return !trimmed.IsEmpty
            && trimmed.IndexOfAnyExcept(_HexOrBlankBytes) < 0
            && trimmed.ContainsAny(_HexDigitBytes);
    }

    private static bool _IsPacketDirection(ReadOnlySpan<byte> token) =>
        _TokenEquals(token, "Rx"u8)
        || _TokenEquals(token, "Tx"u8)
        || _TokenEquals(token, "TxRq"u8)
        || _TokenEquals(token, "TxFwd"u8);

    private static bool _TokenEquals(ReadOnlySpan<byte> token, ReadOnlySpan<byte> ascii) =>
        token.Length == ascii.Length
        && AscLineClassifier.StartsWithAsciiIgnoreCase(token, ascii);

    private static bool _IsLengthDigit(byte value, int numericBase)
    {
        if (_IsDigit(value))
        {
            return true;
        }

        if (numericBase != 16)
        {
            return false;
        }

        return (value >= (byte)'A' && value <= (byte)'F')
            || (value >= (byte)'a' && value <= (byte)'f');
    }

    private static int _HexValue(byte value)
    {
        if (_IsDigit(value))
        {
            return value - (byte)'0';
        }

        if (value >= (byte)'A' && value <= (byte)'F')
        {
            return value - (byte)'A' + 10;
        }

        if (value >= (byte)'a' && value <= (byte)'f')
        {
            return value - (byte)'a' + 10;
        }

        return -1;
    }

    private static int _IndexOfSpaceOrTab(ReadOnlySpan<byte> span) =>
        span.IndexOfAny((byte)' ', (byte)'\t');

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _IsDigit(byte value) => (uint)(value - (byte)'0') <= 9;

    #endregion
}
