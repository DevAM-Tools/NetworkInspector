// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc;

/// <summary>What <see cref="AscChunkLineReader.Next"/> found.</summary>
internal enum AscLineRead : byte
{
    /// <summary>A line within <see cref="AscSource.MaxLineLengthLimit"/>.</summary>
    Line,

    /// <summary>A line above <see cref="AscSource.MaxLineLengthLimit"/>; it was consumed, not buffered.</summary>
    TooLong,

    /// <summary>
    /// With <see cref="AscSource.MaxLineLengthLimit"/> off, a line that outgrew the largest buffer
    /// (<see cref="Array.MaxLength"/>);
    /// it was consumed, not buffered.
    /// </summary>
    BeyondBuffer,

    /// <summary>The input ended; no line.</summary>
    End,
}

/// <summary>
/// Cuts the lines of an ASC file or stream out of 4 MiB read chunks, the one line splitter of the disk scan of
/// <see cref="AscSource"/> and of <see cref="AscStreamSource"/>. A line ends at LF; one CR before it is dropped; a last
/// line
/// without LF is a line. The bound <see cref="AscSource.MaxLineLengthLimit"/> applies to every line wherever it lies:
/// inside one
/// chunk, or across chunks, where the carry buffer that joins it grows on demand up to the limit and no further.
/// </summary>
/// <remarks>
/// Not thread-safe: one reader per scan or stream source, used by one thread at a time. Memory: the read chunk
/// (<see cref="AscSourceOptions.DiskReadBufferSize"/>) plus a carry buffer that grows by doubling to the longest
/// straddling line
/// the limit admits (at most the limit plus one byte for the CR) and is kept for the life of the reader. The returned
/// span is
/// valid only until the next call.
/// </remarks>
/// <seealso cref="AscSource.MaxLineLengthLimit"/>
internal sealed class AscChunkLineReader
{
    #region Configuration and state

    /// <summary>Fills the chunk from the given input offset; returns the bytes read, 0 at the end of the
    /// input.</summary>
    private readonly Func<byte[], long, int> _Read;

    /// <summary>The read chunk.</summary>
    private readonly byte[] _Chunk = new byte[AscSourceOptions.DiskReadBufferSize];

    /// <summary>Ceiling of <see cref="AscSource.MaxLineLengthLimit"/>: the longest line content in bytes.</summary>
    internal LimitValue LineLimit { get; private set; }

    private long _MaxLineLength => LineLimit.Ceiling;
    private readonly AscSourceOptions _Options;

    /// <summary>
    /// The most bytes the carry buffer holds: the limit plus one CR, at most <see cref="Array.MaxLength"/> (the limit
    /// off).
    /// </summary>
    private int _CarryCapacity;

    /// <summary>Input offset of <see cref="_Chunk"/>[0].</summary>
    private long _ChunkStart;

    /// <summary>Valid bytes in <see cref="_Chunk"/>.</summary>
    private int _Filled;

    /// <summary>Read position in <see cref="_Chunk"/>.</summary>
    private int _Position;

    /// <summary>Joins a line that straddles chunks; grows on demand up to <see cref="_CarryCapacity"/>.</summary>
    private byte[] _Carry = [];

    /// <summary>Valid bytes in <see cref="_Carry"/>.</summary>
    private int _CarryLength;

    /// <summary>True when the current line outgrew <see cref="_CarryCapacity"/>: its bytes are counted, not
    /// kept.</summary>
    private bool _CarryOverflow;

    /// <summary>Bytes of the current line seen in earlier chunks (counted also when not kept).</summary>
    private long _PendingBytes;

    /// <summary>The last byte of the current line seen in an earlier chunk (decides whether the line ends in
    /// CR).</summary>
    private byte _PendingLastByte;

    /// <summary>Input offset of the first byte of the current line.</summary>
    private long _LineStart;

    /// <summary>True once the input returned 0 bytes.</summary>
    private bool _Ended;

    /// <summary>Creates a reader over an input that <paramref name="read"/> fills.</summary>
    /// <param name="read">Fills the buffer from the given input offset; returns the bytes read, 0 at the input
    /// end.</param>
    /// <param name="options">Reader settings sampled at the start of each line.</param>
    internal AscChunkLineReader(Func<byte[], long, int> read, AscSourceOptions options)
    {
        ArgumentNullException.ThrowIfNull(read);
        _Read = read;
        _Options = options;
    }

    /// <summary>Input bytes consumed so far: the input length once <see cref="Next"/> returned End.</summary>
    internal long ConsumedBytes => _ChunkStart + _Position;

    #endregion

    #region Lines

    /// <summary>Reads the next line.</summary>
    /// <param name="line">On <see cref="AscLineRead.Line"/>: the line without LF and without one trailing CR; else
    /// empty.</param>
    /// <param name="offset">Input offset of the first byte of the line.</param>
    /// <param name="end">
    /// On <see cref="AscLineRead.Line"/>: the input offset after the LF (the end of the input for a last line without
    /// LF). On
    /// <see cref="AscLineRead.TooLong"/>: the length of the line without its line end. On
    /// <see cref="AscLineRead.BeyondBuffer"/>: the bytes counted.
    /// </param>
    /// <returns>What was found.</returns>
    /// <exception cref="IOException">The input could not be read.</exception>
    /// <param name="cancellationToken">Checked between input chunks. Any pending line remains buffered.</param>
    internal AscLineRead Next(out ReadOnlySpan<byte> line, out long offset, out long end,
        CancellationToken cancellationToken = default)
    {
        if (_PendingBytes == 0)
        {
            LimitValue limit = _Options.LineLengthLimitValue;
            LineLimit = limit;
            _CarryCapacity = limit.IsOff ? Array.MaxLength : (int)Math.Min(Array.MaxLength, _MaxLineLength + 1);
        }
        line = default;
        while (true)
        {
            // A new line starts at the read position unless bytes of it came in earlier chunks.
            if (_PendingBytes == 0)
            {
                _LineStart = _ChunkStart + _Position;
            }

            offset = _LineStart;
            if (_Position < _Filled)
            {
                // Perf: IndexOf is vectorised; the scan of a multi-GB file is bounded by this search, not by a byte
                // loop.
                ReadOnlySpan<byte> rest = _Chunk.AsSpan(_Position, _Filled - _Position);
                int newline = rest.IndexOf((byte)'\n');
                if (newline >= 0)
                {
                    ReadOnlySpan<byte> part = rest[..newline];
                    _Position += newline + 1;
                    return _Complete(part, _ChunkStart + _Position, out line, out end);
                }

                _Hold(rest);
                _Position = _Filled;
            }

            if (_Ended)
            {
                // A last line without LF is a line; nothing pending is the end.
                end = 0;
                return _PendingBytes == 0
                    ? AscLineRead.End
                    : _Complete([], _ChunkStart + _Filled, out line, out end);
            }

            cancellationToken.ThrowIfCancellationRequested();
            _Refill();
        }
    }

    /// <summary>Finishes the current line with its last part (the bytes before the LF in this chunk).</summary>
    /// <param name="part">The bytes of the line in the current chunk, without the LF.</param>
    /// <param name="lineEnd">Input offset after the LF (or the end of the input).</param>
    /// <param name="line">The line on <see cref="AscLineRead.Line"/>.</param>
    /// <param name="end">See <see cref="Next"/>.</param>
    /// <returns>What was found.</returns>
    private AscLineRead _Complete(ReadOnlySpan<byte> part, long lineEnd, out ReadOnlySpan<byte> line, out long end)
    {
        line = default;
        long total = _PendingBytes + part.Length;
        byte last = part.IsEmpty
            ? _PendingLastByte
            : part[^1];
        long content = total > 0 && last == (byte)'\r'
            ? total - 1
            : total;
        bool overflow = _CarryOverflow;
        bool carried = _PendingBytes > 0;
        _PendingBytes = 0;
        _CarryOverflow = false;

        // The bound holds wherever the line lies: a line inside one chunk is measured like a carried one.
        if (content > _MaxLineLength)
        {
            _CarryLength = 0;
            end = content;
            return AscLineRead.TooLong;
        }

        // Only reachable with the limit off: the line is within the limit but did not fit one array.
        if (overflow || (carried && (long)_CarryLength + part.Length > _CarryCapacity))
        {
            _CarryLength = 0;
            end = total;
            return AscLineRead.BeyondBuffer;
        }

        ReadOnlySpan<byte> whole;
        if (carried)
        {
            _EnsureCarry(_CarryLength + part.Length);
            part.CopyTo(_Carry.AsSpan(_CarryLength));
            whole = _Carry.AsSpan(0, _CarryLength + part.Length);
            _CarryLength = 0;
        }
        else
        {
            whole = part;
        }

        line = content < whole.Length
            ? whole[..^1]
            : whole;
        end = lineEnd;
        return AscLineRead.Line;
    }

    /// <summary>
    /// Keeps the tail of a chunk that holds no LF: its bytes are counted, and copied into the carry buffer while the
    /// line can
    /// still be within the limit. A line that outgrows the limit is counted only, so the buffer never grows beyond it.
    /// </summary>
    /// <param name="tail">The bytes from the read position to the end of the chunk.</param>
    private void _Hold(ReadOnlySpan<byte> tail)
    {
        if (tail.IsEmpty)
        {
            return;
        }

        _PendingBytes += tail.Length;
        _PendingLastByte = tail[^1];
        if (_CarryOverflow)
        {
            return;
        }

        long needed = (long)_CarryLength + tail.Length;
        if (needed > _CarryCapacity)
        {
            // Security: the line is longer than the limit (or one array): stop buffering, count the rest, report at its
            // LF.
            _CarryOverflow = true;
            _CarryLength = 0;
            return;
        }

        _EnsureCarry((int)needed);
        tail.CopyTo(_Carry.AsSpan(_CarryLength));
        _CarryLength = (int)needed;
    }

    /// <summary>Grows the carry buffer by doubling to hold <paramref name="needed"/> bytes.</summary>
    /// <param name="needed">Bytes the buffer must hold; at most <see cref="_CarryCapacity"/> (callers checked
    /// it).</param>
    private void _EnsureCarry(int needed)
    {
        if (needed <= _Carry.Length)
        {
            return;
        }

        // Perf: doubling keeps the copies linear in the longest carried line; most files never carry more than one CAN
        // line.
        long grown = Math.Max(4096, (long)_Carry.Length * 2);
        int size = (int)Math.Min(_CarryCapacity, Math.Max(needed, grown));
        Array.Resize(ref _Carry, size);
    }

    /// <summary>Reads the next chunk; sets <see cref="_Ended"/> when the input returns no bytes.</summary>
    /// <exception cref="IOException">The input could not be read.</exception>
    private void _Refill()
    {
        _ChunkStart += _Filled;
        _Position = 0;
        _Filled = _Read(_Chunk, _ChunkStart);
        if (_Filled <= 0)
        {
            _Filled = 0;
            _Ended = true;
        }
    }

    #endregion
}
