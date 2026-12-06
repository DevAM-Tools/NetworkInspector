// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Validated, ready-to-use frame stack containing at least one
/// <see cref="IStatefulLayer"/>.  Produced by
/// <see cref="StatefulFrameStack.CreateForSession{TStack}(in TStack)"/>
/// and the related entry points; can only be driven through a
/// <see cref="Session{TStack,TTrailer,TInterceptor}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Unlike <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/> this type
/// does <em>not</em> expose a <c>Build(...)</c> method — frames produced from a
/// stateful stack must update per-frame state, which is the
/// <see cref="Session{TStack,TTrailer,TInterceptor}"/>'s responsibility.  Trying to
/// emit a stateful stack outside a session is therefore a compile-time error.
/// </para>
/// </remarks>
/// <typeparam name="TStack">Concrete (mixed stateful/stateless) cons-list shape.</typeparam>
/// <typeparam name="TTrailer">Trailer type (use <see cref="NoTrailer"/> for none).</typeparam>
/// <typeparam name="TInterceptor">Interceptor type (use <see cref="NoInterceptor"/> for none).</typeparam>
public readonly struct StatefulCreatedStack<TStack, TTrailer, TInterceptor>
    where TStack : struct, IStackNode
    where TTrailer : struct, ITrailerLayer
    where TInterceptor : struct, IFrameInterceptor
{
    /// <summary>The fully configured layer values every opened session starts from.</summary>
    private readonly TStack _Values;

    /// <summary>Trailer written after the payload; <see cref="NoTrailer"/> writes nothing.</summary>
    private readonly TTrailer _Trailer;

    /// <summary>Interceptor copied into every opened session.</summary>
    private readonly TInterceptor _Interceptor;

    /// <summary>
    /// Layout of <see cref="_Values"/> read once at creation; <c>default</c> (not precomputed) for a
    /// <c>default</c> stateful created stack or a header sum that overflowed.
    /// </summary>
    /// <remarks>
    /// Perf: a session never changes its layer values, so every packet of every session opened from this stack
    /// reuses the layout (<see cref="StackLayoutDescriptor"/>) instead of walking the cons-list per frame, and the
    /// engine skips each post-fix walk in which no layer acts.  Cost: 16 bytes per created stack value.
    /// </remarks>
    private readonly StackLayoutDescriptor _Layout;

    /// <summary>Sum of every layer's header size in bytes (no trailer).</summary>
    public int HeaderSize => _Values.TotalHeaderSize;

    /// <summary>Trailer length in bytes (0 for <see cref="NoTrailer"/>).</summary>
    public int TrailerSize => _Trailer.TrailerSize;

    /// <summary>Number of layers in the stack.</summary>
    public int Depth => _Values.Depth;

    /// <summary>
    /// Smallest MTU asserted along the cons-list, in bytes, trailer included; <see cref="int.MaxValue"/>
    /// when no layer asserts an MTU.
    /// </summary>
    /// <remarks>
    /// Never allocate a buffer of this size directly: it is <see cref="int.MaxValue"/> for a stack without an MTU.
    /// Size a fragment buffer with it only when it is finite; size a single-frame buffer as
    /// <see cref="HeaderSize"/> + payload length + <see cref="TrailerSize"/>.
    /// </remarks>
    public int MaxFrameSize => _Values.MaxFrameLength;

    /// <summary>Creates the stack and reads its layout once.  Internal — produced by
    /// <see cref="StatefulFrameStack"/>.</summary>
    /// <param name="values">Fully configured layer values.</param>
    /// <param name="trailer">Trailer.</param>
    /// <param name="interceptor">Interceptor.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal StatefulCreatedStack(in TStack values, in TTrailer trailer, in TInterceptor interceptor)
    {
        _Values = values;
        _Trailer = trailer;
        _Interceptor = interceptor;
        _Layout = StackLayoutDescriptor.TryPrecompute(in values);
    }

    /// <summary>
    /// Opens a new <see cref="Session{TStack,TTrailer,TInterceptor}"/> over this stack.
    /// The session owns the per-stack <see cref="SessionState"/>; dispose the
    /// session when it is no longer needed (returns it to the internal pool).
    /// </summary>
    /// <returns>A new session; dispose it to return its pooled state.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Session<TStack, TTrailer, TInterceptor> OpenSession()
        => Session<TStack, TTrailer, TInterceptor>.Open(in _Values, in _Trailer, in _Interceptor, in _Layout);
}

