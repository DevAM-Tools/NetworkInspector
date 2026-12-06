// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Set of <see cref="FixPhase"/> values: the phases a layer acts in, or the phases at least one layer of a
/// stack acts in.  The build engine runs a post-fix walk only for a phase in the set of its stack
/// (<see cref="StackLayoutDescriptor.Runs"/>).
/// </summary>
/// <remarks>
/// Each <see cref="FixPhase"/> value <c>p</c> owns the bit <c>1 &lt;&lt; p</c>, so a phase converts to its bit
/// without a table.  Sync: <see cref="FixPhase"/> (one member per bit, at the shift of the phase value).
/// </remarks>
/// <seealso cref="IFixPhaseParticipant"/>
[Flags]
internal enum FixPhaseMask : byte
{
    /// <summary>No phase: the layer or stack has no post-fix work.</summary>
    None = 0,

    /// <summary><see cref="FixPhase.Length"/>.</summary>
    Length = 1 << (int)FixPhase.Length,

    /// <summary><see cref="FixPhase.PublishPseudoHeader"/>.</summary>
    PublishPseudoHeader = 1 << (int)FixPhase.PublishPseudoHeader,

    /// <summary><see cref="FixPhase.InnerChecksum"/>.</summary>
    InnerChecksum = 1 << (int)FixPhase.InnerChecksum,

    /// <summary><see cref="FixPhase.OuterChecksum"/>.</summary>
    OuterChecksum = 1 << (int)FixPhase.OuterChecksum,

    /// <summary><see cref="FixPhase.Trailer"/>.</summary>
    Trailer = 1 << (int)FixPhase.Trailer,

    /// <summary>
    /// Every phase: the conservative set of a layer that does not declare its phases (a layer defined
    /// outside this library), so such a layer is called in every phase.
    /// </summary>
    All = Length | PublishPseudoHeader | InnerChecksum | OuterChecksum | Trailer,
}
