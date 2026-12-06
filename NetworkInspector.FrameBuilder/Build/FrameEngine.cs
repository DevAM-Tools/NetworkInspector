// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// The one build state machine behind <see cref="FrameSequence{TStack,TTrailer,TInterceptor}"/>
/// and <see cref="StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/>.  The only
/// difference between the two is <typeparamref name="TState"/>: how the write walk
/// reaches per-flow state.
/// </summary>
/// <remarks>
/// <para>
/// Single frame: when the unfragmented frame fits the smallest MTU along the
/// cons-list, the whole frame is written into the caller's buffer and the post-fix
/// phases run on it in <see cref="FixPhase"/> order, each one only when a layer of the
/// stack acts in it (<see cref="StackLayoutDescriptor.ActivePhases"/>).
/// </para>
/// <para>
/// Fragmentation ("build once, slice many"): the unfragmented frame is written once
/// into a per-thread scratch buffer, so stateful counters advance once per logical
/// packet.  Only the innermost fragmentable layer gets fragment fields; outer layers
/// keep their cached headers.  For <see cref="FragmentationKind.NetworkLayer"/> the
/// inner checksum is computed once over the whole datagram and travels in fragment 0,
/// and a fragment after the first may carry a shorter fragmentable header
/// (<see cref="IFragmentable.GetFragmentHeaderSize"/>).  For
/// <see cref="FragmentationKind.ApplicationSegmentation"/> every segment is a complete
/// datagram with its own length, pseudo-header and inner checksum, and the headers
/// outer to the segmenter are written again per segment after the first, so stateful
/// outer layers count every segment (one IPv4 Identification each).
/// </para>
/// <para>
/// Failure contract: <see cref="MoveNext"/> does not throw for a runtime situation.  A failure sets
/// <see cref="Status"/>, ends the sequence and reports zero bytes.  When it happens
/// before the first frame of the packet reached the caller, the session counters are
/// restored, so a failed packet does not consume an IP Identification, a TCP
/// sequence range or a SOME/IP session id.  Two exceptions are caller bugs: a custom
/// layer whose <see cref="IProtocolLayer.HeaderSize"/> values sum beyond
/// <see cref="int.MaxValue"/> throws <see cref="OverflowException"/>, and a by-value copy
/// of a fragmenting sequence whose pooled scratch lease another copy already ended throws
/// <see cref="InvalidOperationException"/> instead of emitting bytes from a buffer a later
/// build may hold (<see cref="FrameSequenceScratch"/>).
/// </para>
/// <para>Thread safety: single-use and not thread-safe.</para>
/// </remarks>
/// <typeparam name="TStack">Concrete cons-list type.</typeparam>
/// <typeparam name="TTrailer">Trailer type.</typeparam>
/// <typeparam name="TInterceptor">Interceptor type.</typeparam>
/// <typeparam name="TState">Per-flow state access (<see cref="NoSessionState"/> or
/// <see cref="SessionSequenceState"/>).</typeparam>
internal ref struct FrameEngine<TStack, TTrailer, TInterceptor, TState>
    where TStack : struct, IStackNode
    where TTrailer : struct, ITrailerLayer
    where TInterceptor : struct, IFrameInterceptor
    where TState : struct, ISequenceState, allows ref struct
{
    #region Build state

    /// <summary>The fully-populated cons-list whose layers describe the frame.</summary>
    private readonly TStack _Values;

    /// <summary>
    /// Layout of <see cref="_Values"/>: precomputed by the created stack, or read from the values on the first
    /// <see cref="MoveNext"/> when it arrives <c>default</c> (<see cref="StackLayoutDescriptor.IsPrecomputed"/>).
    /// </summary>
    /// <remarks>
    /// Perf: the build reads header sum, MTU, depth and fragmentability from here instead of walking the
    /// cons-list, and skips every post-fix walk whose phase is not in
    /// <see cref="StackLayoutDescriptor.ActivePhases"/>.  A skipped walk would only call layers that no-op it, so
    /// the frame bytes and the status stay the same.
    /// </remarks>
    private StackLayoutDescriptor _Layout;

    /// <summary>Optional trailer; <see cref="NoTrailer"/> writes nothing.</summary>
    private readonly TTrailer _Trailer;

    /// <summary>Optional interceptor; <see cref="NoInterceptor"/> is a no-op.</summary>
    private TInterceptor _Interceptor;

    /// <summary>Per-flow state access.</summary>
    private TState _SessionState;

    /// <summary>Frame payload (after every layer's header).</summary>
    private readonly ReadOnlySpan<byte> _Payload;

    /// <summary>State machine for <see cref="MoveNext"/>.</summary>
    private EnginePhase _Phase;

    // --- Multi-fragment state (only meaningful while _Phase == EnginePhase.Fragmenting) ---

    /// <summary>Scratch buffer holding the unfragmented frame.</summary>
    private byte[]? _Scratch;

    /// <summary>Offsets array reused across all fragments.</summary>
    private int[]? _ScratchOffsets;

    /// <summary>Bytes from offset 0 through the end of the fragmentable layer header (cached headers).</summary>
    private int _HeaderEndOffset;

    /// <summary>
    /// Header end of the fragmentable layer in every fragment after the first; at most
    /// <see cref="_HeaderEndOffset"/>.  Smaller when the layer drops header parts from later
    /// fragments (<see cref="IFragmentable.GetFragmentHeaderSize"/>).
    /// </summary>
    private int _LaterHeaderEndOffset;

    /// <summary>
    /// Outer→inner index of the fragmentable layer; the only layer whose fragment fields are patched.
    /// </summary>
    private int _TargetDepth;

    /// <summary>Length of the inner-of-fragmentable payload pool inside the scratch.</summary>
    private int _InnerPayloadLength;

    /// <summary>Maximum bytes of inner payload per fragment (multiple of the layer alignment).</summary>
    private int _MaxFragmentInnerPayload;

    /// <summary>Bytes of inner payload already emitted into previous fragments.</summary>
    private int _FragmentCursor;

    /// <summary>Cons-list depth at build time.</summary>
    private int _Depth;

    /// <summary>Trailer size at build time.</summary>
    private int _TrailerSize;

    /// <summary>
    /// <c>true</c> while this engine holds the pooled per-thread scratch reservation;
    /// <see cref="_Finish"/> releases it exactly once.
    /// </summary>
    private bool _OwnsScratch;

    /// <summary>
    /// Lease token of the pooled reservation while <see cref="_OwnsScratch"/> is <c>true</c>.
    /// A by-value copy of the sequence carries the same token; once either copy ends the
    /// lease, the token no longer matches and the other copy neither emits from nor
    /// releases a pair that a later build may hold.
    /// </summary>
    private uint _ScratchLeaseToken;

    /// <summary>Active fragmentation kind reported by the innermost fragmentable layer.</summary>
    private FragmentationKind _FragKind;

    #endregion

    #region Lifecycle

    /// <summary>Creates an engine that has not emitted anything yet.</summary>
    /// <param name="values">Cons-list values of this build.</param>
    /// <param name="trailer">Trailer.</param>
    /// <param name="interceptor">Interceptor.</param>
    /// <param name="sessionState">Per-flow state access.</param>
    /// <param name="layout">Layout of <paramref name="values"/>, or <c>default</c> to read it on the first
    /// frame.</param>
    /// <param name="payload">Frame payload.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FrameEngine(
        TStack values, TTrailer trailer, TInterceptor interceptor, TState sessionState, StackLayoutDescriptor layout,
        ReadOnlySpan<byte> payload)
    {
        _Values = values;
        _Layout = layout;
        _Trailer = trailer;
        _Interceptor = interceptor;
        _SessionState = sessionState;
        _Payload = payload;
        _Phase = EnginePhase.NotStarted;
        _Scratch = null;
        _ScratchOffsets = null;
        _HeaderEndOffset = 0;
        _LaterHeaderEndOffset = 0;
        _TargetDepth = 0;
        _InnerPayloadLength = 0;
        _MaxFragmentInnerPayload = 0;
        _FragmentCursor = 0;
        _Depth = 0;
        _TrailerSize = 0;
        _OwnsScratch = false;
        _ScratchLeaseToken = 0;
        _FragKind = FragmentationKind.NetworkLayer;
        Status = BuildStatus.Success;
    }

    /// <summary>Outcome of the build; <see cref="BuildStatus.Success"/> until a failure occurs.</summary>
    internal BuildStatus Status
    {
        readonly get; private set;
    }

    /// <summary>
    /// Ends the sequence and releases the pooled per-thread scratch reservation when
    /// the caller stops before the last fragment.  Idempotent.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Dispose() => _Finish();

    #endregion

    #region Frame dispatch

    /// <summary>Writes the next frame; see the wrapper types for the public contract.</summary>
    /// <param name="dst">Caller buffer that receives the frame or fragment.</param>
    /// <param name="bytesWritten">Frame length when the method returns <c>true</c>; 0 otherwise.</param>
    /// <returns><c>true</c> when a frame was written; <c>false</c> when the sequence ended or failed (see
    /// <see cref="Status"/>).</returns>
    /// <exception cref="OverflowException">
    /// The layout is read on this call and the <see cref="IProtocolLayer.HeaderSize"/> values of custom layers sum
    /// beyond <see cref="int.MaxValue"/> (broken layer contract).
    /// </exception>
    /// <exception cref="InvalidOperationException">This engine is a stale by-value copy whose scratch lease another
    /// copy ended.</exception>
    internal bool MoveNext(Span<byte> dst, out int bytesWritten)
    {
        bytesWritten = 0;

        if (_Phase == EnginePhase.Done)
        {
            return false;
        }

        // A by-value copy of this sequence ended the pooled lease: the scratch this copy
        // still references may now hold another build's frame, so emitting from it would
        // hand out foreign bytes.  Caller bug (copied ref struct), hence an exception.
        if (_OwnsScratch && !FrameSequenceScratch.IsLeaseCurrent(_ScratchLeaseToken))
        {
            _OwnsScratch = false;
            _Phase = EnginePhase.Done;
            _ThrowStaleCopy();
        }

        // The owning session was disposed (and maybe re-rented) after this sequence
        // was created: its state now belongs to another flow and must not be touched.
        if (!_SessionState.IsSessionLive)
        {
            return _Fail(BuildStatus.SessionDisposed, rollback: false);
        }

        return _Phase == EnginePhase.Fragmenting
            ? _EmitNextFragment(dst, out bytesWritten)
            : _EmitFirst(dst, out bytesWritten);
    }

    /// <summary>
    /// First-call dispatcher: validates depth, computes the unfragmented frame size and
    /// picks the single-frame or the multi-fragment path.
    /// </summary>
    /// <param name="dst">Caller buffer that receives the frame or fragment 0.</param>
    /// <param name="bytesWritten">Frame length when the method returns <c>true</c>; 0 otherwise.</param>
    /// <returns><c>true</c> when a frame was written; <c>false</c> on failure (see <see cref="Status"/>).</returns>
    private bool _EmitFirst(Span<byte> dst, out int bytesWritten)
    {
        bytesWritten = 0;

        // A layout that was not precomputed (default created stack, per-build value override, header sum that
        // overflowed at creation) is read from the values now.  The depth check runs first so a too-deep stack
        // reports StackTooDeep before the header sum is read; an overflowing sum throws here, where MoveNext
        // documents it.
        if (!_Layout.IsPrecomputed)
        {
            if (_Values.Depth > FrameLimits.MaxSupportedDepth)
            {
                return _Fail(BuildStatus.StackTooDeep, rollback: false);
            }

            _Layout = StackLayoutDescriptor.Compute(in _Values);
        }

        int depth = _Layout.Depth;
        if (depth > FrameLimits.MaxSupportedDepth)
        {
            return _Fail(BuildStatus.StackTooDeep, rollback: false);
        }

        // Security: the frame length is summed in 64 bits.  Each term fits an int (the header
        // sum is checked in the cons-list, the payload is a span), but their sum can pass
        // int.MaxValue for a payload near 2 GiB; in 32 bits it would wrap negative, pass the
        // MTU and buffer checks and send the write walk out of bounds (CWE-190).  A frame no
        // byte array can hold fails before anything is written, rented or counted: neither
        // the caller's buffer nor the fragmentation scratch could take it.
        int totalHdr = _Layout.TotalHeaderSize;
        int trailerSize = _Trailer.TrailerSize;
        long totalLong = (long)totalHdr + _Payload.Length + trailerSize;
        if (totalLong > Array.MaxLength)
        {
            return _Fail(BuildStatus.BufferTooSmall, rollback: false);
        }

        int total = checked((int)totalLong);
        int maxFrameLen = _Layout.MaxFrameLength;

        if (total <= maxFrameLen)
        {
            return _EmitSingleFrame(dst, depth, totalHdr, trailerSize, total, out bytesWritten);
        }

        if (!_Layout.HasFragmentable)
        {
            return _Fail(BuildStatus.FragmentationRequired, rollback: false);
        }

        return _BeginFragmenting(depth, totalHdr, trailerSize, total, maxFrameLen, dst, out bytesWritten);
    }

    #endregion

    #region Single frame

    /// <summary>Builds the entire frame in <paramref name="dst"/> in the non-fragmenting case.</summary>
    private bool _EmitSingleFrame(Span<byte> dst, int depth, int totalHdr, int trailerSize, int total,
        out int bytesWritten)
    {
        bytesWritten = 0;

        // Reject before the write walk: nothing is written and no counter moves.
        if (dst.Length < total)
        {
            return _Fail(BuildStatus.BufferTooSmall, rollback: false);
        }

        // Write walk.  Stateful layers advance their counters here; every failure
        // below rolls them back because no byte reaches the caller.
        Span<int> offsets = stackalloc int[FrameLimits.MaxSupportedDepth];
        offsets = offsets[..depth];
        _SessionState.BeginPacket(_Payload.Length);
        _SessionState.WriteHeaders(in _Values, dst, offsets, ref _Interceptor);
        _Payload.CopyTo(dst.Slice(totalHdr, _Payload.Length));

        int dataLength = totalHdr + _Payload.Length;
        Span<byte> psSrc = stackalloc byte[16];
        Span<byte> psDst = stackalloc byte[16];
        scoped PostFixContext ctx = default;
        FragmentGeometryHelper.InitContext(ref ctx, psSrc, psDst, offsets, depth, dataLength);

        // Post-fix phases.  Layers report conformance violations (a length field that
        // cannot represent the frame, UDP over IPv6 with a pinned zero checksum, a transport
        // without a matching pseudo-header) through ctx.Status instead of throwing.  Every
        // phase may set it, so the status is checked after each one; a later phase must not
        // run on the bytes of a failed one.  Perf: the span of phases is static data, no allocation;
        // a phase in which no layer acts is skipped (a raw Ethernet frame runs none, Ethernet/IPv4/UDP
        // runs four of five), the others keep their order.
        ReadOnlySpan<FixPhase> phases =
        [
            FixPhase.Length,
            FixPhase.PublishPseudoHeader,
            FixPhase.InnerChecksum,
            FixPhase.OuterChecksum,
            FixPhase.Trailer,
        ];
        foreach (FixPhase phase in phases)
        {
            if (!_Layout.Runs(phase))
            {
                continue;
            }

            _Values.ApplyPostFix(phase, dst, offsets, dataLength, ref ctx);
            if (ctx.Status != BuildStatus.Success)
            {
                return _Fail(ctx.Status, rollback: true);
            }
        }

        // Commit.
        if (trailerSize > 0)
        {
            _Trailer.WriteTrailer(dst[..total], dataLength);
        }

        _Interceptor.OnFrameComplete(dst[..total]);
        bytesWritten = total;
        _Finish();
        return true;
    }

    #endregion

    #region Fragmentation

    /// <summary>
    /// Builds the unfragmented frame into the per-thread scratch buffer (so the session
    /// counters advance once for the whole logical packet), validates the located
    /// <see cref="IFragmentable"/> layer, computes the slice geometry and emits fragment 0.
    /// </summary>
    private bool _BeginFragmenting(int depth, int totalHdr, int trailerSize, int total, int maxFrameLen, Span<byte> dst,
        out int bytesWritten)
    {
        bytesWritten = 0;

        // Decide whether the frame may fragment at all before renting or writing scratch:
        // a refused frame (IPv4 DontFragment) then costs no scratch growth of the frame's
        // size, no write walk and no counter movement.  The answer depends only on the
        // layer values, not on header offsets, so zero offsets suffice for this probe.
        Span<int> probeOffsets = stackalloc int[FrameLimits.MaxSupportedDepth];
        if (!_Values.TryGetFragmentableInfo(
            probeOffsets[..depth], out _, out _, out bool mayFragment, out _, out _, out _, out _))
        {
            // HasFragmentable was true but no IFragmentable was found: a structural
            // inconsistency of the cons-list implementation.
            return _Fail(BuildStatus.InvalidLayerState, rollback: false);
        }

        if (!mayFragment)
        {
            return _Fail(BuildStatus.FragmentationRequired, rollback: false);
        }

        // Reserve the per-thread scratch.  A reentrant build (from an interceptor
        // callback) gets a private non-pooled pair so it cannot overwrite the cached
        // headers of the outer build.
        _OwnsScratch = FrameSequenceScratch.TryAcquire(
            total, out byte[] scratchArray, out int[] offsetsArray, out _ScratchLeaseToken);
        Span<byte> scratch = scratchArray.AsSpan(0, total);
        Span<int> offsets = offsetsArray.AsSpan(0, depth);

        // Write walk into the scratch.  Per-header interceptor calls are suppressed:
        // the public hook contract here is one OnFrameComplete per emitted fragment.
        NoInterceptor noInterceptor = default;
        _SessionState.BeginPacket(_Payload.Length);
        _SessionState.WriteHeaders(in _Values, scratch, offsets, ref noInterceptor);
        _Payload.CopyTo(scratch.Slice(totalHdr, _Payload.Length));

        int dataLength = totalHdr + _Payload.Length;

        // Locate the innermost fragmentable layer again, now with the real offsets; it
        // decides which post-fix phases run once on the scratch and which run per
        // emitted fragment.  Invariant: the probe above already found it and allowed
        // fragmentation, and the layer values cannot change in between; the checks stay
        // so a broken cons-list implementation fails instead of slicing at offset 0.
        if (!_Values.TryGetFragmentableInfo(
            offsets, out int headerOffset, out int headerEndOffset, out bool canFragment, out FragmentationKind kind,
            out int alignment, out int targetDepth, out int laterHeaderEndOffset))
        {
            return _Fail(BuildStatus.InvalidLayerState, rollback: true);
        }

        if (!canFragment)
        {
            return _Fail(BuildStatus.FragmentationRequired, rollback: true);
        }

        // A later-fragment header must keep at least the layer's start and never grow: the
        // engine places the payload slice right after it and sizes the slices for the first header.
        if (laterHeaderEndOffset < headerOffset || laterHeaderEndOffset > headerEndOffset)
        {
            return _Fail(BuildStatus.InvalidLayerState, rollback: true);
        }

        Span<byte> psSrc = stackalloc byte[16];
        Span<byte> psDst = stackalloc byte[16];
        scoped PostFixContext ctx = default;
        FragmentGeometryHelper.InitContext(ref ctx, psSrc, psDst, offsets, depth, dataLength);

        // Network-layer fragmentation: length, pseudo-header and inner checksum run
        // once on the unfragmented scratch, so the transport checksum covers the
        // whole datagram.  Application segmentation defers them to every segment.
        if (kind == FragmentationKind.NetworkLayer)
        {
            _ApplyPhase(FixPhase.Length, scratch, offsets, dataLength, ref ctx);
            if (ctx.Status != BuildStatus.Success)
            {
                return _Fail(ctx.Status, rollback: true);
            }

            _ApplyPhase(FixPhase.PublishPseudoHeader, scratch, offsets, dataLength, ref ctx);
            if (ctx.Status != BuildStatus.Success)
            {
                return _Fail(ctx.Status, rollback: true);
            }

            _ApplyPhase(FixPhase.InnerChecksum, scratch, offsets, dataLength, ref ctx);
            if (ctx.Status != BuildStatus.Success)
            {
                return _Fail(ctx.Status, rollback: true);
            }
        }

        // Geometry: alignment must be a power of two, and one aligned slice must fit.
        BuildStatus geoStatus = FragmentGeometryHelper.TryComputeFragmentGeometry(
            canFragment: true, alignment, headerEndOffset, dataLength, maxFrameLen, trailerSize,
            out int innerLen, out int maxFragInner);
        if (geoStatus != BuildStatus.Success)
        {
            return _Fail(geoStatus, rollback: true);
        }

        _Scratch = scratchArray;
        _ScratchOffsets = offsetsArray;
        _HeaderEndOffset = headerEndOffset;
        _LaterHeaderEndOffset = laterHeaderEndOffset;
        _TargetDepth = targetDepth;
        _InnerPayloadLength = innerLen;
        _MaxFragmentInnerPayload = maxFragInner;
        _FragmentCursor = 0;
        _Depth = depth;
        _TrailerSize = trailerSize;
        _FragKind = kind;
        _Phase = EnginePhase.Fragmenting;
        return _EmitNextFragment(dst, out bytesWritten);
    }

    /// <summary>
    /// Copies the cached headers and the next inner-payload slice into
    /// <paramref name="dst"/>, re-runs the per-fragment post-fix phases, patches the
    /// fragment fields, writes the trailer and invokes
    /// <see cref="IFrameInterceptor.OnFrameComplete"/>.
    /// </summary>
    private bool _EmitNextFragment(Span<byte> dst, out int bytesWritten)
    {
        bytesWritten = 0;

        // Counters are rolled back only while no fragment of this packet reached the
        // caller; after that the packet is partly on the wire and its id is used.
        bool nothingEmitted = _FragmentCursor == 0;
        if (_Scratch is null || _ScratchOffsets is null)
        {
            return _Fail(BuildStatus.InvalidLayerState, rollback: nothingEmitted);
        }

        if (_FragmentCursor >= _InnerPayloadLength)
        {
            _Finish();
            return false;
        }

        int remaining = _InnerPayloadLength - _FragmentCursor;
        int sliceLen = Math.Min(_MaxFragmentInnerPayload, remaining);
        bool moreFragments = sliceLen < remaining;

        // A fragment after the first may carry a shorter fragmentable header (IPv4 options
        // without the copy flag stay in fragment 0, RFC 791 §3.1); its slice then starts right
        // after that shorter header.  Invariant: _LaterHeaderEndOffset <= _HeaderEndOffset
        // (checked in _BeginFragmenting), so the frame never outgrows the first fragment's geometry.
        bool isFirstFragment = _FragmentCursor == 0;
        int headerEnd = isFirstFragment
            ? _HeaderEndOffset
            : _LaterHeaderEndOffset;
        int dataLength = headerEnd + sliceLen;
        int total = dataLength + _TrailerSize;
        if (dst.Length < total)
        {
            return _Fail(BuildStatus.BufferTooSmall, rollback: nothingEmitted);
        }

        // Cached headers (frame start through the fragmentable header), then the slice.  A shorter
        // later header copies a prefix of the cached one; PatchFragmentHeader rewrites its tail.
        Span<byte> scratch = _Scratch.AsSpan();
        Span<int> offsets = _ScratchOffsets.AsSpan(0, _Depth);
        scratch[..headerEnd].CopyTo(dst);
        scratch.Slice(_HeaderEndOffset + _FragmentCursor, sliceLen).CopyTo(dst[headerEnd..]);

        // Application segments after the first are separate datagrams: rewrite the outer
        // headers so stateful outer layers count each one (one IPv4 Identification per
        // segment, RFC 6864 §4.1).  IP fragments of one datagram keep the cached headers and
        // so share the Identification (RFC 791 §2.3).
        if (!isFirstFragment && _FragKind == FragmentationKind.ApplicationSegmentation)
        {
            _SessionState.RewriteOuterHeaders(in _Values, dst, offsets, _TargetDepth, dataLength);
        }

        Span<byte> psSrc = stackalloc byte[16];
        Span<byte> psDst = stackalloc byte[16];
        scoped PostFixContext ctx = default;
        FragmentGeometryHelper.InitContext(ref ctx, psSrc, psDst, offsets, _Depth, dataLength);

        // Length re-patches every header up to and including the fragmentable layer on
        // the smaller frame: an outer tunnel header counts the fragmentable header plus the
        // slice.  Inner headers exist only in fragment 0 and keep the values computed on
        // the unfragmented datagram.  The cutoff stays the full header end so the
        // fragmentable layer itself is included when its later header is shorter.
        _ApplyPhaseUpTo(FixPhase.Length, dst, offsets, dataLength, ref ctx, _HeaderEndOffset);
        if (ctx.Status != BuildStatus.Success)
        {
            return _Fail(ctx.Status, rollback: nothingEmitted);
        }

        // Fragment fields (offset, more-fragments; clears IPv4 DF) on the innermost
        // fragmentable layer only, so neither an outer tunnel IP layer nor, under an
        // application segmenter, the outer IP layer is patched.
        _Values.PatchFragmentable(dst, offsets, dataLength, _FragmentCursor, moreFragments, _TargetDepth);

        if (_FragKind == FragmentationKind.ApplicationSegmentation)
        {
            // Every segment is a complete datagram with its own transport checksum.
            _ApplyPhase(FixPhase.PublishPseudoHeader, dst, offsets, dataLength, ref ctx);
            if (ctx.Status != BuildStatus.Success)
            {
                return _Fail(ctx.Status, rollback: nothingEmitted);
            }

            _ApplyPhase(FixPhase.InnerChecksum, dst, offsets, dataLength, ref ctx);
            if (ctx.Status != BuildStatus.Success)
            {
                return _Fail(ctx.Status, rollback: nothingEmitted);
            }

            _ApplyPhase(FixPhase.OuterChecksum, dst, offsets, dataLength, ref ctx);
        }
        else
        {
            // Header-only checksums after the fragment-field patch so they cover the final bytes.
            _ApplyPhaseUpTo(FixPhase.OuterChecksum, dst, offsets, dataLength, ref ctx, _HeaderEndOffset);
        }

        if (ctx.Status != BuildStatus.Success)
        {
            return _Fail(ctx.Status, rollback: nothingEmitted);
        }

        _ApplyPhase(FixPhase.Trailer, dst, offsets, dataLength, ref ctx);
        if (ctx.Status != BuildStatus.Success)
        {
            return _Fail(ctx.Status, rollback: nothingEmitted);
        }

        // Commit.
        if (_TrailerSize > 0)
        {
            _Trailer.WriteTrailer(dst[..total], dataLength);
        }

        _Interceptor.OnFrameComplete(dst[..total]);
        _FragmentCursor += sliceLen;
        bytesWritten = total;
        if (!moreFragments)
        {
            // Last fragment: release the pooled scratch now so the next top-level
            // build on this thread reuses it.
            _Finish();
        }

        return true;
    }

    #endregion

    #region Phase walks, failure and completion

    /// <summary>
    /// Runs the post-fix walk of <paramref name="phase"/> over every layer, unless no layer of the stack acts in
    /// it (<see cref="StackLayoutDescriptor.Runs"/>).
    /// </summary>
    /// <param name="phase">Phase to run.</param>
    /// <param name="frame">Frame or scratch buffer.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="dataLength">Bytes of headers and payload.</param>
    /// <param name="ctx">Cross-layer post-fix context; a layer may set its status.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly void _ApplyPhase(
        FixPhase phase, scoped Span<byte> frame, scoped Span<int> offsets, int dataLength,
            scoped ref PostFixContext ctx)
    {
        if (_Layout.Runs(phase))
        {
            _Values.ApplyPostFix(phase, frame, offsets, dataLength, ref ctx);
        }
    }

    /// <summary>
    /// Runs the post-fix walk of <paramref name="phase"/> over the layers whose header ends at or before
    /// <paramref name="maxHeaderEndOffset"/>, unless no layer of the stack acts in it.
    /// </summary>
    /// <param name="phase">Phase to run.</param>
    /// <param name="frame">Fragment buffer.</param>
    /// <param name="offsets">Outer→inner header offsets of the write walk.</param>
    /// <param name="dataLength">Bytes of headers and payload of the fragment.</param>
    /// <param name="ctx">Cross-layer post-fix context; a layer may set its status.</param>
    /// <param name="maxHeaderEndOffset">Inclusive cutoff for a layer's header end.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly void _ApplyPhaseUpTo(
        FixPhase phase, scoped Span<byte> frame, scoped Span<int> offsets, int dataLength,
            scoped ref PostFixContext ctx,
        int maxHeaderEndOffset)
    {
        if (_Layout.Runs(phase))
        {
            _Values.ApplyPostFixUpTo(phase, frame, offsets, dataLength, ref ctx, maxHeaderEndOffset);
        }
    }

    /// <summary>
    /// Records <paramref name="status"/>, optionally restores the session counters,
    /// ends the sequence and returns <c>false</c> for the caller to forward.
    /// </summary>
    /// <param name="status">The failure to report through <see cref="Status"/>.</param>
    /// <param name="rollback"><c>true</c> when the write walk already advanced the session counters for this
    /// packet.</param>
    /// <returns>Always <c>false</c>.</returns>
    private bool _Fail(BuildStatus status, bool rollback)
    {
        if (rollback)
        {
            _SessionState.RollbackPacket();
        }

        Status = status;
        _Finish();
        return false;
    }

    /// <summary>
    /// Transitions to <see cref="EnginePhase.Done"/> and releases the pooled per-thread
    /// scratch reservation if this engine owns it.  Idempotent.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _Finish()
    {
        if (_OwnsScratch)
        {
            // A stale token (a copy already ended the lease) makes this a no-op.
            FrameSequenceScratch.Release(_ScratchLeaseToken);
            _OwnsScratch = false;
        }

        _Phase = EnginePhase.Done;
    }

    /// <summary>Throws the error of <see cref="MoveNext"/> on a stale by-value copy.</summary>
    /// <exception cref="InvalidOperationException">Always.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void _ThrowStaleCopy() =>
        throw new InvalidOperationException(
            "This frame sequence is a stale copy: another copy of it already ended its scratch lease. "
            + "Pass sequences by reference and dispose each one once.");

    /// <summary>State machine of the engine.</summary>
    private enum EnginePhase : byte
    {
        /// <summary>No frame has been emitted yet.</summary>
        NotStarted = 0,

        /// <summary>The single frame or the last fragment was emitted, or the build failed.</summary>
        Done = 1,

        /// <summary>Multi-fragment mode; <see cref="_FragmentCursor"/> tracks progress.</summary>
        Fragmenting = 2,
    }

    #endregion
}
