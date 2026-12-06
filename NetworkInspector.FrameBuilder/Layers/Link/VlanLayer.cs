// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// IEEE 802.1Q VLAN tag (4 bytes) for the <see cref="FrameStack"/> API.
/// Sits between Ethernet and the next-network-layer; for QinQ multiple
/// instances may be stacked.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IInteriorLayer"/> — carries inner layers; it is never the root of a stack.</item>
///   <item><see cref="ILinkChild"/> / <see cref="IProvidesProtocolType"/> — EtherType 0x8100 (or 0x88A8 for QinQ),
///   so the outer Ethernet/VLAN layer auto-patches its EtherType to the TPID.</item>
///   <item><see cref="IAcceptsLinkChild"/> — patches its own
///   <c>InnerEtherType</c> field from the next-inner layer's <see cref="ILinkChild.EtherType"/>; the inner
///   EtherType cannot be pinned.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header.</item>
/// </list>
/// <para>
/// MTU: VLAN is intentionally <em>not</em> <see cref="IProvidesMtu"/>.  The outer link layer's
/// <see cref="IProvidesMtu.LinkMtu"/> bounds the whole frame, the 4-byte tag included, so the tag
/// reduces the room left for the payload without an MTU of its own.
/// </para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct VlanLayer :
    IFixPhaseParticipant, IStatelessLayer, IInteriorLayer, IPseudoHeaderIndependent,
    IProvidesProtocolType, ILinkChild, IAcceptsLinkChild
{
    #region Configuration and state

    /// <summary>Byte offset of the inner EtherType field within the VLAN tag.</summary>
    private const int _InnerEtherTypeOffset = 2;

    /// <summary>VLAN identifier for the TCI, 0..4095 (checked by the constructors).</summary>
    private readonly ushort _VlanId;

    /// <summary>Priority Code Point for the TCI, 0..7 (checked by the constructors).</summary>
    private readonly byte _Pcp;

    /// <summary>Drop Eligible Indicator for the TCI, 0..1 (checked by the constructors).</summary>
    private readonly byte _Dei;

    /// <summary><c>true</c> when the tag announces TPID 0x88A8 (QinQ) to the outer layer, <c>false</c> for
    /// 0x8100.</summary>
    private readonly bool _IsQinQ;

    #endregion

    #region Construction

    /// <summary>Creates a standard 802.1Q VLAN tag (TPID 0x8100).</summary>
    /// <param name="vlanId">VLAN identifier (0–4095).</param>
    /// <param name="pcp">Priority Code Point (0–7). Default 0.</param>
    /// <param name="dei">Drop Eligible Indicator (0–1). Default 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="vlanId"/> &gt; 4095, <paramref name="pcp"/> &gt; 7, or <paramref name="dei"/> &gt; 1.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VlanLayer(ushort vlanId, byte pcp = 0, byte dei = 0)
    {
        // Reject values the 12/3/1-bit TCI fields cannot carry instead of masking them in WriteHeader.
        VlanTag.ValidateTciFields(vlanId, pcp, dei);
        _VlanId = vlanId;
        _Pcp = pcp;
        _Dei = dei;
        _IsQinQ = false;
    }

    /// <summary>Creates a VLAN tag with explicit TPID selection (standard 0x8100 vs. QinQ 0x88A8).</summary>
    /// <param name="vlanId">VLAN identifier (0–4095).</param>
    /// <param name="isQinQ"><c>true</c> for QinQ (0x88A8), <c>false</c> for standard (0x8100).</param>
    /// <param name="pcp">Priority Code Point (0–7). Default 0.</param>
    /// <param name="dei">Drop Eligible Indicator (0–1). Default 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="vlanId"/> &gt; 4095, <paramref name="pcp"/> &gt; 7, or <paramref name="dei"/> &gt; 1.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VlanLayer(ushort vlanId, bool isQinQ, byte pcp = 0, byte dei = 0)
    {
        // Reject values the 12/3/1-bit TCI fields cannot carry instead of masking them in WriteHeader.
        VlanTag.ValidateTciFields(vlanId, pcp, dei);
        _VlanId = vlanId;
        _Pcp = pcp;
        _Dei = dei;
        _IsQinQ = isQinQ;
    }

    #endregion

    #region Header write and EtherType patch

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => VlanTag.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (_IsQinQ)
            {
                return EtherTypes.QinQ;
            }

            return EtherTypes.VlanTagged;
        }
    }

    /// <inheritdoc />
    public ProtocolNamespace ConsumedNamespace
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolNamespace.EtherType;
    }

    /// <inheritdoc />
    public ushort EtherType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolType;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        VlanTag tag = new()
        {
            Tci = VlanTag.MakeTci(_VlanId, _Pcp, _Dei),
            InnerEtherType = (ushort)0, // patched by PatchNextProtocol
        };
        // Invariant: dst is exactly HeaderSize (IStatelessLayer contract), so TryWrite cannot fail here.
        _ = tag.TryWrite(dst, out _);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
        => BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _InnerEtherTypeOffset, 2), nextProtocol);

    #endregion

    #region Post-fix phases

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
        // VLAN has no post-fix work in any phase.
    }

    #endregion
}
