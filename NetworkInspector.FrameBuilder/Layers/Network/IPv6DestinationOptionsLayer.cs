// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// IPv6 Destination Options extension header (RFC 8200 §4.6, IP protocol 60).
/// Minimal 8-byte form with a PadN option.
/// </summary>
public readonly struct IPv6DestinationOptionsLayer :
    IFixPhaseParticipant, IStatelessLayer, IInteriorLayer, IPseudoHeaderIndependent, IIPv6ExtensionLayer,
    IProvidesProtocolType, INetworkChild,
    IAcceptsNetworkChild, IProvidesIPv6PseudoHeader
{
    /// <summary>NextHeader value pinned by the caller; meaningful only when <see cref="_NextHeaderIsExplicit"/> is
    /// <c>true</c>.</summary>
    private readonly byte _ExplicitNextHeader;

    /// <summary><c>true</c> when the caller pinned NextHeader; the inner layer's protocol then never overwrites
    /// it.</summary>
    private readonly bool _NextHeaderIsExplicit;

    /// <summary>Creates a Destination Options header layer.</summary>
    /// <param name="nextHeader">
    /// NextHeader field; <see cref="Auto.Compute"/> (default) means auto-patch from inner.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPv6DestinationOptionsLayer(Auto<byte> nextHeader = default)
    {
        _NextHeaderIsExplicit = nextHeader.TryGetExplicit(out byte nh);
        _ExplicitNextHeader = nh;
    }

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IPv6OptionsExtensionHeader.Size;
    }

    /// <inheritdoc />
    public ushort ProtocolType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IPv6DestinationOptions;
    }

    /// <inheritdoc />
    public ProtocolNamespace ConsumedNamespace
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ProtocolNamespace.IpProtocol;
    }

    /// <inheritdoc />
    public byte IpProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ExtensionProtocol;
    }

    /// <inheritdoc />
    public byte ExtensionProtocol
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IpProtocols.IPv6DestinationOptions;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
        => IPv6ExtensionLayerHelpers.WriteHeader(dst, _ExplicitNextHeader);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
        => IPv6ExtensionLayerHelpers.PatchNextProtocol(frame, myOffset, nextProtocol, _NextHeaderIsExplicit);

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.PublishPseudoHeader;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
        => IPv6ExtensionLayerHelpers.ApplyPostFix(phase, frame, myOffset, myLength, ref ctx, HeaderSize);
}
