// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Declares the <see cref="FixPhase"/> values in which a library layer, or a cons-list node, acts in
/// <see cref="IProtocolLayer.ApplyPostFix"/>.  The build engine skips a post-fix walk in which no layer of
/// the stack acts.
/// </summary>
/// <remarks>
/// <para>
/// Contract: the set holds every phase in which <see cref="IProtocolLayer.ApplyPostFix"/> may write a frame
/// byte or a <see cref="PostFixContext"/> member (including <see cref="PostFixContext.Status"/>) for any
/// instance of the type.  A phase outside the set must be a no-op for every instance, so the set is
/// constant per type and the engine may read it once per stack.  An extra phase is harmless (the walk runs
/// and the layer no-ops); a missing phase drops that layer's work from the frame.
/// </para>
/// <para>
/// Internal by design: a layer defined outside this library cannot implement it and is therefore treated as
/// acting in every phase (<see cref="FixPhaseMask.All"/>, see <see cref="StackHelpers.FixPhasesOf"/>), so its
/// <see cref="IProtocolLayer.ApplyPostFix"/> keeps being called in every phase.  Library layers implement it
/// explicitly next to their <see cref="IProtocolLayer.ApplyPostFix"/>; each such declaration carries a
/// <c>Sync:</c> note to that method.
/// </para>
/// </remarks>
/// <seealso cref="FixPhaseMask"/>
internal interface IFixPhaseParticipant
{
    /// <summary>Returns the phases in which the layer or node acts; constant per type.</summary>
    /// <returns>The declared phases; <see cref="FixPhaseMask.None"/> for a layer without post-fix work.</returns>
    /// <remarks>
    /// A method, not a property: implementations are explicit (the interface is internal), and the repository
    /// style check names explicit property implementations as private properties.
    /// </remarks>
    FixPhaseMask FixPhases();
}
