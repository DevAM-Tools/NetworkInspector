// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// A validated, ready-to-use frame stack.  Produced by
/// <see cref="FrameStack.CreateWithFixedValues{TStack}(in TStack)"/> and
/// related entry points; carries the cons-list of fully-configured layers
/// plus an optional interceptor.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Build(System.ReadOnlySpan{byte})"/> is only available when the cons-list is fully stateless
/// (the <c>where TStack : struct, IStatelessStack</c> constraint at the call
/// site makes the method invisible for stacks that contain stateful layers —
/// those must go through a <see cref="StatefulCreatedStack{TStack,TTrailer,TInterceptor}"/>
/// and a <see cref="Session{TStack,TTrailer,TInterceptor}"/>).
/// </para>
/// </remarks>
/// <typeparam name="TStack">Concrete cons-list shape.</typeparam>
/// <typeparam name="TTrailer">
/// Trailer type (use <see cref="NoTrailer"/> for none, <see cref="EthernetFcs"/>
/// for an Ethernet FCS, …).
/// </typeparam>
/// <typeparam name="TInterceptor">Interceptor type (use <see cref="NoInterceptor"/> for none).</typeparam>
public readonly struct CreatedStack<TStack, TTrailer, TInterceptor>
    where TStack : struct, IStackNode, IStatelessStack
    where TTrailer : struct, ITrailerLayer
    where TInterceptor : struct, IFrameInterceptor
{
    #region Configuration and state

    /// <summary>The fully configured layer values.</summary>
    private readonly TStack _Values;

    /// <summary>Trailer written after the payload; <see cref="NoTrailer"/> writes nothing.</summary>
    private readonly TTrailer _Trailer;

    /// <summary>Interceptor copied into every build.</summary>
    private readonly TInterceptor _Interceptor;

    /// <summary>
    /// Layout of <see cref="_Values"/> read once at creation; <c>default</c> (not precomputed) for a
    /// <c>default</c> created stack or a header sum that overflowed.
    /// </summary>
    /// <remarks>
    /// Perf: header sum, MTU, depth, fragmentability and the active post-fix phases are invariant for the stored
    /// values (<see cref="StackLayoutDescriptor"/>), so every <see cref="Build(System.ReadOnlySpan{byte})"/> reuses
    /// them instead of walking the cons-list per frame, and the engine skips each post-fix walk in which no layer
    /// acts.  Cost: 16 bytes per created stack value.
    /// </remarks>
    private readonly StackLayoutDescriptor _Layout;

    #endregion

    #region Frame geometry

    /// <summary>Sum of every layer's header size in bytes (no trailer).</summary>
    public int HeaderSize => _Values.TotalHeaderSize;

    /// <summary>Trailer length in bytes (0 for <see cref="NoTrailer"/>).</summary>
    public int TrailerSize => _Trailer.TrailerSize;

    /// <summary>Number of layers in the stack.</summary>
    public int Depth => _Values.Depth;

    /// <summary>
    /// Smallest MTU asserted along the cons-list, in bytes, trailer included; <see cref="int.MaxValue"/>
    /// when no layer asserts an MTU.  A frame that would exceed it is split into fragments when the stack holds a
    /// fragmentable layer that allows it, and fails with <see cref="BuildStatus.FragmentationRequired"/> otherwise.
    /// </summary>
    /// <remarks>
    /// Never allocate a buffer of this size directly: it is <see cref="int.MaxValue"/> for a stack without an MTU.
    /// Size a fragment buffer with it only when it is finite; size a single-frame buffer as
    /// <see cref="HeaderSize"/> + payload length + <see cref="TrailerSize"/>.
    /// </remarks>
    public int MaxFrameSize => _Values.MaxFrameLength;

    #endregion

    #region Construction and builds

    /// <summary>Creates a created stack and reads its layout once.  Internal — produced by
    /// <see cref="FrameStack"/>.</summary>
    /// <param name="values">Fully configured layer values.</param>
    /// <param name="trailer">Trailer.</param>
    /// <param name="interceptor">Interceptor.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal CreatedStack(in TStack values, in TTrailer trailer, in TInterceptor interceptor)
    {
        _Values = values;
        _Trailer = trailer;
        _Interceptor = interceptor;
        _Layout = StackLayoutDescriptor.TryPrecompute(in values);
    }

    /// <summary>
    /// Starts a build for the given <paramref name="payload"/>.  Returns an
    /// iterator that yields one frame per <see cref="FrameSequence{TStack,TTrailer,TInterceptor}.MoveNext"/>
    /// call.
    /// </summary>
    /// <param name="payload">Bytes after the innermost header; read during <c>MoveNext</c>, not copied here.</param>
    /// <returns>A single-use frame sequence; dispose it (<c>using</c>).</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public FrameSequence<TStack, TTrailer, TInterceptor> Build(ReadOnlySpan<byte> payload)
        => new(_Values, _Trailer, _Interceptor, _Layout, payload);

    /// <summary>
    /// Starts a build with caller-supplied layer values overriding the stored ones.
    /// Use it to keep one <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/>
    /// (and its JIT-specialised walks) while varying addresses or ports per frame
    /// without composing a new stack.
    /// </summary>
    /// <remarks>
    /// The values may carry other header sizes or MTUs than the stored ones, so the layout precomputed at
    /// creation does not apply: the build reads it from <paramref name="values"/> on its first frame.
    /// </remarks>
    /// <param name="values">Layer values of this build, of the same stack shape.</param>
    /// <param name="payload">Bytes after the innermost header; read during <c>MoveNext</c>, not copied here.</param>
    /// <returns>A single-use frame sequence; dispose it (<c>using</c>).</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public FrameSequence<TStack, TTrailer, TInterceptor> Build(in TStack values, ReadOnlySpan<byte> payload)
        => new(values, _Trailer, _Interceptor, default, payload);

    #endregion
}
