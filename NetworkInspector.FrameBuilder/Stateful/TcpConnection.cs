// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Static factory entry points for opening a
/// <see cref="TcpConnection{TCarrierOld,TCarrierTail}"/>.  Lives in a
/// non-generic class so callers don't have to spell out the carrier
/// generic parameters.
/// </summary>
public static class TcpConnection
{
    #region Opening and MSS bound

    /// <summary>
    /// Opens a bidirectional TCP connection on top of two stateless carrier
    /// stacks (one per direction).  The carriers must end at a layer that
    /// implements <see cref="IProvidesPseudoHeader"/> (an IP layer), and
    /// must NOT contain a TCP layer themselves — the connection appends
    /// its own internal <see cref="TcpStreamLayer"/> per direction.
    /// </summary>
    /// <param name="clientCarrier">Carrier stack used for client→server segments.</param>
    /// <param name="serverCarrier">Carrier stack used for server→client segments.</param>
    /// <param name="clientPort">Source port the client uses (= destination port the server sees).</param>
    /// <param name="serverPort">Source port the server uses (= destination port the client sees).</param>
    /// <param name="options">
    /// Connection-level options (ISN per side, MSS, default window).  Omitted,
    /// <c>null</c>, <c>new TcpConnectionOptions()</c> and <c>default(TcpConnectionOptions)</c>
    /// all mean the documented defaults.  Explicit values are used as given: a zero
    /// window is emitted as 0.
    /// </param>
    /// <typeparam name="TOld">
    /// Outer-most carrier layer (must carry an IP protocol field and publish a pseudo-header).
    /// </typeparam>
    /// <typeparam name="TTail">Inner cons-list tail of the carrier stack.</typeparam>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="TcpConnectionOptions.Mss"/> is 0 or greater than 65,515 (<see cref="MaxMss"/>).
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TcpConnection<TOld, TTail> Open<TOld, TTail>(
        in StatelessStack<TOld, TTail> clientCarrier,
        in StatelessStack<TOld, TTail> serverCarrier,
        ushort clientPort,
        ushort serverPort,
        TcpConnectionOptions? options = null)
        where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesPseudoHeader
        where TTail : struct, IStackNode, IStatelessStack
    {
        // MSS 0 cannot segment anything; reject it here as the write methods do for the
        // per-call override.  Security: an MSS above MaxMss yields segments no IP datagram
        // can carry, so every data write would fail late; rejecting it at Open names the
        // option instead.  WindowSize 0 is a legal TCP state (zero window) and is passed
        // through unchanged.
        TcpConnectionOptions effectiveOptions = options ?? new TcpConnectionOptions();
        ThrowIfMssOutOfRange(effectiveOptions.Mss, nameof(options));

        TcpStreamLayer clientLayer = new(clientPort, serverPort, effectiveOptions.ClientIsn, initialAck: 0u,
            effectiveOptions.WindowSize);
        TcpStreamLayer serverLayer = new(serverPort, clientPort, effectiveOptions.ServerIsn, initialAck: 0u,
            effectiveOptions.WindowSize);

        Stack<TcpStreamLayer, StatelessStack<TOld, TTail>> clientStack = clientCarrier.Then(clientLayer);
        Stack<TcpStreamLayer, StatelessStack<TOld, TTail>> serverStack = serverCarrier.Then(serverLayer);

        StatefulCreatedStack<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer,
            NoInterceptor> clientCreated =
            StatefulFrameStack.CreateForSession(in clientStack);
        StatefulCreatedStack<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer,
            NoInterceptor> serverCreated =
            StatefulFrameStack.CreateForSession(in serverStack);

        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> clientSession =
            clientCreated.OpenSession();
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> serverSession =
            serverCreated.OpenSession();

        return new TcpConnection<TOld, TTail>(
            clientSession, serverSession, effectiveOptions, clientPort, serverPort, clientCarrier, serverCarrier);
    }

    /// <summary>
    /// Largest MSS, in bytes, that <see cref="Open{TOld,TTail}"/> and the per-call <c>mss</c> override of the
    /// write methods accept: 65,515.
    /// </summary>
    /// <remarks>
    /// Format fact, not a limit: the IPv6 Payload Length field is 16 bits (RFC 8200 §3) and
    /// one segment carries a 20-byte TCP header (RFC 9293 §3.1), so 65,535 − 20 bytes is the
    /// largest TCP payload any IP datagram without a jumbogram can hold.  An IPv4 carrier holds
    /// 20 bytes less (its Total Length counts its own header, RFC 791); a segment beyond that
    /// fails when it is built, through the IPv4 layer's <see cref="BuildStatus.InvalidLayerState"/>,
    /// so the bound stays carrier-independent.
    /// </remarks>
    internal const ushort MaxMss = ushort.MaxValue - 20;

    /// <summary>
    /// Throws when <paramref name="mss"/> is outside 1..<see cref="MaxMss"/>.
    /// </summary>
    /// <param name="mss">Maximum segment size in bytes to check.</param>
    /// <param name="paramName">Parameter named in the exception (<c>options</c> or <c>mss</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mss"/> is 0 or above <see cref="MaxMss"/>; the exception carries the value.
    /// </exception>
    internal static void ThrowIfMssOutOfRange(ushort mss, string paramName)
    {
        if (mss < 1 || mss > MaxMss)
        {
            throw new ArgumentOutOfRangeException(paramName, mss, Invariant($"MSS must be in 1..{MaxMss}."));
        }
    }

    #endregion

    #region Producer buffer reuse

    /// <summary>
    /// Largest producer-buffer capacity, in bytes, that a thread keeps between
    /// <see cref="TcpConnection{TOld,TTail}.WriteFromClient{TProducer}"/> /
    /// <c>WriteFromServer</c> calls.  Messages of any size still work; a buffer that
    /// grew beyond this cap is released after its write instead of being retained,
    /// so one large message does not pin memory on the thread for its lifetime.
    /// </summary>
    /// <remarks>
    /// TUNE: 64 KiB keeps the buffer of ordinary request and record messages across writes without a resize, while a
    /// rare multi-megabyte message does not stay on the thread.  Not a limit: it changes no result and refuses no
    /// message, only whether the next large write allocates.
    /// </remarks>
    internal const int MaxRetainedProducerBufferBytes = 64 * 1024;

    /// <summary>Initial capacity, in bytes, of a newly created producer buffer.</summary>
    /// <remarks>
    /// TUNE: one kilobyte covers typical request and record messages without a resize; larger
    /// messages grow the buffer, and the grown buffer is kept up to
    /// <see cref="MaxRetainedProducerBufferBytes"/>.  Changes no result.
    /// </remarks>
    internal const int DefaultProducerBufferBytes = 1024;

    /// <summary>
    /// The calling thread's idle producer buffer; <c>null</c> while a producer write on this
    /// thread holds it (or before first use).
    /// </summary>
    /// <remarks>
    /// Thread safety: <see cref="ThreadStaticAttribute"/>, no sharing and no synchronization.
    /// Reentrancy: a write takes the buffer out of this slot for its whole duration, so a
    /// sink that starts another producer write on the same thread (same or another
    /// connection) gets a new buffer instead of clearing the bytes the outer write is still
    /// segmenting.
    /// </remarks>
    [ThreadStatic]
    private static ArrayBufferWriter<byte>? _SharedProducerBuffer;

    /// <summary>
    /// Takes the calling thread's producer buffer out of its slot, emptied and ready for one
    /// message, or creates a new one when the slot is empty (first use, or a reentrant write
    /// while an outer write holds it).
    /// </summary>
    /// <returns>A buffer the caller owns until it passes it to <see cref="ReturnProducerBuffer"/>.</returns>
    internal static ArrayBufferWriter<byte> RentProducerBuffer()
    {
        ArrayBufferWriter<byte>? writer = _SharedProducerBuffer;
        if (writer is not null)
        {
            _SharedProducerBuffer = null;
            writer.Clear();
            return writer;
        }

        return new ArrayBufferWriter<byte>(DefaultProducerBufferBytes);
    }

    /// <summary>
    /// Ends the use of a buffer from <see cref="RentProducerBuffer"/>: puts it back into the
    /// thread's slot, cleared, unless it grew beyond <see cref="MaxRetainedProducerBufferBytes"/>
    /// or the slot already holds a buffer (an inner reentrant write returned first); a buffer
    /// that is not kept is dropped for the GC.
    /// </summary>
    /// <param name="writer">The buffer the caller rented; not used by the caller afterwards.</param>
    internal static void ReturnProducerBuffer(ArrayBufferWriter<byte> writer)
    {
        if (writer.Capacity <= MaxRetainedProducerBufferBytes && _SharedProducerBuffer is null)
        {
            writer.Clear();
            _SharedProducerBuffer = writer;
        }
    }

    #endregion

    #region Segmentation

    /// <summary>
    /// Number of MSS-sized segments needed for <paramref name="payloadLength"/> bytes (ceiling division).
    /// </summary>
    /// <remarks>
    /// Why 64-bit arithmetic: a <see cref="ReadOnlySpan{T}"/> may be as long as <see cref="int.MaxValue"/>, and
    /// <c>payloadLength + mss - 1</c> in 32 bits wraps negative near that length. The segment loop would then run zero
    /// times and the write would silently emit nothing, which a large-transfer test could not notice. The result always
    /// fits an <see cref="int"/> because it is at most <paramref name="payloadLength"/>. Thread safety: pure function.
    /// </remarks>
    /// <param name="payloadLength">Payload size in bytes; must not be negative.</param>
    /// <param name="mss">Maximum segment size in bytes; must be greater than zero.</param>
    /// <returns>The segment count, 0 for an empty payload.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="payloadLength"/> is negative or
    /// <paramref name="mss"/> is 0.</exception>
    internal static int SegmentCount(int payloadLength, ushort mss)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(payloadLength);
        ArgumentOutOfRangeException.ThrowIfZero(mss);

        return (int)(((long)payloadLength + mss - 1) / mss);
    }

    #endregion
}

/// <summary>
/// Bidirectional TCP connection façade over the FrameBuilder.  Composes
/// two <see cref="Session{TStack,TTrailer,TInterceptor}"/> instances (one
/// per direction) on top of an internal <see cref="TcpStreamLayer"/> and
/// emits one or more wire-ready segments per API call directly into a
/// caller-supplied <see cref="FrameSink"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>On-the-fly emission.</b>  Every Emit/Write method runs the layer
/// machinery synchronously and invokes <c>sink</c> once per
/// produced frame, in wire order, before returning.  Segments are not
/// buffered across calls; the caller may stream arbitrarily large payloads
/// in incremental Write calls.  When the carrier fragments one segment into
/// several frames, those frames are built completely before the first one is
/// handed to the sink.
/// </para>
/// <para>
/// <b>Failure.</b>  A segment the carrier cannot build (for example a frame
/// budget below the segment size with DF set) throws
/// <see cref="InvalidOperationException"/> naming the <see cref="BuildStatus"/>.
/// No frame of that segment reaches the sink and the connection's sequence and
/// acknowledgement state is unchanged, so the caller may continue with a smaller
/// write.  When the sink throws, the exception propagates and the sequence,
/// acknowledgement, flags and window slots of that segment's direction are restored
/// as if it had not been emitted.  A multi-segment call (handshake, teardown, a write
/// longer than the MSS) emits segment by segment: the segments before a failing one
/// have already reached the sink and keep their sequence space.
/// </para>
/// <para>
/// <b>Mutator hook.</b>  An optional <see cref="OnSegment"/> mutator (or
/// per-call override) is invoked AFTER defaults have been populated for
/// the current segment but BEFORE the segment is serialised.  Changes
/// to the descriptor — including SYN/FIN flag flips that re-shape SEQ
/// accounting — feed the writer and the checksum pass transparently.
/// A changed <see cref="TcpSegmentDescriptor.WindowSize"/> applies to that one
/// segment; the next segment advertises the connection's window again.
/// When no mutator is registered the hot-path skips the descriptor
/// dance entirely (no allocation, no branch overhead).
/// </para>
/// <para>
/// <b>Allocation.</b>  After the first calls, emitting a segment allocates nothing:
/// every frame of a segment is staged in a buffer the connection keeps and handed to
/// the sink as a span; a producer write reuses a per-thread buffer up to
/// <see cref="TcpConnection.MaxRetainedProducerBufferBytes"/>.
/// </para>
/// <para>
/// <b>Reentrancy.</b>  A sink may call back into this or another connection on the same
/// thread (for example answer a client segment with a server write).  Each emission takes
/// its frame buffer and producer buffer out of the shared slots while it runs, so the
/// inner call works on its own buffers (allocated for that call) and the frame span the
/// outer sink holds stays intact.
/// </para>
/// <para>
/// <b>Out-of-scope.</b>  Out-of-order delivery, retransmissions, window
/// probing, malformed segments — those continue to be the territory of
/// <see cref="TcpLayer"/> / <see cref="TcpLayerWithAutoSequence"/>.
/// <see cref="TcpConnection{TOld,TTail}"/> models the happy path of a
/// clean bidirectional stream.
/// </para>
/// <para>Thread safety: not thread-safe.  Each instance owns two pooled sessions; concurrent calls across instances are
/// safe.</para>
/// </remarks>
/// <typeparam name="TOld">
/// Outer-most carrier layer (must carry an IP protocol field and publish a pseudo-header).
/// </typeparam>
/// <typeparam name="TTail">Inner cons-list tail of the carrier stack.</typeparam>
public sealed class TcpConnection<TOld, TTail> : IDisposable
    where TOld : struct, IStatelessLayer, IInteriorLayer, IAcceptsNetworkChild, IProvidesPseudoHeader
    where TTail : struct, IStackNode, IStatelessStack
{
    #region Configuration and state

    /// <summary>Session of the client→server direction; owns that direction's TcpStream slots; disposed with the
    /// connection.</summary>
    private readonly Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer,
        NoInterceptor> _ClientSession;

    /// <summary>Session of the server→client direction; owns that direction's TcpStream slots; disposed with the
    /// connection.</summary>
    private readonly Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer,
        NoInterceptor> _ServerSession;

    /// <summary>Client carrier stack (without TCP); reused to serialise a client SYN that carries options.</summary>
    private readonly StatelessStack<TOld, TTail> _ClientCarrier;

    /// <summary>Server carrier stack (without TCP); reused to serialise a server SYN-ACK that carries
    /// options.</summary>
    private readonly StatelessStack<TOld, TTail> _ServerCarrier;

    /// <summary>Validated connection options (MSS within 1..<see cref="TcpConnection.MaxMss"/>).</summary>
    private readonly TcpConnectionOptions _Options;

    /// <summary>Source port the client side uses.</summary>
    public ushort ClientPort { get; }

    /// <summary>Source port the server side uses.</summary>
    public ushort ServerPort { get; }

    /// <summary>
    /// Wire-layer header overhead per segment: carrier headers + TCP header (20 bytes; a SYN with options is longer).
    /// An unfragmented segment frame is exactly <c>HeaderSize + payloadLength</c> bytes (the connection uses no
    /// trailer).
    /// </summary>
    public int HeaderSize { get; }

    /// <summary>
    /// The idle frame staging buffer; <c>null</c> while an emission holds it (see
    /// <see cref="_RentStaging"/>).  Sized by <see cref="_InitialStagingBytes"/> at construction and
    /// grown on demand.
    /// </summary>
    private SegmentStaging? _Staging;

    /// <summary><c>true</c> after <see cref="Dispose"/>; every public method then throws.</summary>
    private bool _Disposed;

    /// <summary><c>true</c> once <see cref="EmitHandshake"/> succeeded; a second call throws.</summary>
    private bool _HandshakeDone;

    /// <summary>
    /// Optional mutator invoked once per emitted segment.  Set to <c>null</c>
    /// (default) for zero-overhead operation.  Per-call <c>mutator:</c>
    /// arguments override this for the duration of a single API call.
    /// </summary>
    public TcpSegmentMutator? OnSegment
    {
        get; set;
    }

    /// <summary>Effective Maximum Segment Size used for splitting Write payloads.</summary>
    public ushort Mss
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Options.Mss;
    }

    /// <summary>Sequence number that the next client→server segment will carry.</summary>
    public uint ClientNextSeq
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _ClientSession.PeekTcpStreamNextSeq();
    }

    /// <summary>Sequence number that the next server→client segment will carry.</summary>
    public uint ServerNextSeq
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _ServerSession.PeekTcpStreamNextSeq();
    }

    /// <summary>
    /// Wraps two opened sessions; called by <see cref="TcpConnection.Open{TOld,TTail}"/>, which
    /// has validated <paramref name="options"/>.
    /// </summary>
    /// <param name="clientSession">Session of the client→server direction; owned by the connection.</param>
    /// <param name="serverSession">Session of the server→client direction; owned by the connection.</param>
    /// <param name="options">Validated connection options.</param>
    /// <param name="clientPort">Client source port.</param>
    /// <param name="serverPort">Server source port.</param>
    /// <param name="clientCarrier">Client carrier, reused for SYN segments with options.</param>
    /// <param name="serverCarrier">Server carrier, reused for SYN-ACK segments with options.</param>
    /// <exception cref="OverflowException">
    /// The staging size for two frames of carrier headers plus MSS exceeds <see cref="int.MaxValue"/>.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TcpConnection(
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> clientSession,
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> serverSession,
        TcpConnectionOptions options,
        ushort clientPort,
        ushort serverPort,
        StatelessStack<TOld, TTail> clientCarrier,
        StatelessStack<TOld, TTail> serverCarrier)
    {
        _ClientSession = clientSession;
        _ServerSession = serverSession;
        _ClientCarrier = clientCarrier;
        _ServerCarrier = serverCarrier;
        _Options = options;
        ClientPort = clientPort;
        ServerPort = serverPort;
        // Size the initial scratch buffer exactly: one full header + one MSS-worth of payload.
        // Both sessions must have the same stack shape (same carrier applied to both sides),
        // but take the max in case caller-supplied asymmetric carriers differ in header size.
        // Security: checked, so a carrier whose header sum sits near int.MaxValue fails here
        // with OverflowException instead of sizing the buffers from a wrapped length (CWE-190).
        HeaderSize = Math.Max(clientSession.HeaderSize, serverSession.HeaderSize);
        _Staging = new SegmentStaging(_InitialStagingBytes(HeaderSize, options.Mss));
    }

    #endregion

    #region Handshake, teardown and reset

    /// <summary>
    /// Emits the standard 3-way handshake: SYN (client), SYN+ACK (server),
    /// ACK (client).  Three segments delivered to <paramref name="sink"/>
    /// in wire order.  After return, the connection is in the established
    /// state and ready for Write calls.
    /// </summary>
    /// <remarks>
    /// Each segment reaches <paramref name="sink"/> as soon as it is built.  When a later
    /// segment fails (build failure or a throwing sink), the earlier segments have already
    /// been delivered and keep their sequence space; the failing segment's state is
    /// restored, and the handshake counts as not emitted.
    /// </remarks>
    /// <param name="sink">Receives each frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">
    /// The handshake has already been emitted, or the carrier cannot build a segment (status in the message).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitHandshake(FrameSink sink, TcpSegmentMutator? mutator = null)
    {
        ObjectDisposedException.ThrowIf(_Disposed, this);
        if (_HandshakeDone)
        {
            throw new InvalidOperationException("EmitHandshake has already been called on this connection.");
        }
        ArgumentNullException.ThrowIfNull(sink);

        TcpSegmentMutator? effective = mutator ?? OnSegment;

        // SYN and SYN-ACK with options take a separate serialiser (TcpLayerWithOptions)
        // but the same defaults, mutator and sequence bookkeeping as every other segment.
        if (_Options.ClientSynOptions.Data.Length > 0)
        {
            _EmitSynWithOptions(isClient: true, TcpFlags.Syn, _Options.ClientSynOptions, segmentIndex: 0, sink,
                effective);
        }
        else
        {
            _EmitOneSegment(
                isClient: true,
                phase: TcpLifecycle.Handshake,
                defaultFlags: TcpFlags.Syn,
                payload: ReadOnlySpan<byte>.Empty,
                segmentIndex: 0,
                segmentCount: 3,
                sink: sink,
                mutator: effective);
        }

        if (_Options.ServerSynOptions.Data.Length > 0)
        {
            _EmitSynWithOptions(isClient: false, TcpFlags.SynAck, _Options.ServerSynOptions, segmentIndex: 1, sink,
                effective);
        }
        else
        {
            _EmitOneSegment(
                isClient: false,
                phase: TcpLifecycle.Handshake,
                defaultFlags: TcpFlags.SynAck,
                payload: ReadOnlySpan<byte>.Empty,
                segmentIndex: 1,
                segmentCount: 3,
                sink: sink,
                mutator: effective);
        }

        // ACK (client → server)
        _EmitOneSegment(
            isClient: true,
            phase: TcpLifecycle.Handshake,
            defaultFlags: TcpFlags.Ack,
            payload: ReadOnlySpan<byte>.Empty,
            segmentIndex: 2,
            segmentCount: 3,
            sink: sink,
            mutator: effective);

        _HandshakeDone = true;
    }

    /// <summary>
    /// Emits a graceful 4-way teardown: FIN+ACK (client), ACK (server),
    /// FIN+ACK (server), ACK (client).  Four segments, in wire order.
    /// </summary>
    /// <remarks>
    /// Each segment reaches <paramref name="sink"/> as soon as it is built.  When a later
    /// segment fails (build failure or a throwing sink), the earlier segments have already
    /// been delivered and keep their sequence space; the failing segment's state is restored.
    /// </remarks>
    /// <param name="sink">Receives each frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">
    /// The carrier cannot build a segment (status in the message).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitFinClose(FrameSink sink, TcpSegmentMutator? mutator = null)
    {
        ObjectDisposedException.ThrowIf(_Disposed, this);
        ArgumentNullException.ThrowIfNull(sink);

        TcpSegmentMutator? effective = mutator ?? OnSegment;

        // FIN+ACK (client → server)
        _EmitOneSegment(true, TcpLifecycle.Fin, TcpFlags.FinAck, ReadOnlySpan<byte>.Empty, 0, 4, sink, effective);

        // ACK (server → client)
        _EmitOneSegment(false, TcpLifecycle.Ack, TcpFlags.Ack, ReadOnlySpan<byte>.Empty, 1, 4, sink, effective);

        // FIN+ACK (server → client)
        _EmitOneSegment(false, TcpLifecycle.Fin, TcpFlags.FinAck, ReadOnlySpan<byte>.Empty, 2, 4, sink, effective);

        // ACK (client → server)
        _EmitOneSegment(true, TcpLifecycle.Ack, TcpFlags.Ack, ReadOnlySpan<byte>.Empty, 3, 4, sink, effective);
    }

    /// <summary>Emits a single RST+ACK segment from the client side.</summary>
    /// <param name="sink">Receives the frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitRstFromClient(FrameSink sink, TcpSegmentMutator? mutator = null)
        => _EmitRst(isClient: true, sink, mutator);

    /// <summary>Emits a single RST+ACK segment from the server side.</summary>
    /// <param name="sink">Receives the frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitRstFromServer(FrameSink sink, TcpSegmentMutator? mutator = null)
        => _EmitRst(isClient: false, sink, mutator);

    /// <summary>Emits one RST+ACK segment in the given direction (see the public overloads).</summary>
    /// <param name="isClient"><c>true</c> for client→server.</param>
    /// <param name="sink">Receives the frame.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment.</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    private void _EmitRst(bool isClient, FrameSink sink, TcpSegmentMutator? mutator)
    {
        ObjectDisposedException.ThrowIf(_Disposed, this);
        ArgumentNullException.ThrowIfNull(sink);
        _EmitOneSegment(isClient, TcpLifecycle.Rst, TcpFlags.Rst | TcpFlags.Ack, ReadOnlySpan<byte>.Empty,
            segmentIndex: 0, segmentCount: 1, sink, mutator ?? OnSegment);
    }

    #endregion

    #region Bare ACK and window update

    /// <summary>Emits a bare ACK segment from the client to the server (no payload, no flag changes).</summary>
    /// <param name="sink">Receives the frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitAckFromClient(FrameSink sink, TcpSegmentMutator? mutator = null)
        => _EmitBareAck(isClient: true, lifecycle: TcpLifecycle.Ack, window: null, sink, mutator);

    /// <summary>Emits a bare ACK segment from the server to the client (no payload, no flag changes).</summary>
    /// <param name="sink">Receives the frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitAckFromServer(FrameSink sink, TcpSegmentMutator? mutator = null)
        => _EmitBareAck(isClient: false, lifecycle: TcpLifecycle.Ack, window: null, sink, mutator);

    /// <summary>Emits a window-update segment from the client (bare ACK with a new advertised window).</summary>
    /// <param name="newWindow">Window advertised in this one segment; later segments advertise the connection's
    /// window.</param>
    /// <param name="sink">Receives the frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitWindowUpdateFromClient(ushort newWindow, FrameSink sink, TcpSegmentMutator? mutator = null)
        => _EmitBareAck(isClient: true, lifecycle: TcpLifecycle.WindowUpdate, window: newWindow, sink, mutator);

    /// <summary>Emits a window-update segment from the server (bare ACK with a new advertised window).</summary>
    /// <param name="newWindow">Window advertised in this one segment; later segments advertise the connection's
    /// window.</param>
    /// <param name="sink">Receives the frame; the span is valid only during the call.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void EmitWindowUpdateFromServer(ushort newWindow, FrameSink sink, TcpSegmentMutator? mutator = null)
        => _EmitBareAck(isClient: false, lifecycle: TcpLifecycle.WindowUpdate, window: newWindow, sink, mutator);

    /// <summary>
    /// Emits one bare ACK; with <paramref name="window"/> it advertises that window for this
    /// segment only.
    /// </summary>
    /// <param name="isClient"><c>true</c> for client→server.</param>
    /// <param name="lifecycle">Phase reported to the mutator.</param>
    /// <param name="window">Window for this one segment; <c>null</c> keeps the connection's window.</param>
    /// <param name="sink">Receives the frame.</param>
    /// <param name="mutator">Optional per-call mutator; overrides <see cref="OnSegment"/>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment.</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    private void _EmitBareAck(bool isClient, TcpLifecycle lifecycle, ushort? window, FrameSink sink,
        TcpSegmentMutator? mutator)
    {
        ObjectDisposedException.ThrowIf(_Disposed, this);
        ArgumentNullException.ThrowIfNull(sink);

        // The override is transient: restore the previous window in finally, so neither a
        // build failure nor a throwing sink leaves the direction advertising it.
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> session = isClient
            ? _ClientSession
            : _ServerSession;
        ushort previousWindow = session.PeekTcpStreamWindow();
        try
        {
            if (window.HasValue)
            {
                session.SetTcpStreamWindow(window.Value);
            }

            _EmitOneSegment(isClient, lifecycle, TcpFlags.Ack, ReadOnlySpan<byte>.Empty,
                segmentIndex: 0, segmentCount: 1, sink, mutator ?? OnSegment);
        }
        finally
        {
            if (window.HasValue && !_Disposed)
            {
                session.SetTcpStreamWindow(previousWindow);
            }
        }
    }

    #endregion

    #region Stream writes (raw bytes / IStreamProducer)

    /// <summary>Writes <paramref name="payload"/> as one or more client→server data segments.</summary>
    /// <remarks>
    /// Segments reach <paramref name="sink"/> one by one as they are built.  When a later
    /// segment fails (build failure or a throwing sink), the earlier segments have already
    /// been delivered and keep their sequence space; the failing segment's state is restored.
    /// </remarks>
    /// <param name="payload">Application bytes; sliced into MSS-sized segments.</param>
    /// <param name="sink">Per-segment delivery callback; the span is valid only during the call.</param>
    /// <param name="push">Set the PSH flag on the LAST segment (default <c>true</c>).</param>
    /// <param name="mss">
    /// Optional per-call MSS override, 1 to 65,515 (<see cref="TcpConnection.MaxMss"/>).
    /// Defaults to the connection MSS.
    /// </param>
    /// <param name="mutator">Optional per-call mutator override.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mss"/> is 0 or above 65,515; nothing is emitted.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The carrier cannot build a segment (status in the message).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void WriteFromClient(ReadOnlySpan<byte> payload, FrameSink sink, bool push = true, ushort? mss = null,
        TcpSegmentMutator? mutator = null)
        => _WriteStream(isClient: true, payload, sink, push, mss, mutator);

    /// <summary>Writes <paramref name="payload"/> as one or more server→client data segments.</summary>
    /// <remarks>
    /// Segments reach <paramref name="sink"/> one by one as they are built.  When a later
    /// segment fails (build failure or a throwing sink), the earlier segments have already
    /// been delivered and keep their sequence space; the failing segment's state is restored.
    /// </remarks>
    /// <param name="payload">Application bytes; sliced into MSS-sized segments.</param>
    /// <param name="sink">Per-segment delivery callback; the span is valid only during the call.</param>
    /// <param name="push">Set the PSH flag on the LAST segment (default <c>true</c>).</param>
    /// <param name="mss">
    /// Optional per-call MSS override, 1 to 65,515 (<see cref="TcpConnection.MaxMss"/>).
    /// Defaults to the connection MSS.
    /// </param>
    /// <param name="mutator">Optional per-call mutator override.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mss"/> is 0 or above 65,515; nothing is emitted.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The carrier cannot build a segment (status in the message).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void WriteFromServer(ReadOnlySpan<byte> payload, FrameSink sink, bool push = true, ushort? mss = null,
        TcpSegmentMutator? mutator = null)
        => _WriteStream(isClient: false, payload, sink, push, mss, mutator);

    /// <summary>
    /// Convenience overload: produces an <see cref="IStreamProducer"/>'s wire-form into a per-thread
    /// buffer and writes it as client→server data segments (see the raw-bytes overload for the contract).
    /// </summary>
    /// <remarks>
    /// The sink may start another producer write on this thread (same or another connection); the
    /// inner write gets its own buffer and the outer message stays intact.
    /// </remarks>
    /// <param name="producer">Serialises the message; called once.</param>
    /// <param name="sink">Per-segment delivery callback; the span is valid only during the call.</param>
    /// <param name="push">Set the PSH flag on the LAST segment (default <c>true</c>).</param>
    /// <param name="mss">Optional per-call MSS override, 1 to 65,515; checked before the producer runs.</param>
    /// <param name="mutator">Optional per-call mutator override.</param>
    /// <typeparam name="TProducer">Producer type; a struct, so the call does not box it.</typeparam>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mss"/> is 0 or above 65,515; nothing is emitted.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The carrier cannot build a segment (status in the message).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void WriteFromClient<TProducer>(in TProducer producer, FrameSink sink, bool push = true, ushort? mss = null,
        TcpSegmentMutator? mutator = null)
        where TProducer : struct, IStreamProducer
        => _WriteFromProducer(isClient: true, in producer, sink, push, mss, mutator);

    /// <summary>
    /// Convenience overload: produces an <see cref="IStreamProducer"/>'s wire-form into a per-thread
    /// buffer and writes it as server→client data segments (see the raw-bytes overload for the contract).
    /// </summary>
    /// <remarks>
    /// The sink may start another producer write on this thread (same or another connection); the
    /// inner write gets its own buffer and the outer message stays intact.
    /// </remarks>
    /// <param name="producer">Serialises the message; called once.</param>
    /// <param name="sink">Per-segment delivery callback; the span is valid only during the call.</param>
    /// <param name="push">Set the PSH flag on the LAST segment (default <c>true</c>).</param>
    /// <param name="mss">Optional per-call MSS override, 1 to 65,515; checked before the producer runs.</param>
    /// <param name="mutator">Optional per-call mutator override.</param>
    /// <typeparam name="TProducer">Producer type; a struct, so the call does not box it.</typeparam>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mss"/> is 0 or above 65,515; nothing is emitted.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The carrier cannot build a segment (status in the message).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    public void WriteFromServer<TProducer>(in TProducer producer, FrameSink sink, bool push = true, ushort? mss = null,
        TcpSegmentMutator? mutator = null)
        where TProducer : struct, IStreamProducer
        => _WriteFromProducer(isClient: false, in producer, sink, push, mss, mutator);

    /// <summary>
    /// Serialises <paramref name="producer"/> into a rented buffer and writes it (see the public overloads).
    /// </summary>
    /// <param name="isClient"><c>true</c> for client→server.</param>
    /// <param name="producer">Serialises the message.</param>
    /// <param name="sink">Per-segment delivery callback.</param>
    /// <param name="push">PSH on the last segment.</param>
    /// <param name="mss">Optional per-call MSS override.</param>
    /// <param name="mutator">Optional per-call mutator override.</param>
    /// <typeparam name="TProducer">Producer type.</typeparam>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mss"/> is 0 or above 65,515.</exception>
    /// <exception cref="InvalidOperationException">The carrier cannot build a segment.</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    private void _WriteFromProducer<TProducer>(bool isClient, in TProducer producer, FrameSink sink, bool push,
        ushort? mss, TcpSegmentMutator? mutator)
        where TProducer : struct, IStreamProducer
    {
        ObjectDisposedException.ThrowIf(_Disposed, this);
        ArgumentNullException.ThrowIfNull(sink);
        _ = _ResolveMss(mss);

        // The producer serialises the whole message into a buffer this write owns until it
        // returns (the thread's kept buffer, so no per-call allocation up to
        // MaxRetainedProducerBufferBytes).  Owning it makes a reentrant producer write from
        // the sink safe: that write rents a different buffer.  The buffer is handed back
        // even when the producer or the sink throws.
        ArrayBufferWriter<byte> writer = TcpConnection.RentProducerBuffer();
        try
        {
            producer.WriteStream(writer);
            _WriteStream(isClient, writer.WrittenSpan, sink, push, mss, mutator);
        }
        finally
        {
            TcpConnection.ReturnProducerBuffer(writer);
        }
    }

    /// <summary>
    /// Returns the MSS of one write: the per-call override when given, else the connection MSS.
    /// </summary>
    /// <param name="mss">Per-call override, or <c>null</c>.</param>
    /// <returns>The effective MSS in bytes, 1 to <see cref="TcpConnection.MaxMss"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mss"/> is 0 or above <see cref="TcpConnection.MaxMss"/>.
    /// </exception>
    private ushort _ResolveMss(ushort? mss)
    {
        if (mss is not ushort requested)
        {
            return _Options.Mss;
        }

        // Same bound as Open: a segment above MaxMss fits no IP datagram, so reject it before
        // anything is emitted and name the per-call parameter.
        TcpConnection.ThrowIfMssOutOfRange(requested, nameof(mss));
        return requested;
    }

    /// <summary>Slices <paramref name="payload"/> into MSS-sized data segments and emits them in order.</summary>
    /// <param name="isClient"><c>true</c> for client→server.</param>
    /// <param name="payload">Application bytes; empty with <paramref name="push"/> emits one bare PSH+ACK.</param>
    /// <param name="sink">Per-segment delivery callback.</param>
    /// <param name="push">PSH on the last segment.</param>
    /// <param name="mss">Optional per-call MSS override.</param>
    /// <param name="mutator">Optional per-call mutator override.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mss"/> is 0 or above 65,515.</exception>
    /// <exception cref="InvalidOperationException">The carrier cannot build a segment.</exception>
    /// <exception cref="ObjectDisposedException">The connection has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <c>null</c>.</exception>
    private void _WriteStream(bool isClient, ReadOnlySpan<byte> payload, FrameSink sink, bool push, ushort? mss,
        TcpSegmentMutator? mutator)
    {
        ObjectDisposedException.ThrowIf(_Disposed, this);
        ArgumentNullException.ThrowIfNull(sink);

        ushort effectiveMss = _ResolveMss(mss);
        TcpSegmentMutator? effective = mutator ?? OnSegment;

        if (payload.IsEmpty)
        {
            if (push)
            {
                // Empty Write with push:true → emit a single PSH+ACK with no payload.
                _EmitOneSegment(isClient, TcpLifecycle.Data, TcpFlags.PshAck,
                    ReadOnlySpan<byte>.Empty, 0, 1, sink, effective);
            }
            // push:false + empty payload → no segment at all.
            return;
        }

        // Determine number of segments produced by this call. The ceiling division is done in 64 bits (see
        // SegmentCount):
        // a span near int.MaxValue would wrap a 32-bit sum negative, the loop below would run zero times and the call
        // would
        // return without a frame and without an error.
        int segmentCount = TcpConnection.SegmentCount(payload.Length, effectiveMss);
        int offset = 0;
        for (int i = 0; i < segmentCount; i++)
        {
            int sliceLength = Math.Min(effectiveMss, payload.Length - offset);
            ReadOnlySpan<byte> slice = payload.Slice(offset, sliceLength);
            bool isLast = i == segmentCount - 1;
            byte flags = (push && isLast) ? TcpFlags.PshAck : TcpFlags.Ack;
            _EmitOneSegment(isClient, TcpLifecycle.Data, flags, slice, i, segmentCount, sink, effective, effectiveMss);
            offset += sliceLength;
        }
    }

    #endregion

    #region Per-segment emission core

    /// <summary>
    /// Fills the values of one segment: the session's current defaults first, then the
    /// mutator (when one is registered) may change any of them.  Every emission path
    /// goes through here, so the mutator contract holds for every segment, including
    /// SYN and SYN-ACK with options.
    /// </summary>
    /// <param name="isClient"><c>true</c> for client→server.</param>
    /// <param name="phase">Lifecycle phase reported to the mutator.</param>
    /// <param name="defaultFlags">Flags before the mutator runs.</param>
    /// <param name="payload">Segment payload before the mutator runs.</param>
    /// <param name="segmentIndex">Index of this segment within the API call.</param>
    /// <param name="segmentCount">Number of segments of the API call.</param>
    /// <param name="mutator">Effective mutator, or <c>null</c> to keep the defaults.</param>
    /// <param name="overrideMss">Per-call MSS reported to the mutator, or <c>null</c> for the connection MSS.</param>
    /// <returns>The segment values to serialise; the session slots are not changed here.</returns>
    private TcpSegmentDescriptor _ResolveSegment(
        bool isClient,
        TcpLifecycle phase,
        byte defaultFlags,
        ReadOnlySpan<byte> payload,
        int segmentIndex,
        int segmentCount,
        TcpSegmentMutator? mutator,
        ushort? overrideMss)
    {
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> session = isClient
            ? _ClientSession
            : _ServerSession;

        // Defaults the layer uses unless the mutator overrides them.
        TcpSegmentDescriptor descriptor = default;
        descriptor.Sequence = session.PeekTcpStreamNextSeq();
        descriptor.Acknowledgment = session.PeekTcpStreamAck();
        descriptor.Flags = defaultFlags;
        descriptor.WindowSize = session.PeekTcpStreamWindow();
        descriptor.UrgentPointer = 0;
        descriptor.Payload = payload;
        if (mutator is null)
        {
            // Hot path: no context, no delegate call.
            return descriptor;
        }

        TcpSegmentContext ctx = new()
        {
            Direction = isClient ? TcpDirection.ClientToServer : TcpDirection.ServerToClient,
            Phase = phase,
            SegmentIndex = segmentIndex,
            SegmentCount = segmentCount,
            Mss = overrideMss ?? _Options.Mss,
        };
        mutator(ref descriptor, in ctx);
        return descriptor;
    }

    /// <summary>
    /// Emits SYN or SYN-ACK with TCP options.  The stateful <see cref="TcpStreamLayer"/>
    /// writes a fixed 20-byte header, so this segment is serialised with a stateless
    /// <see cref="TcpLayerWithOptions"/> on the same carrier; defaults, mutator and the
    /// sequence bookkeeping are the same as in <see cref="_EmitOneSegment"/>.
    /// </summary>
    /// <remarks>
    /// The session slots change only after every frame reached the sink, so a build failure
    /// or a throwing sink leaves them unchanged.  Allocation-free after warm-up: the frames
    /// are staged in the connection's staging buffer.
    /// </remarks>
    /// <param name="isClient"><c>true</c> for the client SYN, <c>false</c> for the server SYN-ACK.</param>
    /// <param name="defaultFlags">Flags before the mutator runs.</param>
    /// <param name="options">Option block written into the TCP header.</param>
    /// <param name="segmentIndex">Index of this segment within the handshake (0 or 1).</param>
    /// <param name="sink">Receives every frame of the segment.</param>
    /// <param name="mutator">Effective mutator, or <c>null</c>.</param>
    /// <exception cref="InvalidOperationException">The carrier cannot build the segment (status in the
    /// message).</exception>
    private void _EmitSynWithOptions(
        bool isClient, byte defaultFlags, TcpOptions options, int segmentIndex, FrameSink sink,
            TcpSegmentMutator? mutator)
    {
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> session = isClient
            ? _ClientSession
            : _ServerSession;
        TcpSegmentDescriptor segment = _ResolveSegment(
            isClient, TcpLifecycle.Handshake, defaultFlags, ReadOnlySpan<byte>.Empty, segmentIndex, segmentCount: 3,
                mutator, overrideMss: null);

        // Build into the staging buffer; nothing reaches the sink or the session state on failure.
        TcpLayerWithOptions layer = new(
            isClient ? ClientPort : ServerPort,
            isClient ? ServerPort : ClientPort,
            options,
            seqNum: segment.Sequence,
            ackNum: segment.Acknowledgment,
            flags: segment.Flags,
            windowSize: segment.WindowSize,
            urgentPointer: segment.UrgentPointer);
        CreatedStack<StatelessStack<TcpLayerWithOptions, StatelessStack<TOld, TTail>>, NoTrailer,
            NoInterceptor> created =
            (isClient ? _ClientCarrier : _ServerCarrier).Then(layer).CreateWithFixedValues();
        // Checked: a mutator may supply any payload span, and a wrapped length must not size the frame.
        // Every frame (the whole segment, or each fragment of a fragmenting carrier) fits this bound.
        int frameBytes = checked(created.HeaderSize + segment.Payload.Length);

        // Build every frame before delivering any (a mutator may give the SYN a payload that a
        // fragmenting carrier splits), as _EmitOneSegment does.
        SegmentStaging staging = _RentStaging();
        try
        {
            staging.Reset();
            BuildStatus status;
            {
                using FrameSequence<StatelessStack<TcpLayerWithOptions, StatelessStack<TOld, TTail>>, NoTrailer,
                    NoInterceptor>
                    sequence = created.Build(segment.Payload);
                while (sequence.MoveNext(staging.NextSlot(frameBytes), out int length))
                {
                    staging.Commit(length);
                }

                status = staging.Count == 0
                    ? _FailureStatus(sequence.Status)
                    : sequence.Status;
            }

            if (status != BuildStatus.Success)
            {
                throw new InvalidOperationException(Invariant($"TcpConnection SYN build failed with status {status}."));
            }

            staging.DeliverTo(sink);
        }
        finally
        {
            _ReturnStaging(staging);
        }

        // The stateless serialiser does not advance the stream slots: set the next
        // sequence (payload, plus one each for SYN and FIN) and the peer's ACK here.
        uint next = unchecked(segment.Sequence + _ConsumedSequenceSpace(segment.Flags, segment.Payload.Length));
        session.SetTcpStreamNextSeq(next);
        (isClient ? _ServerSession : _ClientSession).SetTcpStreamAck(next);
    }

    /// <summary>
    /// The single point through which every segment without SYN options flows: resolves
    /// the segment values, stages them into the session's <see cref="SessionState"/>
    /// slots, builds every frame of the segment, delivers them in wire order and updates
    /// the peer's expected ACK.
    /// </summary>
    /// <remarks>
    /// The window the descriptor carries applies to this segment only: the direction's
    /// baseline window is restored after every segment, so a mutator that advertises a zero
    /// window for one probe does not zero every later segment.  When the build fails or the
    /// sink throws, the sequence, acknowledgement, flags, window and urgent slots are
    /// restored to their values before the segment and the peer's ACK does not move.
    /// Allocation-free after warm-up: the frames are staged in the connection's staging buffer.
    /// </remarks>
    /// <param name="isClient"><c>true</c> for client→server.</param>
    /// <param name="phase">Lifecycle phase reported to the mutator.</param>
    /// <param name="defaultFlags">Flags before the mutator runs.</param>
    /// <param name="payload">Segment payload before the mutator runs.</param>
    /// <param name="segmentIndex">Index of this segment within the API call.</param>
    /// <param name="segmentCount">Number of segments of the API call.</param>
    /// <param name="sink">Receives every frame of the segment.</param>
    /// <param name="mutator">Effective mutator, or <c>null</c>.</param>
    /// <param name="overrideMss">Per-call MSS reported to the mutator, or <c>null</c> for the connection MSS.</param>
    /// <exception cref="InvalidOperationException">
    /// The carrier cannot build the segment (status in the message).  No frame of the
    /// segment reached the sink and the stream slots are unchanged.
    /// </exception>
    private void _EmitOneSegment(
        bool isClient,
        TcpLifecycle phase,
        byte defaultFlags,
        ReadOnlySpan<byte> payload,
        int segmentIndex,
        int segmentCount,
        FrameSink sink,
        TcpSegmentMutator? mutator,
        ushort? overrideMss = null)
    {
        Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> session = isClient
            ? _ClientSession
            : _ServerSession;
        TcpSegmentDescriptor segment = _ResolveSegment(isClient, phase, defaultFlags, payload, segmentIndex,
            segmentCount, mutator, overrideMss);

        // Keep every slot the segment stages, so a failed segment restores them; the
        // window is the direction's baseline and comes back after every segment.
        uint previousSeq = session.PeekTcpStreamNextSeq();
        uint previousAck = session.PeekTcpStreamAck();
        byte previousFlags = session.PeekTcpStreamFlags();
        ushort baselineWindow = session.PeekTcpStreamWindow();
        ushort previousUrgent = session.PeekTcpStreamUrgent();

        // Checked: a mutator may supply a payload near int.MaxValue, and a wrapped length must
        // not size the staging slot.  The bound covers every frame: TcpConnection uses
        // NoTrailer, a single frame is exactly this size and every fragment is smaller.
        int frameBytes = checked(HeaderSize + segment.Payload.Length);

        SegmentStaging staging = _RentStaging();
        bool committed = false;
        try
        {
            // Stage the per-frame values; the layer reads them in WriteHeader.
            session.PrepareTcpStreamFrame(
                segment.Sequence, segment.Acknowledgment, segment.Flags, segment.WindowSize, segment.UrgentPointer);

            // Build first, deliver second: a failure on fragment N must not leave fragments
            // 0..N-1 in the sink.  Every frame lands back to back in the staging buffer.
            staging.Reset();
            BuildStatus status;
            {
                using StatefulFrameSequence<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer,
                    NoInterceptor>
                    sequence = session.NextPacket(segment.Payload);
                while (sequence.MoveNext(staging.NextSlot(frameBytes), out int length))
                {
                    staging.Commit(length);
                }

                status = staging.Count == 0
                    ? _FailureStatus(sequence.Status)
                    : sequence.Status;
            }

            if (status != BuildStatus.Success)
            {
                throw new InvalidOperationException(
                    Invariant($"TcpConnection segment build failed with status {status}."));
            }

            staging.DeliverTo(sink);
            committed = true;
        }
        finally
        {
            // A sink that disposed the connection leaves nothing to restore; restoring would
            // throw ObjectDisposedException over the original exception.
            if (!_Disposed)
            {
                if (committed)
                {
                    session.SetTcpStreamWindow(baselineWindow);
                }
                else
                {
                    session.PrepareTcpStreamFrame(
                        previousSeq, previousAck, previousFlags, baselineWindow, previousUrgent);
                }
            }

            _ReturnStaging(staging);
        }

        // Peer ACK tracks the sender's next sequence after this segment.  An empty ACK
        // consumes no sequence space and does not move the peer.
        if (_ConsumedSequenceSpace(segment.Flags, segment.Payload.Length) > 0)
        {
            Session<Stack<TcpStreamLayer, StatelessStack<TOld, TTail>>, NoTrailer, NoInterceptor> peer =
                isClient ? _ServerSession : _ClientSession;
            peer.SetTcpStreamAck(session.PeekTcpStreamNextSeq());
        }
    }

    /// <summary>Sequence space a segment consumes: its payload, plus one each for SYN and FIN (RFC 9293
    /// §3.4).</summary>
    /// <param name="flags">TCP flag byte of the segment.</param>
    /// <param name="payloadLength">Payload length in bytes; not negative.</param>
    /// <returns>The number of sequence numbers the segment occupies; 0 for an empty ACK or RST.</returns>
    private static uint _ConsumedSequenceSpace(byte flags, int payloadLength)
    {
        uint consumed = (uint)payloadLength;
        if ((flags & TcpFlags.Syn) != 0)
        {
            consumed++;
        }

        if ((flags & TcpFlags.Fin) != 0)
        {
            consumed++;
        }

        return consumed;
    }

    /// <summary>
    /// Status of a sequence whose first <c>MoveNext</c> returned <c>false</c>.  The engine
    /// always records a failure in that case; the fallback keeps the exception honest
    /// should that invariant ever break.
    /// </summary>
    /// <param name="status">The sequence's <c>Status</c> after the failed first <c>MoveNext</c>.</param>
    /// <returns><paramref name="status"/>, or <see cref="BuildStatus.InvalidLayerState"/> when it reads
    /// success.</returns>
    private static BuildStatus _FailureStatus(BuildStatus status)
        => status == BuildStatus.Success
            ? BuildStatus.InvalidLayerState
            : status;

    #endregion

    #region Frame staging

    /// <summary>
    /// Takes the connection's staging buffer out of its slot for one emission, or creates a
    /// new one when the slot is empty because an outer emission on this thread holds it (a
    /// sink that called back into this connection).
    /// </summary>
    /// <returns>A staging buffer the caller owns until it passes it to <see cref="_ReturnStaging"/>.</returns>
    /// <remarks>
    /// Reentrancy: the outer emission keeps delivering from its own buffer while the inner
    /// one builds into another, so the span the outer sink holds is never overwritten.
    /// </remarks>
    private SegmentStaging _RentStaging()
    {
        SegmentStaging? staging = _Staging;
        if (staging is null)
        {
            return new SegmentStaging(_InitialStagingBytes(HeaderSize, _Options.Mss));
        }

        _Staging = null;
        return staging;
    }

    /// <summary>
    /// Puts <paramref name="staging"/> back into the connection's slot unless the slot already
    /// holds a buffer (an inner reentrant emission returned first); the extra one is dropped.
    /// </summary>
    /// <param name="staging">The buffer the caller rented; not used by the caller afterwards.</param>
    private void _ReturnStaging(SegmentStaging staging)
    {
        if (_Staging is null)
        {
            _Staging = staging;
        }
    }

    /// <summary>
    /// Initial staging capacity in bytes: two full frames of <paramref name="headerSize"/> plus
    /// <paramref name="mss"/> bytes.
    /// </summary>
    /// <param name="headerSize">Header bytes of one segment (carrier plus TCP).</param>
    /// <param name="mss">Connection MSS in bytes.</param>
    /// <returns>The capacity to allocate once per connection.</returns>
    /// <exception cref="OverflowException">The capacity exceeds <see cref="int.MaxValue"/>.</exception>
    /// <remarks>
    /// Perf: the staging loop asks for a full-frame slot once more after the last frame (the
    /// call that reports the end of the sequence), so one MSS-sized segment needs room for two
    /// frames.  Sizing for that at open keeps the first full-size write of every connection
    /// allocation-free; the memory equals the two frame buffers a connection needs anyway.
    /// </remarks>
    private static int _InitialStagingBytes(int headerSize, ushort mss) => checked(2 * (headerSize + mss));

    /// <summary>
    /// Frames of one segment, built back to back into one byte array before the first one is
    /// delivered, so a failure on a later fragment never leaves a partial segment in the sink.
    /// </summary>
    /// <remarks>
    /// Perf: one array for all frames plus one length table, both grown geometrically and kept
    /// by the connection, so staging allocates nothing after the first segments.  A
    /// list of one array per fragment would allocate per fragment.  Not thread-safe: owned
    /// by one emission at a time (<see cref="_RentStaging"/>).
    /// Memory: the arrays keep the largest size one emission needed for the lifetime of the connection, so a
    /// later segment of that size allocates nothing.  The size is bounded by the caller: header size plus the MSS
    /// (at most <see cref="TcpConnection.MaxMss"/>) per frame times the frames of one segment, or a payload a mutator
    /// supplies.
    /// The connection has one owner, so the retained bytes are that caller's own; a cap would reallocate on every
    /// large write.
    /// </remarks>
    /// <param name="initialBytes">Initial byte capacity (<see cref="_InitialStagingBytes"/>).</param>
    private sealed class SegmentStaging(int initialBytes)
    {
        /// <summary>Initial number of frame slots in <see cref="_Lengths"/>; a single frame needs one.</summary>
        /// <remarks>TUNE: covers an unfragmented segment and a pair of fragments without growth.</remarks>
        private const int _InitialFrameSlots = 4;

        /// <summary>Frame bytes, frame after frame; the first <see cref="_Used"/> bytes are valid.</summary>
        private byte[] _Bytes = new byte[initialBytes];

        /// <summary>Length in bytes of each staged frame; the first <see cref="Count"/> entries are valid.</summary>
        private int[] _Lengths = new int[_InitialFrameSlots];

        /// <summary>Bytes of <see cref="_Bytes"/> taken by committed frames.</summary>
        private int _Used;

        /// <summary>Number of committed frames.</summary>
        internal int Count
        {
            get; private set;
        }

        /// <summary>Forgets every staged frame; keeps the capacity.</summary>
        internal void Reset()
        {
            _Used = 0;
            Count = 0;
        }

        /// <summary>
        /// Returns the free space after the committed frames, grown to at least
        /// <paramref name="frameBytes"/> bytes, for the next frame to be built into.
        /// </summary>
        /// <param name="frameBytes">Upper bound of the next frame's size in bytes; not negative.</param>
        /// <returns>A span of at least <paramref name="frameBytes"/> bytes.</returns>
        /// <exception cref="OverflowException">
        /// The staged frames plus the next one exceed <see cref="int.MaxValue"/> bytes.
        /// </exception>
        internal Span<byte> NextSlot(int frameBytes)
        {
            // Security: checked, so a huge mutator payload cannot wrap the size and leave the
            // slot smaller than the frame the engine writes into it.
            int needed = checked(_Used + frameBytes);
            if (_Bytes.Length < needed)
            {
                // Grow geometrically (at most Array.MaxLength) and keep the committed frames.
                int doubled = (int)Math.Min((long)_Bytes.Length * 2, Array.MaxLength);
                byte[] grown = new byte[Math.Max(needed, doubled)];
                _Bytes.AsSpan(0, _Used).CopyTo(grown);
                _Bytes = grown;
            }

            return _Bytes.AsSpan(_Used);
        }

        /// <summary>
        /// Commits the frame of <paramref name="length"/> bytes just built into <see cref="NextSlot"/>.
        /// </summary>
        /// <param name="length">Frame length in bytes, as reported by the sequence.</param>
        internal void Commit(int length)
        {
            if (Count == _Lengths.Length)
            {
                Array.Resize(ref _Lengths, _Lengths.Length * 2);
            }

            _Lengths[Count] = length;
            Count++;
            _Used += length;
        }

        /// <summary>Hands every committed frame to <paramref name="sink"/>, in build (wire) order.</summary>
        /// <param name="sink">Receives each frame as a span into the staging buffer, valid during the call.</param>
        internal void DeliverTo(FrameSink sink)
        {
            int offset = 0;
            for (int i = 0; i < Count; i++)
            {
                int length = _Lengths[i];
                sink(_Bytes.AsSpan(offset, length));
                offset += length;
            }
        }
    }

    #endregion

    #region Disposal

    /// <summary>Disposes both underlying sessions; idempotent.  Every public method throws afterwards.</summary>
    public void Dispose()
    {
        if (_Disposed)
        {
            return;
        }
        _Disposed = true;
        _ClientSession.Dispose();
        _ServerSession.Dispose();
    }

    #endregion
}
