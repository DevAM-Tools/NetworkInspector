// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// ARP (Address Resolution Protocol) layer for Ethernet/IPv4 (28 bytes).
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IProtocolLayer"/> — sits directly on Ethernet (no transport layer above).</item>
///   <item><see cref="ILinkChild"/> — EtherType 0x0806 so an outer Ethernet/VLAN
///   auto-patches its EtherType; ARP has no IP protocol number, so it cannot sit inside IP.</item>
/// </list>
/// <para>ARP carries no inner protocol and has no post-fix work.</para>
/// </remarks>
public readonly struct ArpLayer : IFixPhaseParticipant, IStatelessLayer, IPseudoHeaderIndependent,
    IProvidesProtocolType, ILinkChild
{
    #region Configuration and state

    /// <summary>ARP operation: request.</summary>
    public const ushort OpcodeRequest = 1;

    /// <summary>ARP operation: reply.</summary>
    public const ushort OpcodeReply = 2;

    /// <summary>
    /// ARP operation code written verbatim; any value is accepted, <see cref="OpcodeRequest"/> and
    /// <see cref="OpcodeReply"/> are the common ones.
    /// </summary>
    private readonly ushort _Opcode;

    /// <summary>Sender hardware address (SHA).</summary>
    private readonly MacAddress _SenderMac;

    /// <summary>Sender protocol address (SPA).</summary>
    private readonly IPv4Address _SenderIp;

    /// <summary>Target hardware address (THA); all zero in a request.</summary>
    private readonly MacAddress _TargetMac;

    /// <summary>Target protocol address (TPA).</summary>
    private readonly IPv4Address _TargetIp;

    #endregion

    #region Construction

    /// <summary>Creates an ARP layer.</summary>
    /// <param name="opcode">ARP operation (<see cref="OpcodeRequest"/> or <see cref="OpcodeReply"/>).</param>
    /// <param name="senderMac">Sender hardware address.</param>
    /// <param name="senderIp">Sender IPv4 address.</param>
    /// <param name="targetMac">Target hardware address (MAC zero for requests).</param>
    /// <param name="targetIp">Target IPv4 address.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ArpLayer(ushort opcode, MacAddress senderMac, IPv4Address senderIp, MacAddress targetMac,
        IPv4Address targetIp)
    {
        _Opcode = opcode;
        _SenderMac = senderMac;
        _SenderIp = senderIp;
        _TargetMac = targetMac;
        _TargetIp = targetIp;
    }

    /// <summary>Creates an ARP layer accepting raw <see langword="uint"/> values for the IPv4 addresses.</summary>
    /// <param name="opcode">ARP operation (<see cref="OpcodeRequest"/> or <see cref="OpcodeReply"/>).</param>
    /// <param name="senderMac">Sender hardware address.</param>
    /// <param name="senderIp">Sender IPv4 address as a 32-bit big-endian value.</param>
    /// <param name="targetMac">Target hardware address (MAC zero for requests).</param>
    /// <param name="targetIp">Target IPv4 address as a 32-bit big-endian value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ArpLayer(ushort opcode, MacAddress senderMac, uint senderIp, MacAddress targetMac, uint targetIp)
        : this(opcode, senderMac, new IPv4Address(senderIp), targetMac, new IPv4Address(targetIp))
    {
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ArpHeader.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => EtherTypes.Arp;
    }

    /// <inheritdoc />
    public ushort EtherType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => EtherTypes.Arp;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        ArpHeader hdr = ArpHeader.Create(_Opcode, _SenderMac, _SenderIp, _TargetMac, _TargetIp);
        // Invariant: dst is exactly HeaderSize (IStatelessLayer contract), so TryWrite cannot fail here.
        _ = hdr.TryWrite(dst, out _);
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
        // ARP has no post-fix work.
    }

    #endregion
}
