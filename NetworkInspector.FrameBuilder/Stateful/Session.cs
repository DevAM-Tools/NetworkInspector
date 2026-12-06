// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Owns the mutable per-stack state for a stream of frames built from a
/// <see cref="StatefulCreatedStack{TStack,TTrailer,TInterceptor}"/>.
/// </summary>
/// <remarks>
/// <para>
/// One session ⇔ one logical "flow" (e.g. a single TCP conversation, a single
/// IPv4 sender's IPID counter).  <see cref="NextPacket(System.ReadOnlySpan{byte})"/>
/// returns a <see cref="StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/>
/// that emits one frame per <c>MoveNext</c> while updating the shared
/// <see cref="SessionState"/> in place — counters advance from frame to frame
/// transparently to the caller.
/// </para>
/// <para>
/// To keep allocation pressure near zero on the steady-state path the mutable
/// per-session state is carried in a pooled <see cref="Internals"/> object.
/// <see cref="Open"/> rents an <see cref="Internals"/> from the pool (or
/// allocates one) and wraps it in a fresh <see cref="Session{TStack,TTrailer,TInterceptor}"/>
/// handle.  <see cref="Dispose"/> increments the <see cref="Internals"/> version counter,
/// clears the stack values, trailer, interceptor and state (so the pool never keeps a
/// caller's memory alive) and returns the internals to the pool, while the lightweight handle is
/// left for the GC.  The pool is bounded by <see cref="PoolCapacity"/>; once
/// full, <see cref="Dispose"/> drops the internals for the GC instead.
/// </para>
/// <para>
/// Stale-handle detection: each <see cref="Session{TStack,TTrailer,TInterceptor}"/>
/// handle captures the <see cref="Internals"/> version counter at open time.
/// When the session is disposed the version is incremented in the
/// <see cref="Internals"/> object before it is returned to the pool.
/// Any caller that retains an old handle will see the version
/// mismatch in <see cref="_ThrowIfDisposed"/> and receive an
/// <see cref="ObjectDisposedException"/> — even if the internals have been
/// re-rented by a new caller.
/// </para>
/// <para>Thread safety: instances are not thread-safe.  The pool itself is.</para>
/// </remarks>
/// <typeparam name="TStack">Cons-list shape (mixed stateful/stateless allowed).</typeparam>
/// <typeparam name="TTrailer">Trailer type (use <see cref="NoTrailer"/> for none).</typeparam>
/// <typeparam name="TInterceptor">Interceptor type (use <see cref="NoInterceptor"/> for none).</typeparam>
public sealed class Session<TStack, TTrailer, TInterceptor> : IDisposable
    where TStack : struct, IStackNode
    where TTrailer : struct, ITrailerLayer
    where TInterceptor : struct, IFrameInterceptor
{
    #region Pooled internals

    // The object that travels through the pool carries every mutable field of a session.  The Session handle
    // itself is never pooled; only Internals is.

    /// <summary>Maximum number of pooled internals instances kept alive per concrete generic instantiation.</summary>
    /// <remarks>
    /// TUNE: eight idle internals cover the sessions a test or a generator typically keeps open at once per stack
    /// shape, so a reopened session reuses one without allocating; a ninth concurrent session still works and only
    /// allocates.  Changes no result, only how often <see cref="Open"/> allocates; the linear pool scan stays short.
    /// </remarks>
    public const int PoolCapacity = 8;

    /// <summary>
    /// Holds all mutable per-session fields.  Pooled to avoid allocation on
    /// the steady-state path while keeping the outer Session handle immutable
    /// after construction (enabling version-based stale-handle detection).
    /// </summary>
    private sealed class Internals
    {
        /// <summary>
        /// Lock-free pool of reusable internals instances.
        /// Per-instantiation static field ensures each generic shape has its own pool.
        /// </summary>
        internal static readonly Internals?[] Pool = new Internals?[PoolCapacity];

        /// <summary>Cons-list values of the open session; <c>default</c> while pooled.</summary>
        internal TStack Values;

        /// <summary>Trailer of the open session; <c>default</c> while pooled.</summary>
        internal TTrailer Trailer;

        /// <summary>Interceptor of the open session; <c>default</c> while pooled.</summary>
        internal TInterceptor Interceptor;

        /// <summary>
        /// Layout of <see cref="Values"/> precomputed by the created stack; <c>default</c> (read per packet
        /// instead) while pooled or when the created stack could not precompute it.
        /// </summary>
        internal StackLayoutDescriptor Layout;

        /// <summary>Per-flow counters of the open session; <c>default</c> while pooled.</summary>
        internal SessionState State;

        /// <summary>
        /// Monotonically increasing counter that is incremented each time this
        /// internals object is returned to the pool via <see cref="Session{TStack,TTrailer,TInterceptor}.Dispose"/>.
        /// The outer Session handle captures this value in <see cref="_OpenVersion"/>
        /// at construction time; a mismatch means the handle is stale.
        /// </summary>
        /// <remarks>
        /// Thread safety: written only through <see cref="Interlocked.Increment(ref uint)"/> and read
        /// through <see cref="Volatile.Read(ref readonly uint)"/>, because the pool hands the
        /// internals between threads.
        /// </remarks>
        internal uint Version;
    }

    #endregion

    #region Handle lifecycle and stale-handle detection

    // The handle fields _I and _OpenVersion are set once at construction; only _Disposed changes, in Dispose.

    /// <summary>The pooled mutable state this handle leased at open time.</summary>
    private readonly Internals _I;

    /// <summary>Version of <see cref="_I"/> captured when this handle was created.</summary>
    private readonly uint _OpenVersion;

    /// <summary><c>true</c> after <see cref="Dispose"/> of this handle; makes it idempotent.</summary>
    private bool _Disposed;

    /// <summary>Wraps leased <paramref name="internals"/> in a new handle and captures their current version.</summary>
    /// <param name="internals">Internals rented from the pool or newly allocated; already reset for this
    /// session.</param>
    private Session(Internals internals)
    {
        _I = internals;
        _OpenVersion = internals.Version;
    }

    /// <summary>Opens a session — internal use only; called via
    /// <see cref="StatefulCreatedStack{TStack,TTrailer,TInterceptor}.OpenSession"/>.</summary>
    /// <param name="values">Layer values of the session; never changed while it is open.</param>
    /// <param name="trailer">Trailer.</param>
    /// <param name="interceptor">Interceptor.</param>
    /// <param name="layout">Layout of <paramref name="values"/>, or <c>default</c> to read it per packet.</param>
    /// <returns>The new session handle.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Session<TStack, TTrailer, TInterceptor> Open(
        in TStack values,
        in TTrailer trailer,
        in TInterceptor interceptor,
        in StackLayoutDescriptor layout)
    {
        Internals internals = _TryRentFromPool() ?? new Internals();
        // Reset any state carried over from a pooled instance BEFORE copying the
        // new handle fields, so a partially-initialised Internals is never
        // observable and InitializeStatefulState always starts from a clean slate.
        internals.State = default;
        internals.Values = values;
        internals.Trailer = trailer;
        internals.Interceptor = interceptor;
        internals.Layout = layout;
        internals.Values.InitializeStatefulState(ref internals.State);
        return new Session<TStack, TTrailer, TInterceptor>(internals);
    }

    /// <summary>Takes one idle internals instance out of the pool of this generic instantiation.</summary>
    /// <returns>A pooled instance the caller now owns exclusively; <c>null</c> when every slot is empty.</returns>
    /// <remarks>Thread safety: lock-free; concurrent renters never receive the same instance.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Internals? _TryRentFromPool()
    {
        // Lock-free linear scan.  The cheap volatile read filters out empty
        // slots so that Interlocked.Exchange (the expensive fenced operation)
        // is only attempted on slots that look populated; the Exchange itself
        // resolves any race between concurrent renters of the same slot.
        for (int i = 0; i < PoolCapacity; i++)
        {
            if (Volatile.Read(ref Internals.Pool[i]) is null)
            {
                continue;
            }
            Internals? candidate = Interlocked.Exchange(ref Internals.Pool[i], null);
            if (candidate is not null)
            {
                return candidate;
            }
        }
        return null;
    }

    /// <summary>
    /// Throws <see cref="ObjectDisposedException"/> if this session has been disposed
    /// or if the underlying internals object has since been re-rented by another caller
    /// (stale-handle detection via version mismatch).
    /// </summary>
    /// <remarks>
    /// The version is read with <see cref="Volatile.Read(ref readonly uint)"/>: <see cref="Dispose"/> of
    /// another handle of the same pooled internals may advance it on another thread, and a
    /// plain read could keep using a stale register copy.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The session has been disposed or the handle is stale.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _ThrowIfDisposed()
    {
        if (_Disposed || Volatile.Read(ref _I.Version) != _OpenVersion)
        {
            _ThrowDisposed();
        }
    }

    /// <summary>Throws the <see cref="ObjectDisposedException"/> of <see cref="_ThrowIfDisposed"/>.</summary>
    /// <exception cref="ObjectDisposedException">Always.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void _ThrowDisposed() =>
        throw new ObjectDisposedException(GetType().Name);

    #endregion

    #region Stack geometry

    /// <summary>
    /// Sum of every layer's header size in bytes, without the trailer.  An unfragmented
    /// frame is exactly <c>HeaderSize + payloadLength + </c><see cref="TrailerSize"/> bytes long;
    /// size the destination buffer of a single-frame build with that sum.
    /// </summary>
    /// <exception cref="ObjectDisposedException">
    /// The session has been disposed or the handle is stale; the pooled internals may
    /// already describe another session's stack.
    /// </exception>
    public int HeaderSize
    {
        get
        {
            _ThrowIfDisposed();
            return _I.Values.TotalHeaderSize;
        }
    }

    /// <summary>Trailer size in bytes (0 when <typeparamref name="TTrailer"/> is <see cref="NoTrailer"/>).</summary>
    /// <exception cref="ObjectDisposedException">The session has been disposed or the handle is stale.</exception>
    public int TrailerSize
    {
        get
        {
            _ThrowIfDisposed();
            return _I.Trailer.TrailerSize;
        }
    }

    /// <summary>
    /// Smallest MTU asserted along the cons-list, in bytes, trailer included; <see cref="int.MaxValue"/>
    /// when no layer asserts an MTU.  A packet whose frame would exceed it is split into fragments by
    /// <see cref="NextPacket(System.ReadOnlySpan{byte})"/> when the stack holds a fragmentable layer that allows it,
    /// and fails with <see cref="BuildStatus.FragmentationRequired"/> otherwise.
    /// </summary>
    /// <remarks>
    /// Never allocate a buffer of this size directly: it is <see cref="int.MaxValue"/> for a stack without an MTU.
    /// Size a fragment buffer with it only when it is finite; size a single-frame buffer as
    /// <see cref="HeaderSize"/> + payload length + <see cref="TrailerSize"/>.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The session has been disposed or the handle is stale.</exception>
    public int MaxFrameSize
    {
        get
        {
            _ThrowIfDisposed();
            return _I.Values.MaxFrameLength;
        }
    }

    #endregion

    #region Packet builds

    /// <summary>
    /// Begins a build for the next packet in this session.  The returned
    /// iterator yields one frame per <c>MoveNext</c>.  Counters and per-flow
    /// state are advanced as part of the write walk.
    /// </summary>
    /// <remarks>
    /// The iterator refers to this session's state.  If the session is disposed
    /// before the iterator finishes, its next <c>MoveNext</c> returns <c>false</c>
    /// with <see cref="BuildStatus.SessionDisposed"/>.
    /// </remarks>
    /// <param name="payload">Payload for this packet (after every layer's header).</param>
    /// <exception cref="ObjectDisposedException">If the session has been disposed or the handle is stale.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public StatefulFrameSequence<TStack, TTrailer, TInterceptor> NextPacket(ReadOnlySpan<byte> payload)
    {
        _ThrowIfDisposed();
        return new StatefulFrameSequence<TStack, TTrailer, TInterceptor>(
            _I.Values, _I.Trailer, _I.Interceptor, ref _I.State, in _I.Version, _I.Layout, payload);
    }

    /// <summary>
    /// Updates the TCP acknowledgement number written into subsequent frames
    /// produced by this session.  Has no effect on frames already emitted.
    /// Application code calls this in response to incoming ACKs.
    /// </summary>
    /// <param name="ack">New TCP acknowledgement number (host order).</param>
    /// <exception cref="ObjectDisposedException">If the session has been disposed or the handle is stale.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void UpdateAck(uint ack)
    {
        _ThrowIfDisposed();
        _I.State.TcpAck = ack;
    }

    #endregion

    #region TcpStream slot access

    // TcpConnection drives TcpStreamLayer through these accessors.  They intentionally bypass the TcpAck/TcpNextSeq
    // slots owned by TcpLayerWithAutoSequence: TcpStreamLayer uses its own dedicated slot set (TcpStream*).  Every
    // accessor throws ObjectDisposedException when the session has been disposed or the handle is stale.

    /// <summary>Reads the current TcpStream NextSeq slot without advancing it.</summary>
    /// <returns>The sequence number the next TcpStream segment carries.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint PeekTcpStreamNextSeq()
    {
        _ThrowIfDisposed();
        return _I.State.TcpStreamNextSeq;
    }

    /// <summary>Reads the current TcpStream Ack slot.</summary>
    /// <returns>The acknowledgement number the next TcpStream segment carries.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint PeekTcpStreamAck()
    {
        _ThrowIfDisposed();
        return _I.State.TcpStreamAck;
    }

    /// <summary>Replaces the TcpStream NextSeq slot. Used when a SYN was emitted outside the session.</summary>
    /// <param name="seq">Sequence number the next TcpStream segment carries.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetTcpStreamNextSeq(uint seq)
    {
        _ThrowIfDisposed();
        _I.State.TcpStreamNextSeq = seq;
    }

    /// <summary>Replaces the TcpStream Ack slot with <paramref name="ack"/>.</summary>
    /// <param name="ack">Acknowledgement number the next TcpStream segment carries.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetTcpStreamAck(uint ack)
    {
        _ThrowIfDisposed();
        _I.State.TcpStreamAck = ack;
    }

    /// <summary>Adds <paramref name="delta"/> to the TcpStream Ack slot (wrap-around per uint).</summary>
    /// <param name="delta">Sequence space the peer consumed, in bytes (SYN and FIN count as one).</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AdvanceTcpStreamAck(uint delta)
    {
        _ThrowIfDisposed();
        unchecked
        {
            _I.State.TcpStreamAck += delta;
        }
    }

    /// <summary>Replaces the TcpStream Window slot with <paramref name="window"/>.</summary>
    /// <param name="window">TCP window the next TcpStream segment advertises.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetTcpStreamWindow(ushort window)
    {
        _ThrowIfDisposed();
        _I.State.TcpStreamWindow = window;
    }

    /// <summary>Reads the current TcpStream Window slot.</summary>
    /// <returns>The TCP window the next TcpStream segment advertises.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ushort PeekTcpStreamWindow()
    {
        _ThrowIfDisposed();
        return _I.State.TcpStreamWindow;
    }

    /// <summary>Reads the TcpStream Flags slot staged for (or left by) the last frame.</summary>
    /// <exception cref="ObjectDisposedException">The session has been disposed or the handle is stale.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte PeekTcpStreamFlags()
    {
        _ThrowIfDisposed();
        return _I.State.TcpStreamFlags;
    }

    /// <summary>Reads the TcpStream Urgent-pointer slot staged for (or left by) the last frame.</summary>
    /// <exception cref="ObjectDisposedException">The session has been disposed or the handle is stale.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ushort PeekTcpStreamUrgent()
    {
        _ThrowIfDisposed();
        return _I.State.TcpStreamUrgent;
    }

    /// <summary>Stages all per-frame TcpStream slots in one shot before a NextPacket call.</summary>
    /// <param name="seq">Sequence number of the segment.</param>
    /// <param name="ack">Acknowledgement number of the segment.</param>
    /// <param name="flags">TCP flag byte of the segment.</param>
    /// <param name="window">Advertised window of the segment.</param>
    /// <param name="urgent">Urgent pointer of the segment.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void PrepareTcpStreamFrame(uint seq, uint ack, byte flags, ushort window, ushort urgent)
    {
        _ThrowIfDisposed();
        _I.State.TcpStreamNextSeq = seq;
        _I.State.TcpStreamAck = ack;
        _I.State.TcpStreamFlags = flags;
        _I.State.TcpStreamWindow = window;
        _I.State.TcpStreamUrgent = urgent;
    }

    #endregion

    #region Disposal and pool return

    /// <summary>
    /// Returns the underlying internals to the pool (or drops them when the pool is full)
    /// and invalidates this handle.  After disposal the session must not be used.
    /// Idempotent: calling <c>Dispose</c> more than once is safe.
    /// </summary>
    public void Dispose()
    {
        if (_Disposed)
        {
            return;
        }

        _Disposed = true;

        // Increment the version so any stale references held by former callers
        // will detect the mismatch in _ThrowIfDisposed and receive ObjectDisposedException
        // even if the internals are re-rented by a new caller.  Interlocked: the readers
        // (_ThrowIfDisposed, SessionSequenceState.IsSessionLive) use Volatile.Read and may
        // run on another thread once the internals travel through the pool.
        Interlocked.Increment(ref _I.Version);

        // Perf: clear the caller's stack values, trailer, interceptor and state before
        // publishing to the static pool, so a pooled Internals never keeps a caller's
        // payload memory or an interceptor's captured objects alive for the process
        // lifetime.  Open overwrites all five on the next rent.
        _I.Values = default;
        _I.Trailer = default;
        _I.Interceptor = default;
        _I.State = default;
        _I.Layout = default;

        // Try to return internals to pool.  Find an empty slot; if none, drop.
        for (int i = 0; i < PoolCapacity; i++)
        {
            // CompareExchange keeps the operation lock-free.
            if (Interlocked.CompareExchange(ref Internals.Pool[i], _I, null) is null)
            {
                return;
            }
        }
        // Pool full → fall through; the GC will collect the internals object.
    }

    #endregion
}
