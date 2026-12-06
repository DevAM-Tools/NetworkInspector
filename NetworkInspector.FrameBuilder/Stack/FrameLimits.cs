// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Hard limits shared by <see cref="FrameSequence{TStack,TTrailer,TInterceptor}"/>
/// and <see cref="StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/>.
/// </summary>
internal static class FrameLimits
{
    /// <summary>
    /// Maximum supported cons-list depth.  Stacks deeper than this surface
    /// <see cref="BuildStatus.StackTooDeep"/> instead of allocating.
    /// </summary>
    /// <remarks>
    /// TUNE: the build engine keeps the per-layer header offsets in a <c>stackalloc int[MaxSupportedDepth]</c> table,
    /// so
    /// 32 layers cost 128 bytes of stack per build.  Real frames, tunnels and extension-header chains included, stay
    /// far
    /// below 32 layers.  Not a limit: the depth comes from the caller's code that composes the stack, not from
    /// untrusted
    /// input, and a deeper stack fails with a status instead of writing anything.
    /// </remarks>
    internal const int MaxSupportedDepth = 32;
}
