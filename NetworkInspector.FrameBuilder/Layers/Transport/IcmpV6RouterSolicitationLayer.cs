// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// ICMPv6 Router Solicitation layer (type 133) for the <see cref="FrameStack"/> API.
/// </summary>
/// <remarks>
/// <para>RFC 4861 §4.1 Router Solicitation wire format:</para>
/// <code>
/// Bytes 0-3:  ICMPv6 header (type=133, code=0, checksum)
/// Bytes 4-7:  Reserved (must be zero)
/// Bytes 8+:   Options (the payload passed to Build)
/// </code>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct IcmpV6RouterSolicitationLayer :
    IFixPhaseParticipant, IStatelessLayer, IProvidesProtocolType, INetworkChild, IRequiresIPv6Carrier
{
    #region Configuration and state

    /// <summary>Offset of the Checksum field within every ICMPv6 header; shared by the other ICMPv6 layers'
    /// checksum.</summary>
    private const int _ChecksumOffset = 2;

    /// <summary>Header size in bytes (4-byte ICMPv6 common + 4-byte reserved).</summary>
    public const int HeaderBytes = 8;

    /// <summary>Explicit checksum value when the caller pinned one.</summary>
    private readonly ushort _ExplicitChecksum;

    /// <summary><c>true</c> when the caller supplied a verbatim checksum.</summary>
    private readonly bool _ChecksumIsExplicit;

    #endregion

    #region Construction

    /// <summary>Creates an ICMPv6 Router Solicitation layer (type 133) with an auto-computed checksum.</summary>
    /// <remarks>
    /// Explicit so that <c>new IcmpV6RouterSolicitationLayer()</c> binds to a real constructor instead of
    /// zero-initialization; the parameterized overload requires its argument.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6RouterSolicitationLayer()
        : this(checksum: default)
    {
    }

    /// <summary>Creates an ICMPv6 Router Solicitation layer.</summary>
    /// <param name="checksum">
    /// Checksum; <see cref="Auto.Compute"/> (<see langword="default"/>) auto-computes it.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6RouterSolicitationLayer(Auto<ushort> checksum)
    {
        _ChecksumIsExplicit = checksum.TryGetExplicit(out ushort v);
        _ExplicitChecksum = v;
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize => HeaderBytes;

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IcmpV6;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IcmpV6;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        dst[0] = 133; // type: Router Solicitation
        dst[1] = 0;   // code
        dst[2] = 0;   // checksum (patched later)
        dst[3] = 0;
        dst[4] = 0;   // reserved
        dst[5] = 0;
        dst[6] = 0;
        dst[7] = 0;
    }

    #endregion

    #region Post-fix phases and shared ICMPv6 checksum

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.InnerChecksum;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        if (phase != FixPhase.InnerChecksum)
        {
            return;
        }
        ApplyIcmpV6Checksum(frame, myOffset, myLength, ref ctx, _ChecksumIsExplicit, _ExplicitChecksum);
    }

    /// <summary>
    /// Shared ICMPv6 checksum computation helper: writes the pinned value, or the checksum over the
    /// IPv6 pseudo-header and the message.  Sets <see cref="BuildStatus.InvalidLayerState"/> on
    /// <paramref name="ctx"/> when no IPv6 pseudo-header was published.
    /// </summary>
    /// <param name="frame">Complete frame.</param>
    /// <param name="myOffset">Offset of the ICMPv6 header.</param>
    /// <param name="myLength">Bytes of the ICMPv6 message (header plus body).</param>
    /// <param name="ctx">Post-fix context carrying the pseudo-header.</param>
    /// <param name="isExplicit"><c>true</c> when the caller pinned the checksum.</param>
    /// <param name="explicitValue">The pinned checksum; used only when <paramref name="isExplicit"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ApplyIcmpV6Checksum(
        scoped Span<byte> frame,
        int myOffset,
        int myLength,
        scoped ref PostFixContext ctx,
        bool isExplicit,
        ushort explicitValue)
    {
        if (isExplicit)
        {
            BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _ChecksumOffset, 2), explicitValue);
            return;
        }

        // RFC 4443 §2.3: the checksum always covers the IPv6 pseudo-header.  The Then(...)
        // constraints require an IPv6 carrier; an IPv6 extension header placed on IPv4 still
        // passes them, so the published pseudo-header is checked here instead of computing over
        // IPv4 addresses or throwing inside MoveNext.
        if (!ctx.HasIPv6PseudoHeader)
        {
            ctx.Status = BuildStatus.InvalidLayerState;
            return;
        }

        frame[myOffset + _ChecksumOffset] = 0;
        frame[myOffset + _ChecksumOffset + 1] = 0;
        ReadOnlySpan<byte> segment = frame.Slice(myOffset, myLength);
        ReadOnlySpan<byte> srcIp = ctx.PseudoSrcIp[..ctx.PseudoIpLength];
        ReadOnlySpan<byte> dstIp = ctx.PseudoDstIp[..ctx.PseudoIpLength];
        ushort checksum = ChecksumUtils.PseudoHeaderIPv6(srcIp, dstIp, IpProtocols.IcmpV6, segment);
        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _ChecksumOffset, 2), checksum);
    }

    #endregion
}
