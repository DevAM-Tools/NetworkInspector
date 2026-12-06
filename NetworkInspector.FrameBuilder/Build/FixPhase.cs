// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Phase of post-fix processing.  Each phase walks the cons-list once; layers
/// participate only in the phases they care about, and a phase in which no layer
/// of the stack acts is skipped.
/// </summary>
/// <remarks>
/// Sync: the internal <c>FixPhaseMask</c> holds one bit per value at <c>1 &lt;&lt; value</c>; a new
/// value needs its bit there and a place in the engine's phase order.
/// </remarks>
public enum FixPhase : byte
{
    /// <summary>
    /// Fill in length fields (IP TotalLength / PayloadLength, UDP Length, …).
    /// Walked outer→inner so transport layers can read their containing IP
    /// length if they need to.
    /// </summary>
    Length = 0,

    /// <summary>
    /// Network layers publish their pseudo-header source/destination/protocol
    /// data into <see cref="PostFixContext"/> so transport layers can compute
    /// pseudo-header checksums.
    /// </summary>
    PublishPseudoHeader = 1,

    /// <summary>
    /// Compute transport-layer checksums (TCP/UDP/ICMPv6).  Like every phase the
    /// walk is outer→inner; the separate <see cref="OuterChecksum"/> phase that
    /// follows guarantees that header-only checksums (IPv4) see the final transport bytes.
    /// </summary>
    InnerChecksum = 2,

    /// <summary>
    /// Compute outer checksums (IPv4 header checksum).
    /// </summary>
    OuterChecksum = 3,

    /// <summary>
    /// Trailer phase (FCS, padding, MIC, auth-tag).  Runs last after every
    /// length / checksum is finalised.
    /// </summary>
    Trailer = 4,
}
