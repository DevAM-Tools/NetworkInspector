// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Outcome of a frame-build operation. Surfaced via
/// <see cref="FrameSequence{TStack,TTrailer,TInterceptor}.Status"/> so the
/// caller can distinguish success from expected runtime situations
/// <em>without</em> using exceptions in the hot path.
/// </summary>
public enum BuildStatus : byte
{
    /// <summary>The frame was built successfully.</summary>
    Success = 0,

    /// <summary>
    /// The provided destination buffer is too small to hold a single frame, or the
    /// unfragmented frame is longer than <see cref="Array.MaxLength"/>, so no buffer
    /// (neither the caller's nor the fragmentation scratch) can hold it.
    /// </summary>
    BufferTooSmall = 1,

    /// <summary>
    /// The payload (with all layer headers) does not fit into one frame and the
    /// stack contains no <see cref="IFragmentable"/> layer to split it.
    /// </summary>
    FragmentationRequired = 2,

    /// <summary>
    /// A layer reported a state the frame cannot carry; no frame is emitted.
    /// Reported when the active fragmentable layer has a non-power-of-two or
    /// negative alignment, when UDP over IPv6 has a pinned zero checksum
    /// (RFC 8200 §8.1), when a length field cannot represent the frame
    /// (IPv4 TotalLength, IPv6 PayloadLength, UDP Length &gt; 65535, a PDU-Transport
    /// Length field narrower than its payload), and when a <c>default(...)</c>
    /// <see cref="PduTransportLayer"/> or <see cref="PduTransportMultiLayer"/> that
    /// bypassed its factory is built.
    /// </summary>
    InvalidLayerState = 3,

    /// <summary>
    /// The cons-list depth exceeds the static stackalloc budget.  No
    /// frame is written; raising the budget requires a library change.
    /// </summary>
    StackTooDeep = 4,

    /// <summary>
    /// The <see cref="Session{TStack,TTrailer,TInterceptor}"/> that produced this
    /// sequence was disposed before the sequence finished.  No frame is written and
    /// the state of any session that re-rented the pooled internals is untouched.
    /// </summary>
    SessionDisposed = 5,
}
