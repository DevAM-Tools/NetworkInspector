// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// DHCPv4 / BOOTP application-layer for the <see cref="FrameStack"/> API.
/// Produces a BOOTP fixed header (236 bytes), the DHCP magic cookie,
/// a TLV option block, and the End sentinel (0xFF).
/// </summary>
/// <remarks>
/// <para>
/// BOOTP fixed header layout (RFC 951 / RFC 2131):
/// </para>
/// <code>
/// Byte  0:     op (1=BOOTREQUEST, 2=BOOTREPLY)
/// Byte  1:     htype = 1 (Ethernet)
/// Byte  2:     hlen  = 6
/// Byte  3:     hops  = 0
/// Bytes 4-7:   xid (transaction id)
/// Bytes 8-9:   secs  = 0
/// Bytes 10-11: flags
/// Bytes 12-15: ciaddr
/// Bytes 16-19: yiaddr
/// Bytes 20-23: siaddr
/// Bytes 24-27: giaddr
/// Bytes 28-43: chaddr (AA:BB:CC:DD:EE:FF zero-padded to 16 bytes)
/// Bytes 44-107:sname (64 bytes, zero)
/// Bytes 108-235:file (128 bytes, zero)
/// Bytes 236-239:magic cookie = 0x63825363
/// Bytes 240+:  DHCP options (TLV: type(1)+length(1)+value)
/// Last byte:   0xFF (End option)
/// </code>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure payload carrier, no length auto-patching.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use after construction.</para>
/// </remarks>
public readonly struct DhcpV4Layer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    #region Message encoding

    /// <summary>BOOTP/DHCP magic cookie (RFC 2131 §3).</summary>
    public const uint MagicCookie = 0x63825363u;

    /// <summary>The complete encoded DHCPv4 message, owned by this layer; never changed after construction.</summary>
    private readonly ReadOnlyMemory<byte> _Message;

    /// <summary>Creates a DHCPv4 layer with the BOOTP fixed header, magic cookie, and options.</summary>
    /// <param name="op">Operation code: 1 = BOOTREQUEST, 2 = BOOTREPLY.</param>
    /// <param name="xid">Transaction identifier.</param>
    /// <param name="options">DHCP options; must not be <c>null</c>.</param>
    /// <param name="flags">Flags field (0x8000 = broadcast, default 0).</param>
    /// <param name="ciaddr">Client IP address (default 0.0.0.0).</param>
    /// <param name="yiaddr">Your (client) IP address (default 0.0.0.0).</param>
    /// <param name="siaddr">Next server IP address (default 0.0.0.0).</param>
    /// <param name="giaddr">Relay agent IP address (default 0.0.0.0).</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A Pad (0) or End (255) option carries data.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option's data exceeds 255 bytes.</exception>
    /// <exception cref="OverflowException">The options together exceed the 32-bit message length.</exception>
    /// <remarks>
    /// Pad (code 0) and End (code 255) are single octets without a length (RFC 2132 §3.1, §3.2). The layer appends
    /// End after the last option unless the caller supplies one. Allocates only the one message array.
    /// </remarks>
    public DhcpV4Layer(
        byte op,
        uint xid,
        IList<DhcpV4Option> options,
        ushort flags = 0,
        IPv4Address ciaddr = default,
        IPv4Address yiaddr = default,
        IPv4Address siaddr = default,
        IPv4Address giaddr = default)
    {
        int length = _MessageLength(options, out bool hasExplicitEnd);
        byte[] buf = new byte[length];
        _WriteMessage(buf, op, xid, options, hasExplicitEnd, flags, ciaddr, yiaddr, siaddr, giaddr);
        _Message = buf;
    }

    /// <summary>Appends a DHCPv4 message (the bytes of the <see cref="DhcpV4Layer"/> constructor) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by the message length. Unchanged when the call throws.</param>
    /// <param name="op">Operation code: 1 = BOOTREQUEST, 2 = BOOTREPLY.</param>
    /// <param name="xid">Transaction identifier.</param>
    /// <param name="options">DHCP options; must not be <c>null</c>.</param>
    /// <param name="flags">Flags field (0x8000 = broadcast, default 0).</param>
    /// <param name="ciaddr">Client IP address (default 0.0.0.0).</param>
    /// <param name="yiaddr">Your (client) IP address (default 0.0.0.0).</param>
    /// <param name="siaddr">Next server IP address (default 0.0.0.0).</param>
    /// <param name="giaddr">Relay agent IP address (default 0.0.0.0).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="options"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A Pad (0) or End (255) option carries data.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option's data exceeds 255 bytes.</exception>
    /// <exception cref="OverflowException">The options together exceed the 32-bit message length.</exception>
    /// <remarks>Allocates nothing.</remarks>
    public static void WriteMessage(
        IBufferWriter<byte> writer,
        byte op,
        uint xid,
        IList<DhcpV4Option> options,
        ushort flags = 0,
        IPv4Address ciaddr = default,
        IPv4Address yiaddr = default,
        IPv4Address siaddr = default,
        IPv4Address giaddr = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _MessageLength(options, out bool hasExplicitEnd);
        Span<byte> dst = writer.GetSpan(length)[..length];

        // A writer span may hold old bytes; the fixed header relies on zeroed chaddr padding, sname and file.
        dst.Clear();
        _WriteMessage(dst, op, xid, options, hasExplicitEnd, flags, ciaddr, yiaddr, siaddr, giaddr);
        writer.Advance(length);
    }

    /// <summary>Validates the options and returns the message length.</summary>
    /// <param name="options">DHCP options.</param>
    /// <param name="hasExplicitEnd"><see langword="true"/> when the caller supplied an End option.</param>
    /// <returns>240 fixed bytes + the encoded options (+ 1 End octet unless supplied).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A Pad or End option carries data.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option's data exceeds 255 bytes.</exception>
    /// <exception cref="OverflowException">The sum overflows.</exception>
    private static int _MessageLength(IList<DhcpV4Option> options, out bool hasExplicitEnd)
    {
        ArgumentNullException.ThrowIfNull(options);
        int optionsLen = 0;
        hasExplicitEnd = false;
        for (int i = 0; i < options.Count; i++)
        {
            DhcpV4Option opt = options[i];

            // RFC 2132 §3.1 / §3.2: Pad and End are one octet with no length field; data would shift every option.
            if (opt.Type is 0 or 255)
            {
                if (!opt.Data.IsEmpty)
                {
                    throw new ArgumentException(Invariant($"DHCPv4 single-octet option {opt.Type} cannot carry data."), nameof(options));
                }

                optionsLen = checked(optionsLen + 1);
                hasExplicitEnd |= opt.Type == 255;
                continue;
            }

            // RFC 2132 §2: the length field is one octet.
            if (opt.Data.Length > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(options), opt.Data.Length,
                    Invariant($"DHCP option {opt.Type} data must not exceed 255 bytes."));
            }

            optionsLen = checked(optionsLen + 2 + opt.Data.Length);
        }

        if (!hasExplicitEnd)
        {
            optionsLen = checked(optionsLen + 1);
        }

        return checked(240 + optionsLen);
    }

    /// <summary>Writes the fixed header, the magic cookie and the validated options into a zeroed
    /// <paramref name="dst"/>.</summary>
    /// <param name="dst">Zeroed destination of at least <see cref="_MessageLength"/> bytes.</param>
    /// <param name="op">Operation code.</param>
    /// <param name="xid">Transaction identifier.</param>
    /// <param name="options">Options that <see cref="_MessageLength"/> accepted.</param>
    /// <param name="hasExplicitEnd">The caller supplied End; no End is appended.</param>
    /// <param name="flags">Flags field.</param>
    /// <param name="ciaddr">Client IP address.</param>
    /// <param name="yiaddr">Your (client) IP address.</param>
    /// <param name="siaddr">Next server IP address.</param>
    /// <param name="giaddr">Relay agent IP address.</param>
    private static void _WriteMessage(
        Span<byte> dst,
        byte op,
        uint xid,
        IList<DhcpV4Option> options,
        bool hasExplicitEnd,
        ushort flags,
        IPv4Address ciaddr,
        IPv4Address yiaddr,
        IPv4Address siaddr,
        IPv4Address giaddr)
    {
        // BOOTP fixed header (chaddr hard-wired to AA:BB:CC:DD:EE:FF per test convention).
        dst[0] = op;
        dst[1] = 1; // htype = Ethernet
        dst[2] = 6; // hlen  = 6
        dst[3] = 0; // hops
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(4, 4), xid);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(8, 2), 0);     // secs
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(10, 2), flags);
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(12, 4), ciaddr.RawValue);
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(16, 4), yiaddr.RawValue);
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(20, 4), siaddr.RawValue);
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(24, 4), giaddr.RawValue);
        dst[28] = 0xAA;
        dst[29] = 0xBB;
        dst[30] = 0xCC;
        dst[31] = 0xDD;
        dst[32] = 0xEE;
        dst[33] = 0xFF;
        // chaddr[6..15], sname[64], file[128] stay zero.
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(236, 4), MagicCookie);

        // Options: Pad and End are the code octet alone, every other option is code, length, data.
        int pos = 240;
        for (int i = 0; i < options.Count; i++)
        {
            DhcpV4Option opt = options[i];
            dst[pos++] = opt.Type;
            if (opt.Type is 0 or 255)
            {
                continue;
            }

            dst[pos++] = (byte)opt.Data.Length;
            opt.Data.Span.CopyTo(dst.Slice(pos, opt.Data.Length));
            pos += opt.Data.Length;
        }

        if (!hasExplicitEnd)
        {
            dst[pos] = 255; // End option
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
