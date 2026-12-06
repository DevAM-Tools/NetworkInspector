// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// IEEE 802.2 LLC (Logical Link Control) sub-layer, including SNAP extension,
/// for the <see cref="FrameStack"/> API.
/// </summary>
/// <remarks>
/// <para>
/// In plain LLC mode (no SNAP), the header is 3 bytes:
/// </para>
/// <code>
/// Byte 0:   DSAP
/// Byte 1:   SSAP
/// Byte 2:   Control field (U-frame: 0x03)
/// </code>
/// <para>
/// In SNAP mode (DSAP = 0xAA, SSAP = 0xAA, Control = 0x03), the header is 8 bytes:
/// </para>
/// <code>
/// Byte 0:   DSAP = 0xAA
/// Byte 1:   SSAP = 0xAA
/// Byte 2:   Control = 0x03
/// Bytes 3-5: OUI (organization code, typically 00:00:00)
/// Bytes 6-7: EtherType (carries the upper-layer protocol)
/// </code>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IInteriorLayer"/> — sits between IEEE 802.3 Ethernet and upper layers.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header.</item>
///   <item><see cref="IAcceptsLinkChild"/> — in SNAP mode, auto-patches the SNAP EtherType from the next
///   <see cref="ILinkChild"/> unless it was pinned; in plain LLC mode the header has no EtherType field and
///   <see cref="PatchNextProtocol"/> is a no-op.</item>
///   <item><see cref="IPayloadLayer"/> — needs no next-protocol field on the outer 802.3 Ethernet layer (whose
///   type/length field the caller pins), so it composes onto any interior layer.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct LlcLayer :
    IFixPhaseParticipant, IStatelessLayer, IInteriorLayer, IPayloadLayer, IPseudoHeaderIndependent, IAcceptsLinkChild
{
    #region Configuration and state

    /// <summary>SNAP DSAP/SSAP constant per IEEE 802.2.</summary>
    public const byte SnapSap = 0xAA;

    /// <summary>SNAP control field for Unnumbered Information (UI).</summary>
    public const byte SnapControl = 0x03;

    /// <summary>Byte offset to the EtherType field in the SNAP variant.</summary>
    private const int _EtherTypeOffset = 6;

    /// <summary>Destination SAP written into byte 0; <see cref="SnapSap"/> in SNAP mode.</summary>
    private readonly byte _Dsap;

    /// <summary>Source SAP written into byte 1; <see cref="SnapSap"/> in SNAP mode.</summary>
    private readonly byte _Ssap;

    /// <summary>Control field written into byte 2; <see cref="SnapControl"/> in SNAP mode.</summary>
    private readonly byte _Control;

    /// <summary>The 24-bit SNAP OUI (0..0xFFFFFF) written big-endian into bytes 3..5; 0 in plain LLC mode.</summary>
    private readonly uint _OuiAndEtherType;

    /// <summary><c>true</c> for the 8-byte SNAP header, <c>false</c> for the 3-byte plain LLC header.</summary>
    private readonly bool _IsSnap;

    /// <summary>Explicit SNAP EtherType when the caller pinned one; 0 otherwise and in plain LLC mode.</summary>
    private readonly ushort _ExplicitEtherType;

    /// <summary><c>true</c> when the caller pinned the SNAP EtherType; always <c>false</c> in plain LLC mode.</summary>
    private readonly bool _EtherTypeIsExplicit;

    #endregion

    #region Construction

    /// <summary>
    /// Creates a plain LLC layer (3-byte header, no SNAP extension).
    /// </summary>
    /// <param name="dsap">Destination SAP value.</param>
    /// <param name="ssap">Source SAP value.</param>
    /// <param name="control">Control field (default 0x03 = Unnumbered Information).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LlcLayer(byte dsap, byte ssap, byte control = 0x03)
    {
        _Dsap = dsap;
        _Ssap = ssap;
        _Control = control;
        _IsSnap = false;
        _OuiAndEtherType = 0;
        _EtherTypeIsExplicit = false;
        _ExplicitEtherType = 0;
    }

    /// <summary>
    /// Creates a SNAP LLC layer (8-byte header, DSAP=0xAA, SSAP=0xAA, Control=0x03).
    /// </summary>
    /// <param name="oui">
    /// 3-byte OUI (organization code, 0..0xFFFFFF), default 0x000000 for generic Ethernet types.
    /// </param>
    /// <param name="etherType">EtherType value; use <see cref="Auto.Compute"/> (default) to auto-fill from the inner
    /// layer.</param>
    /// <returns>The SNAP layer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="oui"/> does not fit 24 bits.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static LlcLayer CreateSnap(uint oui = 0, Auto<ushort> etherType = default)
    {
        // The OUI field is 3 bytes; reject a wider value instead of masking its high byte away.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(oui, 0xFF_FFFFu, nameof(oui));
        bool isExplicit = etherType.TryGetExplicit(out ushort v);
        return new LlcLayer(oui, v, isExplicit);
    }

    /// <summary>Creates the SNAP variant: DSAP/SSAP <see cref="SnapSap"/>, control <see cref="SnapControl"/>.</summary>
    /// <param name="oui">24-bit OUI, already checked by <see cref="CreateSnap"/>.</param>
    /// <param name="etherType">Pinned EtherType; meaningful only when <paramref name="etherTypeIsExplicit"/> is
    /// <c>true</c>.</param>
    /// <param name="etherTypeIsExplicit"><c>true</c> when <paramref name="etherType"/> is pinned; <c>false</c> to patch
    /// it from the inner layer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private LlcLayer(uint oui, ushort etherType, bool etherTypeIsExplicit)
    {
        _Dsap = SnapSap;
        _Ssap = SnapSap;
        _Control = SnapControl;
        _IsSnap = true;
        _OuiAndEtherType = oui;
        _ExplicitEtherType = etherType;
        _EtherTypeIsExplicit = etherTypeIsExplicit;
    }

    #endregion

    #region Header write and EtherType patch

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (_IsSnap)
            {
                return 8;
            }

            return 3;
        }
    }

    /// <inheritdoc />
    public ProtocolNamespace ConsumedNamespace
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolNamespace.EtherType;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        dst[0] = _Dsap;
        dst[1] = _Ssap;
        dst[2] = _Control;
        if (!_IsSnap)
        {
            return;
        }
        // OUI (3 bytes, big-endian)
        dst[3] = (byte)(_OuiAndEtherType >> 16);
        dst[4] = (byte)(_OuiAndEtherType >> 8);
        dst[5] = (byte)_OuiAndEtherType;
        // EtherType (patched in PatchNextProtocol if not explicit)
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(6, 2), _ExplicitEtherType);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
    {
        if (_IsSnap && !_EtherTypeIsExplicit)
        {
            BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(myOffset + _EtherTypeOffset, 2), nextProtocol);
        }
    }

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
        // No post-fix processing needed.
    }

    #endregion
}
