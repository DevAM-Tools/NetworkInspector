// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// DHCPv6 application-layer (RFC 8415) for the <see cref="FrameStack"/> API.
/// Produces a 4-byte client/server header followed by a TLV option block.
/// </summary>
/// <remarks>
/// <para>DHCPv6 message format (RFC 8415 §8):</para>
/// <code>
/// Byte  0:    msg-type
/// Bytes 1-3:  transaction-id (24 bits, big-endian)
/// Bytes 4+:   options (2-byte code, 2-byte length, value bytes)
/// </code>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure payload carrier, no length auto-patching.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use after construction.</para>
/// </remarks>
public readonly struct DhcpV6Layer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    #region Message encoding

    /// <summary>The complete encoded DHCPv6 message, owned by this layer; never changed after construction.</summary>
    private readonly ReadOnlyMemory<byte> _Message;

    /// <summary>Creates a DHCPv6 layer.</summary>
    /// <param name="msgType">DHCPv6 message type (e.g., 1=SOLICIT, 2=ADVERTISE, 3=REQUEST).</param>
    /// <param name="xid24">24-bit transaction identifier; upper 8 bits must be zero.</param>
    /// <param name="options">DHCPv6 options; must not be <c>null</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="xid24"/> exceeds 24 bits or an option's data exceeds 65535 bytes.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="OverflowException">The options together exceed the 32-bit message length.</exception>
    /// <remarks>Allocates only the one message array.</remarks>
    public DhcpV6Layer(byte msgType, uint xid24, IList<DhcpV6Option> options)
    {
        byte[] buf = new byte[_MessageLength(xid24, options)];
        _WriteMessage(buf, msgType, xid24, options);
        _Message = buf;
    }

    /// <summary>Appends a DHCPv6 message (the bytes of the <see cref="DhcpV6Layer"/> constructor) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by the message length. Unchanged when the call throws.</param>
    /// <param name="msgType">DHCPv6 message type (e.g., 1=SOLICIT, 2=ADVERTISE, 3=REQUEST).</param>
    /// <param name="xid24">24-bit transaction identifier; upper 8 bits must be zero.</param>
    /// <param name="options">DHCPv6 options; must not be <c>null</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="options"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="xid24"/> exceeds 24 bits or option data 65535
    /// bytes.</exception>
    /// <exception cref="OverflowException">The options together exceed the 32-bit message length.</exception>
    /// <remarks>Allocates nothing.</remarks>
    public static void WriteMessage(IBufferWriter<byte> writer, byte msgType, uint xid24, IList<DhcpV6Option> options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _MessageLength(xid24, options);
        _WriteMessage(writer.GetSpan(length), msgType, xid24, options);
        writer.Advance(length);
    }

    /// <summary>Validates the transaction id and the options and returns the message length.</summary>
    /// <param name="xid24">24-bit transaction identifier.</param>
    /// <param name="options">DHCPv6 options.</param>
    /// <returns>4 + the sum of (4 + data length) over the options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="xid24"/> exceeds 24 bits or option data 65535
    /// bytes.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="OverflowException">The sum overflows.</exception>
    private static int _MessageLength(uint xid24, IList<DhcpV6Option> options)
    {
        if ((xid24 & 0xFF000000u) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(xid24));
        }
        ArgumentNullException.ThrowIfNull(options);

        int optionsLen = 0;
        for (int i = 0; i < options.Count; i++)
        {
            // RFC 8415 §21.1: option-len is a 16-bit field.
            if (options[i].Data.Length > ushort.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(options), options[i].Data.Length,
                    Invariant($"DHCPv6 option {options[i].Code} data must not exceed 65535 bytes."));
            }

            optionsLen = checked(optionsLen + 4 + options[i].Data.Length);
        }

        return checked(4 + optionsLen);
    }

    /// <summary>Writes the header and the validated options into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_MessageLength"/> bytes.</param>
    /// <param name="msgType">Message type.</param>
    /// <param name="xid24">Validated 24-bit transaction identifier.</param>
    /// <param name="options">Options that <see cref="_MessageLength"/> accepted.</param>
    private static void _WriteMessage(Span<byte> dst, byte msgType, uint xid24, IList<DhcpV6Option> options)
    {
        dst[0] = msgType;
        dst[1] = (byte)((xid24 >> 16) & 0xFF);
        dst[2] = (byte)((xid24 >> 8) & 0xFF);
        dst[3] = (byte)(xid24 & 0xFF);

        int idx = 4;
        for (int i = 0; i < options.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(idx, 2), options[i].Code);
            idx += 2;
            BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(idx, 2), (ushort)options[i].Data.Length);
            idx += 2;
            options[i].Data.Span.CopyTo(dst[idx..]);
            idx += options[i].Data.Length;
        }
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Message.Length;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
        => _Message.Span.CopyTo(dst);

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.None;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        // No post-fix processing needed.
    }

    #endregion
}
