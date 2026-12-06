// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// ICMPv6 Router Advertisement layer (type 134) for the <see cref="FrameStack"/> API.
/// </summary>
/// <remarks>
/// <para>RFC 4861 §4.2 Router Advertisement wire format:</para>
/// <code>
/// Bytes 0-3:  ICMPv6 header (type=134, code=0, checksum)
/// Byte  4:    Cur Hop Limit
/// Byte  5:    M-bit[7] | O-bit[6] | H-bit[5] | Prf[4:3] | Reserved[2:0]
/// Bytes 6-7:  Router Lifetime (seconds)
/// Bytes 8-11: Reachable Time (milliseconds)
/// Bytes 12-15:Retrans Timer (milliseconds)
/// Bytes 16+:  Options (the payload passed to Build)
/// </code>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct IcmpV6RouterAdvertisementLayer :
    IFixPhaseParticipant, IStatelessLayer, IProvidesProtocolType, INetworkChild, IRequiresIPv6Carrier
{
    #region Configuration and state

    /// <summary>Header size in bytes.</summary>
    public const int HeaderBytes = 16;

    /// <summary>Cur Hop Limit written into byte 4.</summary>
    private readonly byte _CurHopLimit;

    /// <summary>Flags byte written into byte 5: M in bit 7, O in bit 6, every other bit zero.</summary>
    private readonly byte _Flags;

    /// <summary>Router Lifetime in seconds, written big-endian into bytes 6–7; 0 means not a default router.</summary>
    private readonly ushort _RouterLifetime;

    /// <summary>Reachable Time in milliseconds, written big-endian into bytes 8–11; 0 means unspecified.</summary>
    private readonly uint _ReachableTime;

    /// <summary>Retrans Timer in milliseconds, written big-endian into bytes 12–15; 0 means unspecified.</summary>
    private readonly uint _RetransTimer;

    /// <summary>Checksum pinned by the caller; meaningful only when <see cref="_ChecksumIsExplicit"/> is
    /// <c>true</c>.</summary>
    private readonly ushort _ExplicitChecksum;

    /// <summary><c>true</c> when the caller pinned the checksum; the post-fix then writes it instead of computing
    /// one.</summary>
    private readonly bool _ChecksumIsExplicit;

    #endregion

    #region Construction

    /// <summary>
    /// Creates an ICMPv6 Router Advertisement layer with Cur Hop Limit 64, no M/O flags, Router Lifetime
    /// 1800 s, unspecified reachable and retransmission timers, and an auto-computed checksum.
    /// </summary>
    /// <remarks>
    /// Required because C# does not invoke a constructor with only optional parameters for
    /// <c>new IcmpV6RouterAdvertisementLayer()</c>; the struct would otherwise be zero-initialized and emit
    /// Cur Hop Limit 0 and Router Lifetime 0.  <c>default(IcmpV6RouterAdvertisementLayer)</c> still is
    /// all-zero apart from the type byte.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6RouterAdvertisementLayer()
        : this(curHopLimit: 64)
    {
    }

    /// <summary>Creates an ICMPv6 Router Advertisement layer.</summary>
    /// <param name="curHopLimit">Current hop limit recommended to hosts (64 is the common value).</param>
    /// <param name="managed">M-bit: hosts use stateful address configuration.</param>
    /// <param name="other">O-bit: hosts use stateful configuration for other info.</param>
    /// <param name="routerLifetimeSec">Router lifetime in seconds (0 = not default router).</param>
    /// <param name="reachableTimeMs">Reachable time in milliseconds (0 = unspecified).</param>
    /// <param name="retransTimerMs">Retransmission timer in milliseconds (0 = unspecified).</param>
    /// <param name="checksum">Checksum; default is auto-compute.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IcmpV6RouterAdvertisementLayer(
        byte curHopLimit,
        bool managed = false,
        bool other = false,
        ushort routerLifetimeSec = 1800,
        uint reachableTimeMs = 0,
        uint retransTimerMs = 0,
        Auto<ushort> checksum = default)
    {
        _CurHopLimit = curHopLimit;
        byte flags = 0;
        if (managed)
        {
            flags |= 0x80;
        }
        if (other)
        {
            flags |= 0x40;
        }
        _Flags = flags;
        _RouterLifetime = routerLifetimeSec;
        _ReachableTime = reachableTimeMs;
        _RetransTimer = retransTimerMs;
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
        dst[0] = 134; // type: Router Advertisement
        dst[1] = 0;   // code
        dst[2] = 0;   // checksum (patched later)
        dst[3] = 0;
        dst[4] = _CurHopLimit;
        dst[5] = _Flags;
        BinaryPrimitives.WriteUInt16BigEndian(dst[6..8], _RouterLifetime);
        BinaryPrimitives.WriteUInt32BigEndian(dst[8..12], _ReachableTime);
        BinaryPrimitives.WriteUInt32BigEndian(dst[12..16], _RetransTimer);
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
