// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Optional hook into a frame build: one call per written header on a single-frame build, and one call per emitted
/// frame or fragment after it is complete.
/// </summary>
/// <remarks>
/// <para>
/// When each method runs:
/// </para>
/// <list type="bullet">
///   <item>
///   Single-frame build (the frame fits the smallest MTU of the stack): <see cref="OnHeaderWritten{TLayer}"/> runs once
///   per layer during the write walk, outer layer first, then <see cref="OnFrameComplete"/> runs once on the finished
///   frame.
///   </item>
///   <item>
///   Fragmented build: <see cref="OnHeaderWritten{TLayer}"/> never runs, because the headers are written once into a
///   scratch buffer and copied into every fragment; <see cref="OnFrameComplete"/> runs once per emitted fragment.
///   </item>
///   <item>
///   A build that fails (any <see cref="BuildStatus"/> other than <see cref="BuildStatus.Success"/>) emits no frame
///   and calls no <see cref="OnFrameComplete"/> for it.  A single-frame build that fails in a post-fix phase has
///   already called <see cref="OnHeaderWritten{TLayer}"/> for every layer.
///   </item>
/// </list>
/// <para>
/// Implement as a <c>readonly struct</c> for zero-overhead specialisation:
/// when the type is an empty struct (such as <see cref="NoInterceptor"/>),
/// the JIT eliminates the call entirely.
/// </para>
/// <para>
/// <see cref="OnHeaderWritten{TLayer}"/> receives the typed layer value
/// directly so callers can pattern-match on <c>typeof(TLayer)</c> — that
/// comparison is a JIT-time constant inside the specialised code, so the
/// non-matching branches are dropped as dead code.
/// </para>
/// </remarks>
/// <seealso cref="NoInterceptor"/>
/// <seealso cref="DelegateInterceptor"/>
public interface IFrameInterceptor
{
    /// <summary>
    /// Called on a single-frame build immediately after a layer's header has been written, before any
    /// post-fix runs; never called on a fragmented build (see the type remarks).
    /// </summary>
    /// <remarks>
    /// Length, checksum and next-protocol fields that a post-fix or the next inner layer patches are not final
    /// yet when this runs; read final bytes in <see cref="OnFrameComplete"/>.
    /// </remarks>
    /// <typeparam name="TLayer">Concrete layer type whose header was written.</typeparam>
    /// <param name="layer">The layer value that wrote the header.</param>
    /// <param name="headerSlice">The header bytes in the destination buffer; exactly <c>layer.HeaderSize</c> bytes
    /// long.</param>
    void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
        where TLayer : struct, IProtocolLayer;

    /// <summary>
    /// Called once per emitted frame or fragment after all post-fixes and the trailer are written, before
    /// <c>MoveNext</c> returns it.
    /// </summary>
    /// <param name="frame">The complete frame in the destination buffer; changes to it reach the caller.</param>
    void OnFrameComplete(scoped Span<byte> frame);
}
