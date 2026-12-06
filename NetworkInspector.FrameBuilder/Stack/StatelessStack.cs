// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Stateless variant of <see cref="Stack{THead,TTail}"/>: every component is an
/// <see cref="IStatelessLayer"/>.  Carries <see cref="IStatelessStack"/> so the
/// stateless-only <c>CreatedStack&lt;TStack,…&gt;.Build(...)</c> overloads can constrain against it
/// at compile time.
/// </summary>
/// <typeparam name="THead">Most-recently-added stateless layer.</typeparam>
/// <typeparam name="TTail">Stateless cons-list of the outer layers added before
/// <typeparamref name="THead"/>.</typeparam>
public readonly struct StatelessStack<THead, TTail> : IStackNode, IStatelessStack, IFixPhaseParticipant
    where THead : struct, IStatelessLayer
    where TTail : struct, IStackNode, IStatelessStack
{
    #region Cons-list node

    /// <summary>The layer at this cons-list node (innermost of the layers added so far).</summary>
    internal readonly THead Head;

    /// <summary>The remainder of the cons-list (outer stateless layers).</summary>
    internal readonly TTail Tail;

    /// <summary>Creates a new stateless cons-list node.</summary>
    /// <param name="head">The stateless layer added innermost.</param>
    /// <param name="tail">The stateless cons-list of the outer layers.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal StatelessStack(in THead head, in TTail tail)
    {
        Head = head;
        Tail = tail;
    }

    #endregion

    #region Stack shape

    /// <inheritdoc />
    public int Depth
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Tail.Depth + 1;
    }

    /// <inheritdoc />
    /// <exception cref="OverflowException">
    /// The header sizes of the layers sum beyond <see cref="int.MaxValue"/>.
    /// </exception>
    /// <remarks>
    /// The sum is <c>checked</c> for the reason in <see cref="StackHelpers.CombineTotalHeaderSize"/>.
    /// </remarks>
    public int TotalHeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => StackHelpers.CombineTotalHeaderSize(in Head, Tail.TotalHeaderSize);
    }

    /// <inheritdoc />
    public int MaxFrameLength
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => StackHelpers.CombineMaxFrameLength(in Head, Tail.MaxFrameLength);
    }

    /// <inheritdoc />
    public bool HasFragmentable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => StackHelpers.CombineHasFragmentable(in Head, Tail.HasFragmentable);
    }

    #endregion

    #region Write walk and post-fix

    /// <summary>Returns the phases in which <c>Head</c> or an outer layer acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>The union of the declared phases; every phase when a layer declares none.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    FixPhaseMask IFixPhaseParticipant.FixPhases() => StackHelpers.CombineFixPhases(in Head, StackHelpers.FixPhasesOf(
        in Tail));

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WriteHeaders<TInterceptor>(
        scoped Span<byte> dst,
        int offset,
        scoped Span<int> offsets,
        scoped ref TInterceptor interceptor)
        where TInterceptor : struct, IFrameInterceptor
    {
        // Walk the tail first so the OUTER layers are written before this one.
        int afterTail = Tail.WriteHeaders(dst, offset, offsets, ref interceptor);

        // This node's header sits at afterTail.  Tail.Depth gives our outer→inner index.
        int headOffset = afterTail;
        offsets[Tail.Depth] = headOffset;
        Span<byte> headerSlice = dst.Slice(headOffset, Head.HeaderSize);
        Head.WriteHeader(headerSlice);

        // Per-layer interceptor hook.  For TInterceptor == NoInterceptor the
        // JIT erases the whole call.  For typed interceptors the layer value
        // is passed by-reference so 'typeof(TLayer) == typeof(SomeLayer)'
        // becomes a JIT-time constant inside the specialised code.
        interceptor.OnHeaderWritten(in Head, headerSlice);

        // Patch the immediately-outer layer's next-protocol field with Head's value in
        // that layer's namespace (EtherType or IP protocol).  The probes fold to
        // constants per concrete THead and outer type and never box; see the
        // StackHelpers remarks for the required shape.
        StackHelpers.PatchNodeNextProtocol(in Tail, in Head, dst, offsets, Tail.Depth);

        return headOffset + Head.HeaderSize;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, scoped Span<int> offsets, int frameLength,
        scoped ref PostFixContext ctx)
    {
        // Walk outer→inner: tail first (outer), then this Head.
        Tail.ApplyPostFix(phase, frame, offsets, frameLength, ref ctx);
        StackHelpers.ApplyNodePostFix(in Head, phase, frame, offsets, Tail.Depth, frameLength, ref ctx);
    }

    #endregion

    #region Stack creation

    /// <summary>
    /// Finalises this stateless cons-list as a
    /// <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/> without trailer
    /// or interceptor.
    /// </summary>
    /// <returns>A created stack that reads its layout once and builds frames from these layer values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CreatedStack<StatelessStack<THead, TTail>, NoTrailer, NoInterceptor> CreateWithFixedValues()
        => new(in this, default, default);

    /// <summary>
    /// Finalises this stateless cons-list with an explicit interceptor instance and no trailer.
    /// </summary>
    /// <typeparam name="TInterceptor">Interceptor type copied into every build.</typeparam>
    /// <param name="interceptor">Interceptor that every build of the created stack calls.</param>
    /// <returns>A created stack that reads its layout once and builds frames from these layer values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CreatedStack<StatelessStack<THead, TTail>, NoTrailer, TInterceptor> CreateWithFixedValues<TInterceptor>(
        in TInterceptor interceptor)
        where TInterceptor : struct, IFrameInterceptor
        => new(in this, default, in interceptor);

    #endregion

    #region Next-protocol patch and session walk

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchHeadAsOuterFromInner<TChild>(scoped Span<byte> frame, int myHeadOffset, in TChild child)
        where TChild : struct
        => StackHelpers.PatchNextProtocol(in Head, in child, frame, myHeadOffset);

    /// <inheritdoc />
    /// <remarks>
    /// Stateless cons-list participating in a session walk: ignores
    /// <paramref name="state"/> and forwards to the optimal stateless overload
    /// so the JIT can erase the per-node 'is IStatefulLayer' branch entirely.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WriteHeaders<TInterceptor>(
        scoped Span<byte> dst,
        int offset,
        scoped Span<int> offsets,
        scoped ref TInterceptor interceptor,
        scoped ref SessionState state)
        where TInterceptor : struct, IFrameInterceptor
        => WriteHeaders(dst, offset, offsets, ref interceptor);

    /// <inheritdoc />
    /// <remarks>No-op: a fully-stateless cons-list has no per-layer state.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void InitializeStatefulState(ref SessionState state)
    {
    }

    #endregion

    #region Fragmentation

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetFragmentableInfo(
        scoped ReadOnlySpan<int> offsets,
        out int headerOffset, out int headerEndOffset,
        out bool canFragment, out FragmentationKind kind, out int alignment,
        out int depth, out int laterHeaderEndOffset)
    {
        // Walk outer→inner so the innermost fragmentable wins.
        bool found = Tail.TryGetFragmentableInfo(
            offsets, out headerOffset, out headerEndOffset, out canFragment, out kind, out alignment,
            out depth, out laterHeaderEndOffset);
        return StackHelpers.FindNodeFragmentable(
            in Head, offsets, Tail.Depth, found, ref headerOffset, ref headerEndOffset, ref canFragment, ref kind,
            ref alignment, ref depth, ref laterHeaderEndOffset);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PatchFragmentable(
        scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets,
        int frameDataLength, int fragmentPayloadOffset,
        bool moreFragments, int targetDepth)
    {
        Tail.PatchFragmentable(frame, offsets, frameDataLength, fragmentPayloadOffset, moreFragments, targetDepth);
        StackHelpers.PatchNodeFragmentHeader(
            in Head, frame, offsets, Tail.Depth, frameDataLength, fragmentPayloadOffset, moreFragments, targetDepth);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Stateless layers write the same bytes every time; the rewrite keeps the walk uniform
    /// for a session stack whose stateful layers sit inside this stateless carrier.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteOuterHeaders(
        scoped Span<byte> frame, scoped ReadOnlySpan<int> offsets,
        scoped ref SessionState state, int targetDepth)
    {
        Tail.WriteOuterHeaders(frame, offsets, ref state, targetDepth);
        int myIndex = Tail.Depth;
        if (myIndex >= targetDepth)
        {
            return;
        }

        Head.WriteHeader(frame.Slice(offsets[myIndex], Head.HeaderSize));
        StackHelpers.PatchNodeNextProtocol(in Tail, in Head, frame, offsets, myIndex);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFixUpTo(
        FixPhase phase, scoped Span<byte> frame, scoped Span<int> offsets,
        int frameLength, scoped ref PostFixContext ctx, int maxHeaderEndOffset)
    {
        Tail.ApplyPostFixUpTo(phase, frame, offsets, frameLength, ref ctx, maxHeaderEndOffset);
        StackHelpers.ApplyNodePostFixUpTo(in Head, phase, frame, offsets, Tail.Depth, frameLength, ref ctx,
            maxHeaderEndOffset);
    }

    #endregion
}
