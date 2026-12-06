// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Accumulates TCP option bytes and produces a <see cref="TcpOptions"/> instance.
/// </summary>
/// <remarks>
/// Create with <c>new TcpOptionsBuilder()</c>, call option methods, then call
/// <see cref="Build"/> to obtain the immutable <see cref="TcpOptions"/> value, or
/// <see cref="CopyPaddedTo"/> to write the padded bytes into a caller buffer without
/// allocating.
/// <para>
/// Value semantics: the 40-byte option area is stored inline in the struct, so a copy
/// is an independent builder.  Branching two option sets from a common prefix
/// (<c>TcpOptionsBuilder b = prefix; b.Nop();</c>) never changes the bytes of the other
/// copy, and building options allocates nothing until <see cref="Build"/>.
/// </para>
/// <para>
/// Every option method checks the remaining space before it writes, so a call that
/// throws <see cref="InvalidOperationException"/> leaves the builder unchanged.
/// </para>
/// <para>Thread safety: not thread-safe; each caller must use its own instance.</para>
/// </remarks>
public struct TcpOptionsBuilder
{
    #region Configuration and state

    /// <summary>Maximum TCP option bytes.</summary>
    /// <remarks>FACT: the TCP header holds at most 60 bytes (Data Offset 15 × 4) minus the 20-byte base
    /// header.</remarks>
    private const int _MaxOptionBytes = 40;

    /// <summary>
    /// Bytes <see cref="SynOptions"/> writes: MSS (4), SACK-Permitted (2), two NOPs (2),
    /// Timestamps (10), NOP (1) and Window Scale (3).
    /// </summary>
    /// <remarks>FACT: the sum of the wire sizes of the options in the bundle.</remarks>
    private const int _SynOptionsBytes = 22;

    /// <summary>Largest window scale shift <see cref="WindowScale"/> accepts.</summary>
    /// <remarks>FACT: RFC 7323 section 2.3 forbids a shift above 14; not configurable.</remarks>
    private const byte _MaxWindowScaleShift = 14;

    /// <summary>Most SACK blocks <see cref="Sack"/> accepts.</summary>
    /// <remarks>FACT: the 40-byte option area carries (40 - 2) / 8 = 4 blocks (RFC 2018 section 3).</remarks>
    private const int _MaxSackBlocks = 4;

    /// <summary>
    /// The option bytes written so far, inline in the struct.  Perf and value semantics:
    /// a heap array here would be shared by every copy of the builder and cost an
    /// allocation per builder.
    /// </summary>
    private OptionArea _Buffer;

    /// <summary>Number of option bytes written into <see cref="_Buffer"/>; 0 to 40.</summary>
    private int _Length;

    /// <summary>
    /// Length in bytes of the option area once padded to a 4-byte boundary (what
    /// <see cref="Build"/> returns and <see cref="CopyPaddedTo"/> writes); 0 when empty.
    /// </summary>
    public readonly int PaddedLength => (_Length + 3) & ~3;

    #endregion

    #region Option appenders

    /// <summary>Appends a Maximum Segment Size (MSS) option (4 bytes).</summary>
    /// <param name="mss">MSS value in bytes; typically 1460.</param>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void Mss(ushort mss)
    {
        Span<byte> data = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(data, mss);
        _Append(0x02, data);
    }

    /// <summary>Appends a single No-Operation byte (kind 1), used to align the options that follow it (RFC 9293 section
    /// 3.2).</summary>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void Nop() => _AppendSingleByte(0x01);

    /// <summary>
    /// Appends an End-Of-Option-List byte (kind 0). Options appended after it are still written; the receiver ignores
    /// them,
    /// which is what a test of malformed option areas needs.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void Eol() => _AppendSingleByte(0x00);

    /// <summary>Appends a SACK Permitted option (kind 4, 2 bytes; RFC 2018 section 2).</summary>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void SackPermitted() => _Append(0x04, []);

    /// <summary>Appends a Window Scale option (kind 3, 3 bytes; RFC 7323 section 2).</summary>
    /// <param name="shift">Shift count, 0 to 14. RFC 7323 section 2.3 forbids larger values, so they are rejected
    /// here.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="shift"/> is above 14.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void WindowScale(byte shift)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(shift, _MaxWindowScaleShift);
        _Append(0x03, [shift]);
    }

    /// <summary>Appends a Timestamps option (kind 8, 10 bytes; RFC 7323 section 3).</summary>
    /// <param name="timestampValue">TSval, the sender's timestamp clock.</param>
    /// <param name="timestampEcho">TSecr, the echoed peer timestamp; 0 in a SYN.</param>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void Timestamps(uint timestampValue, uint timestampEcho)
    {
        Span<byte> data = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(data, timestampValue);
        BinaryPrimitives.WriteUInt32BigEndian(data[4..], timestampEcho);
        _Append(0x08, data);
    }

    /// <summary>Appends a SACK option (kind 5; RFC 2018 section 3) with one to four blocks.</summary>
    /// <param name="blocks">The (left edge, right edge) sequence numbers of the selectively acknowledged
    /// ranges.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when there are no blocks or more than four (the option area
    /// holds at most four).</exception>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void Sack(params ReadOnlySpan<(uint Left, uint Right)> blocks)
    {
        ArgumentOutOfRangeException.ThrowIfZero(blocks.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blocks.Length, _MaxSackBlocks);

        Span<byte> data = stackalloc byte[_MaxSackBlocks * 8];
        for (int i = 0; i < blocks.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data[(i * 8)..], blocks[i].Left);
            BinaryPrimitives.WriteUInt32BigEndian(data[((i * 8) + 4)..], blocks[i].Right);
        }

        _Append(0x05, data[..(blocks.Length * 8)]);
    }

    /// <summary>Appends an option of any kind with the given payload; the length byte is derived from the
    /// payload.</summary>
    /// <param name="kind">Option kind byte.</param>
    /// <param name="data">Option payload without kind and length bytes; at most 38 bytes.</param>
    /// <exception cref="InvalidOperationException">Thrown when the option area would exceed 40 bytes.</exception>
    public void Unknown(byte kind, ReadOnlySpan<byte> data) => _Append(kind, data);

    /// <summary>
    /// Appends the standard SYN option set (22 bytes, padded to 24) used in modern TCP SYN handshakes:
    /// MSS(4) + SACKPermitted(2) + NOP+NOP+Timestamps(10) + NOP+WindowScale(3).
    /// </summary>
    /// <remarks>
    /// Built from the single-option methods on purpose: the bundle and the building blocks cannot drift apart, and a
    /// test
    /// that needs a different shift or timestamp calls the blocks directly instead of hand-encoding bytes.
    /// The whole bundle is checked against the remaining space before the first block is written, so a
    /// bundle that does not fit leaves the builder unchanged instead of half-written.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the 22 bundle bytes would exceed the 40-byte option area; nothing is written.
    /// </exception>
    public void SynOptions()
    {
        _EnsureCapacity(_SynOptionsBytes);
        Mss(1460);
        SackPermitted();
        Nop();
        Nop();
        Timestamps(0, 0);
        Nop();
        WindowScale(7);

        // Total: 4 + 2 + 2 + 10 + 1 + 3 = 22 bytes; padded to 24 in Build()
    }

    #endregion

    #region Padded output

    /// <summary>
    /// Produces a <see cref="TcpOptions"/> with the accumulated bytes padded to a
    /// 4-byte boundary.  Returns <see cref="TcpOptions.Empty"/> when nothing was added.
    /// </summary>
    /// <returns>
    /// The padded option bytes in a new array; <see cref="TcpOptions.Empty"/> when nothing was added.
    /// </returns>
    /// <remarks>
    /// Allocates one array of <see cref="PaddedLength"/> bytes; <see cref="CopyPaddedTo"/> allocates nothing.
    /// </remarks>
    public readonly TcpOptions Build()
    {
        if (_Length == 0)
        {
            return TcpOptions.Empty;
        }

        byte[] result = new byte[PaddedLength];
        CopyPaddedTo(result);
        return new TcpOptions(result);
    }

    /// <summary>
    /// Writes the accumulated option bytes, padded with zero (End-Of-Option-List) to a 4-byte
    /// boundary, into <paramref name="destination"/> without allocating.
    /// </summary>
    /// <param name="destination">
    /// Buffer of at least <see cref="PaddedLength"/> bytes; bytes after that are untouched.
    /// </param>
    /// <returns>The number of bytes written, equal to <see cref="PaddedLength"/>; 0 when nothing was added.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="destination"/> is shorter than <see cref="PaddedLength"/>; nothing is written.
    /// </exception>
    public readonly int CopyPaddedTo(Span<byte> destination)
    {
        int padded = PaddedLength;
        if (destination.Length < padded)
        {
            throw new ArgumentException(
                Invariant($"Destination holds {destination.Length} bytes; the padded options need {padded}."),
                nameof(destination));
        }

        ReadOnlySpan<byte> written = _Buffer;
        written[.._Length].CopyTo(destination);
        destination[_Length..padded].Clear();
        return padded;
    }

    #endregion

    #region Option area writes

    /// <summary>
    /// Writes one kind-length-value option. The length byte counts itself and the kind byte (RFC 9293 section 3.2), so
    /// it is
    /// derived from the payload here and no caller can write an inconsistent length.
    /// </summary>
    /// <param name="kind">Option kind byte.</param>
    /// <param name="data">Option payload without kind and length bytes.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the option area would exceed 40 bytes; nothing is written.
    /// </exception>
    private void _Append(byte kind, ReadOnlySpan<byte> data)
    {
        _EnsureCapacity(2 + data.Length);
        Span<byte> area = _Buffer;
        area[_Length++] = kind;
        area[_Length++] = (byte)(2 + data.Length);
        data.CopyTo(area[_Length..]);
        _Length += data.Length;
    }

    /// <summary>Writes a one-byte option (EOL or NOP), which has neither a length byte nor a payload.</summary>
    /// <param name="kind">Option kind byte (0 or 1).</param>
    /// <exception cref="InvalidOperationException">Thrown when the option area is full; nothing is written.</exception>
    private void _AppendSingleByte(byte kind)
    {
        _EnsureCapacity(1);
        Span<byte> area = _Buffer;
        area[_Length++] = kind;
    }

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when appending
    /// <paramref name="additional"/> bytes would exceed the 40-byte TCP
    /// option-area limit (RFC 9293 §3.1).  Called at the start of every
    /// option-emitting method so callers see a clear error instead of an
    /// opaque <see cref="IndexOutOfRangeException"/>.
    /// </summary>
    /// <param name="additional">Bytes the caller is about to write; 1 to 40.</param>
    /// <exception cref="InvalidOperationException">Thrown when the bytes do not fit.</exception>
    private readonly void _EnsureCapacity(int additional)
    {
        if (_Length + additional > _MaxOptionBytes)
        {
            throw new InvalidOperationException(
                Invariant($"TCP options would exceed the maximum of {_MaxOptionBytes} bytes (current {_Length}, adding {additional})."));
        }
    }

    /// <summary>
    /// Fixed 40-byte option area stored inline in <see cref="TcpOptionsBuilder"/>; converts to
    /// <see cref="Span{T}"/> / <see cref="ReadOnlySpan{T}"/> of its 40 bytes.
    /// </summary>
    [InlineArray(_MaxOptionBytes)]
    private struct OptionArea
    {
        /// <summary>First byte of the area; the runtime lays out the other 39 after it.</summary>
        private byte _Element0;
    }

    #endregion
}
