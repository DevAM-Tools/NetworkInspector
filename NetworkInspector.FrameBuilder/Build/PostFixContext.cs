// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Carries cross-layer information needed by the post-fix phases of a frame
/// build.  Lives entirely on the stack as a <c>ref struct</c>.
/// </summary>
/// <remarks>
/// <para>
/// Network layers populate the pseudo-header fields during
/// <see cref="FixPhase.PublishPseudoHeader"/>; transport layers consume them
/// during <see cref="FixPhase.InnerChecksum"/>.
/// </para>
/// <para>
/// The <see cref="LayerOffsets"/> span is sized to the cons-list depth and
/// addresses layers in <em>outer→inner</em> order: index 0 is the link layer.
/// The <see cref="TransportOffset"/> + <see cref="TransportEnd"/> fields delimit
/// the transport-layer header + payload so the checksum routines can read it
/// without knowing the cons-list shape.
/// </para>
/// </remarks>
public ref struct PostFixContext
{
    #region Frame geometry

    /// <summary>Total bytes that were written to the frame (header(s) + payload).</summary>
    public int TotalLength
    {
        get; set;
    }

    /// <summary>Per-layer header start offsets, outer→inner.  Length == cons-list depth.</summary>
    internal Span<int> LayerOffsets;

    /// <summary>Number of valid entries in <see cref="LayerOffsets"/>.</summary>
    public int LayerCount
    {
        get; set;
    }

    #endregion

    #region Pseudo-header

    /// <summary>Pseudo-header source IP (4 bytes IPv4, 16 bytes IPv6).  Empty if not set.</summary>
    public Span<byte> PseudoSrcIp
    {
        get; set;
    }

    /// <summary>Pseudo-header destination IP (4 / 16 bytes).  Empty if not set.</summary>
    public Span<byte> PseudoDstIp
    {
        get; set;
    }

    /// <summary>Length of the pseudo-header IP-address portion in bytes (4 or 16).</summary>
    public byte PseudoIpLength
    {
        get; set;
    }

    /// <summary><c>true</c> when the pseudo-header is an IPv6 pseudo-header.</summary>
    public bool PseudoIsIPv6
    {
        get; set;
    }

    /// <summary>
    /// <c>true</c> when an outer layer published a pseudo-header whose address length matches its
    /// IP version: 4 bytes for IPv4, 16 bytes for IPv6.  Transport layers check it before the
    /// checksum, so a composition without a usable pseudo-header reports
    /// <see cref="BuildStatus.InvalidLayerState"/> instead of throwing inside the build.
    /// </summary>
    internal readonly bool HasPseudoHeader
        => PseudoIsIPv6
            ? PseudoIpLength == 16
            : PseudoIpLength == 4;

    /// <summary>
    /// <c>true</c> when an outer layer published an IPv6 pseudo-header (16-byte addresses), the only
    /// one an ICMPv6 checksum may use (RFC 4443 §2.3).
    /// </summary>
    internal readonly bool HasIPv6PseudoHeader => PseudoIsIPv6 && PseudoIpLength == 16;

    /// <summary>IP protocol number for the pseudo-header (e.g. 6 = TCP, 17 = UDP, 58 = ICMPv6).</summary>
    public byte PseudoProtocol
    {
        get; set;
    }

    #endregion

    #region Transport range and outcome

    /// <summary>Frame offset where the transport layer's header starts.</summary>
    public int TransportOffset
    {
        get; set;
    }

    /// <summary>Frame offset where the transport layer's header + payload ends (exclusive).</summary>
    public int TransportEnd
    {
        get; set;
    }

    /// <summary>
    /// Outcome of the post-fix walk.  Layers that detect a conformance / state
    /// violation during a phase set this to a non-<see cref="BuildStatus.Success"/>
    /// value instead of throwing; the build engine behind
    /// <see cref="FrameSequence{TStack,TTrailer,TInterceptor}"/> and
    /// <see cref="StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/> inspects it
    /// after every post-fix walk that runs (each <see cref="FixPhase"/> in which a layer of
    /// the stack acts) and aborts the build with that status before the next walk runs.
    /// A <c>default</c> context starts at <see cref="BuildStatus.Success"/> (value 0).
    /// </summary>
    public BuildStatus Status
    {
        get; set;
    }

    #endregion
}
