// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// ICMPv6 Neighbor Advertisement layer (type 136) for the <see cref="FrameStack"/> API.
/// </summary>
/// <remarks>
/// <para>RFC 4861 §4.4 Neighbor Advertisement wire format:</para>
/// <code>
/// Bytes 0-3:   ICMPv6 header (type=136, code=0, checksum)
/// Bytes 4-7:   Flags: R[31] | S[30] | O[29] | Reserved[28:0]
/// Bytes 8-23:  Target Address (IPv6)
/// Bytes 24+:   Options (the payload passed to Build)
/// </code>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct IcmpV6NeighborAdvertisementLayer :
    IFixPhaseParticipant, IStatelessLayer, IProvidesProtocolType, INetworkChild, IRequiresIPv6Carrier
{
    #region Configuration and state

    /// <summary>Header size in bytes.</summary>
    public const int HeaderBytes = 24;

    /// <summary>Flags word written big-endian into bytes 4–7: R, S and O in bits 31–29, reserved bits zero.</summary>
    private readonly uint _Flags;

    /// <summary>Advertised target address written into bytes 8–23.</summary>
    private readonly IPv6Address _TargetAddress;

    /// <summary>Checksum pinned by the caller; meaningful only when <see cref="_ChecksumIsExplicit"/> is
    /// <c>true</c>.</summary>
    private readonly ushort _ExplicitChecksum;

    /// <summary><c>true</c> when the caller pinned the checksum; the post-fix then writes it instead of computing
    /// one.</summary>
    private readonly bool _ChecksumIsExplicit;

    #endregion

    #region Construction

    /// <summary>Creates an ICMPv6 Neighbor Advertisement layer.</summary>
    /// <param name="targetAddress">IPv6 address being advertised.</param>
    /// <param name="router"><c>true</c> if the sender is a router (R-bit).</param>
    /// <param name="solicited"><c>true</c> if this is in response to a Neighbor Solicitation (S-bit).</param>
    /// <param name="overrideFlag"><c>true</c> if the link-layer address should override cached values (O-bit).</param>
    /// <param name="checksum">Checksum; default is auto-compute.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6NeighborAdvertisementLayer(
        IPv6Address targetAddress,
        bool router = false,
        bool solicited = true,
        bool overrideFlag = true,
        Auto<ushort> checksum = default)
    {
        _TargetAddress = targetAddress;
        uint flags = 0;
        if (router)
        {
            flags |= 0x80000000u;
        }
        if (solicited)
        {
            flags |= 0x40000000u;
        }
        if (overrideFlag)
        {
            flags |= 0x20000000u;
        }
        _Flags = flags;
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
        dst[0] = 136; // type: Neighbor Advertisement
        dst[1] = 0;   // code
        dst[2] = 0;   // checksum (patched later)
        dst[3] = 0;
        BinaryPrimitives.WriteUInt32BigEndian(dst[4..8], _Flags);
        _TargetAddress.ToBytes(dst[8..24]);
    }

    #endregion

    #region Post-fix phases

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
        IcmpV6RouterSolicitationLayer.ApplyIcmpV6Checksum(frame, myOffset, myLength, ref ctx, _ChecksumIsExplicit,
            _ExplicitChecksum);
    }

    #endregion
}
