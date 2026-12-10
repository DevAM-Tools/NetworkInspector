// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

using UdpStack = FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer,
    FB.StackEnd>>>;

/// <summary>
/// Proves the package claim "zero heap allocations on the hot path" for the
/// single-frame and the fragmenting path of <see cref="FB.FrameSequence{TStack,TTrailer,TInterceptor}"/>
/// and for packets of an open <see cref="FB.Session{TStack,TTrailer,TInterceptor}"/>.
/// </summary>
/// <remarks>
/// Runs alone (<see cref="NotInParallelAttribute"/>): the allocation counter is
/// per thread, but TUnit may schedule other tests on the same worker thread
/// between the two counter reads, which would attribute their allocations to
/// this test.
/// </remarks>
[NotInParallel(nameof(AllocationTests))]
#if DEBUG
[Skip("Zero-allocation assertions require Release JIT optimizations (run with -c Release).")]
#endif
internal sealed class AllocationTests
{
    #region Shared endpoints

    /// <summary>Destination MAC address of every measured Ethernet frame.</summary>
    private static readonly MacAddress _Dst = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC address of every measured Ethernet frame.</summary>
    private static readonly MacAddress _Src = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source IPv4 address (10.0.0.1) of every measured packet.</summary>
    private static readonly IPv4Address _SrcIp = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination IPv4 address (10.0.0.2) of every measured packet.</summary>
    private static readonly IPv4Address _DstIp = IPv4Address.FromBytes([10, 0, 0, 2]);

    #endregion

    #region Frame and session builds

    /// <summary>
    /// After 100 warm-up builds, 1,000 single-frame Ethernet/IPv4/UDP builds of a 64-byte payload allocate 0 bytes on
    /// the calling thread.
    /// </summary>
    [Test]
    public async Task SingleFrameBuildDoesNotAllocateAfterWarmup()
    {
        FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack =
            FB.FrameStack.Start(new FB.EthernetLayer(_Dst, _Src))
                .Then(new FB.IPv4Layer(_SrcIp, _DstIp))
                .Then(new FB.UdpLayer(1, 2))
                .CreateWithFixedValues();
        byte[] payload = new byte[64];
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];

        long allocated = _MeasureEmit(in stack, payload, buffer, warmup: 100, measured: 1000);

        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>
    /// After 10 warm-up builds, 100 builds that split a 3,000-byte UDP payload into IPv4 fragments of a 1,500-byte
    /// MTU allocate 0 bytes: the per-thread fragmentation scratch is reused.
    /// </summary>
    [Test]
    public async Task FragmentingBuildDoesNotAllocateAfterWarmup()
    {
        FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack =
            FB.FrameStack.Start(new FB.EthernetLayer(_Dst, _Src, maxFrameSize: 1500))
                .Then(new FB.IPv4Layer(_SrcIp, _DstIp, dontFragment: false))
                .Then(new FB.UdpLayer(1, 2, FB.Auto.Explicit((ushort)0)))
                .CreateWithFixedValues();
        byte[] payload = new byte[3000];
        byte[] buffer = new byte[1500];

        long allocated = _MeasureEmit(in stack, payload, buffer, warmup: 10, measured: 100);

        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>
    /// A frame above the MTU with IPv4 DontFragment set is refused before the per-thread fragmentation
    /// scratch is rented: on a fresh thread (empty scratch) the refusal allocates nothing, where renting
    /// would allocate a buffer of at least the 256 KiB frame.  Each round runs on its own thread; the
    /// smallest round counts (allocation counter rule).
    /// </summary>
    [Test]
    public async Task DontFragmentRefusalDoesNotRentScratch()
    {
        FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack =
            FB.FrameStack.Start(new FB.EthernetLayer(_Dst, _Src, maxFrameSize: 1500))
                .Then(new FB.IPv4Layer(_SrcIp, _DstIp, dontFragment: true))
                .Then(new FB.UdpLayer(1, 2, FB.Auto.Explicit((ushort)0)))
                .CreateWithFixedValues();
        byte[] payload = new byte[256 * 1024];
        byte[] buffer = new byte[1500];
        _Emit(in stack, payload, buffer, count: 1);
        long smallest = long.MaxValue;
        FB.BuildStatus status = FB.BuildStatus.Success;

        for (int round = 0; round < 3; round++)
        {
            long allocated = -1;
            Thread thread = new(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                status = _BuildOnce(in stack, payload, buffer);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            })
            {
                Name = nameof(DontFragmentRefusalDoesNotRentScratch),
            };
            thread.Start();
            thread.Join();
            smallest = Math.Min(smallest, allocated);
        }

        await Assert.That(status).IsEqualTo(FB.BuildStatus.FragmentationRequired);
        await Assert.That(smallest).IsEqualTo(0L);
    }

    /// <summary>
    /// After 100 warm-up packets, 1,000 packets of an open session with an auto-ID IPv4 layer allocate 0 bytes; opening
    /// the session is setup and stays outside the measurement.
    /// </summary>
    [Test]
    public async Task StatefulSessionPacketDoesNotAllocateAfterWarmup()
    {
        // Stateful path: Stack<> walk, IStatefulLayer dispatch, per-packet SessionState
        // snapshot for rollback.  The session itself is opened once (setup).
        FB.StatefulCreatedStack<
            FB.Stack<FB.UdpLayer, FB.Stack<FB.IPv4LayerWithAutoIpId, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> stack = FB.StatefulFrameStack.CreateForSession(
                FB.FrameStack.Start(new FB.EthernetLayer(_Dst, _Src))
                    .Then(new FB.IPv4LayerWithAutoIpId(_SrcIp, _DstIp, initialIdentification: 1))
                    .Then(new FB.UdpLayer(1, 2)));
        byte[] payload = new byte[64];
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];
        using FB.Session<
            FB.Stack<FB.UdpLayer, FB.Stack<FB.IPv4LayerWithAutoIpId, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> session = stack.OpenSession();

        long allocated = _MeasureSession(session, payload, buffer, warmup: 100, measured: 1000);

        await Assert.That(allocated).IsEqualTo(0L);
    }

    #endregion

    #region Scratch retention

    /// <summary>
    /// A fragmenting build whose frame rounds to at most 64 KiB keeps its scratch for the next build (0 bytes), and
    /// one whose frame rounds above 64 KiB drops it, so the next such build allocates its buffer (at least the
    /// 131,072-byte rounded size) again.  Each round runs on a fresh thread (empty scratch); the smallest round counts.
    /// </summary>
    [Test]
    [Arguments(65_536 - 42, 0L, 0L)]
    [Arguments(65_536 - 42 + 1, 131_072L, long.MaxValue)]
    public async Task ScratchIsKeptUpTo64KibAndDroppedAbove(int payloadLength, long atLeast, long atMost)
    {
        FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack =
            FB.FrameStack.Start(new FB.EthernetLayer(_Dst, _Src, maxFrameSize: 1500))
                .Then(new FB.IPv4Layer(_SrcIp, _DstIp, dontFragment: false))
                .Then(new FB.UdpLayer(1, 2, FB.Auto.Explicit((ushort)0)))
                .CreateWithFixedValues();
        byte[] payload = new byte[payloadLength];
        byte[] buffer = new byte[1500];
        _Emit(in stack, payload, buffer, count: 1);
        long smallest = long.MaxValue;
        FB.BuildStatus status = FB.BuildStatus.InvalidLayerState;

        for (int round = 0; round < 3; round++)
        {
            long allocated = -1;
            Thread thread = new(() =>
            {
                _ = _BuildOnce(in stack, payload, buffer);
                long before = GC.GetAllocatedBytesForCurrentThread();
                status = _BuildOnce(in stack, payload, buffer);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            })
            {
                Name = nameof(ScratchIsKeptUpTo64KibAndDroppedAbove),
            };
            thread.Start();
            thread.Join();
            smallest = Math.Min(smallest, allocated);
        }

        await Assert.That(status).IsEqualTo(FB.BuildStatus.Success);
        await Assert.That(smallest).IsGreaterThanOrEqualTo(atLeast);
        await Assert.That(smallest).IsLessThanOrEqualTo(atMost);
    }

    #endregion

    #region TCP connection lifecycle

    /// <summary>Carrier stack of the connection tests: Ethernet and IPv4.</summary>
    /// <param name="maxFrameSize">Ethernet MTU in bytes, trailer included.</param>
    /// <param name="dontFragment">IPv4 Don't-Fragment flag; <c>false</c> lets segments above the MTU fragment.</param>
    /// <returns>The carrier cons-list without a transport layer.</returns>
    private static FB.StatelessStack<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> _Carrier(
        ushort maxFrameSize = 1518, bool dontFragment = true)
        => FB.FrameStack.Start(new FB.EthernetLayer(_Dst, _Src, maxFrameSize: maxFrameSize))
            .Then(new FB.IPv4Layer(_SrcIp, _DstIp, dontFragment: dontFragment));

    /// <summary>Opens a connection on <see cref="_Carrier"/> for both directions.</summary>
    /// <param name="options">Connection options (MSS, SYN options).</param>
    /// <param name="maxFrameSize">Ethernet MTU of both carriers.</param>
    /// <param name="dontFragment">IPv4 Don't-Fragment flag of both carriers.</param>
    /// <returns>An open connection from port 49152 to port 80; the caller disposes it.</returns>
    private static FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> _OpenConnection(
        FB.TcpConnectionOptions options, ushort maxFrameSize = 1518, bool dontFragment = true)
        => FB.TcpConnection.Open(
            _Carrier(maxFrameSize, dontFragment), _Carrier(maxFrameSize, dontFragment), 49152, 80, options);

    /// <summary>Producer of a fixed message; a struct, so the producer write does not box it.</summary>
    /// <param name="message">Bytes written on every call.</param>
    private readonly struct FixedProducer(byte[] message) : FB.IStreamProducer
    {
        /// <inheritdoc />
        public void WriteStream(IBufferWriter<byte> writer) => writer.Write(message);
    }

    /// <summary>
    /// Sink that drops every frame; static, so the delegate is cached and creating it allocates nothing.
    /// </summary>
    private static readonly FB.FrameSink _DropSink = static _ => { };

    /// <summary>
    /// A whole connection lifecycle — handshake, single- and multi-MSS writes in both directions, a producer write
    /// and the teardown — allocates 0 bytes once warmed up.  The connections are opened before the counter is read
    /// (opening allocates once by design); each round measures one lifecycle, and the smallest round counts.
    /// </summary>
    [Test]
    public async Task TcpConnectionFullLifecycleAllocatesZeroBytesAfterWarmup()
    {
        byte[] small = new byte[100];
        byte[] large = new byte[5000];
        FixedProducer producer = new(new byte[3000]);
        FB.TcpConnectionOptions options = new(Mss: 1460);
        using (FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> warm =
            _OpenConnection(options))
        {
            _Lifecycle(warm, small, large, in producer);
        }

        long smallest = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            using FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> conn =
                _OpenConnection(options);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _Lifecycle(conn, small, large, in producer);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0L);
    }

    /// <summary>A handshake whose SYN and SYN-ACK carry TCP options allocates 0 bytes once warmed up.</summary>
    [Test]
    public async Task TcpConnectionSynWithOptionsHandshakeAllocatesZeroBytesAfterWarmup()
    {
        FB.TcpOptionsBuilder builder = new();
        builder.SynOptions();
        FB.TcpOptions synOptions = builder.Build();
        FB.TcpConnectionOptions options = new(ClientSynOptions: synOptions, ServerSynOptions: synOptions);
        using (FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> warm =
            _OpenConnection(options))
        {
            warm.EmitHandshake(_DropSink);
        }

        long smallest = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            using FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> conn =
                _OpenConnection(options);
            long before = GC.GetAllocatedBytesForCurrentThread();
            conn.EmitHandshake(_DropSink);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0L);
    }

    /// <summary>
    /// Writes over a carrier that fragments every segment into IPv4 fragments allocate 0 bytes once warmed up: the
    /// fragments are staged in the connection's kept buffer, not in one array each.
    /// </summary>
    [Test]
    public async Task TcpConnectionFragmentingWriteAllocatesZeroBytesAfterWarmup()
    {
        byte[] payload = new byte[4000];
        using FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> conn =
            _OpenConnection(new FB.TcpConnectionOptions(Mss: 1460), maxFrameSize: 576, dontFragment: false);
        for (int i = 0; i < 10; i++)
        {
            conn.WriteFromClient(payload, _DropSink);
        }

        long smallest = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
            {
                conn.WriteFromClient(payload, _DropSink);
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(smallest).IsEqualTo(0L);
    }

    /// <summary>
    /// Runs handshake, raw writes (one and several segments, both directions), a producer write and teardown.
    /// </summary>
    /// <param name="conn">Freshly opened connection; ends closed.</param>
    /// <param name="small">Payload that fits one segment.</param>
    /// <param name="large">Payload that spans several segments.</param>
    /// <param name="producer">Producer of the stream write.</param>
    private static void _Lifecycle(
        FB.TcpConnection<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>> conn,
        byte[] small,
        byte[] large,
        in FixedProducer producer)
    {
        conn.EmitHandshake(_DropSink);
        conn.WriteFromClient(small, _DropSink);
        conn.WriteFromClient(large, _DropSink);
        conn.WriteFromServer(small, _DropSink);
        conn.WriteFromServer(large, _DropSink);
        conn.WriteFromClient(in producer, _DropSink);
        conn.EmitWindowUpdateFromServer(1000, _DropSink);
        conn.EmitFinClose(_DropSink);
    }

    /// <summary>
    /// Building options inline and copying them into a stack buffer allocates nothing: the option area lives in the
    /// builder struct.  Only <see cref="FB.TcpOptionsBuilder.Build"/> allocates its result array.
    /// </summary>
    [Test]
    public async Task TcpOptionsBuilderCopyPaddedToDoesNotAllocate()
    {
        _BuildOptionsIntoStack();
        long before = GC.GetAllocatedBytesForCurrentThread();
        int written = _BuildOptionsIntoStack();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(written).IsEqualTo(24);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>
    /// Builds the SYN bundle and a branched copy, copies the bundle into a stack buffer and returns its length.
    /// </summary>
    /// <returns>The padded option length written to the stack buffer (24 bytes for the SYN bundle).</returns>
    private static int _BuildOptionsIntoStack()
    {
        FB.TcpOptionsBuilder builder = new();
        builder.SynOptions();
        FB.TcpOptionsBuilder branch = builder;
        branch.Nop();
        Span<byte> destination = stackalloc byte[40];
        return builder.CopyPaddedTo(destination);
    }

    #endregion

    #region Application payload writers

    /// <summary>Random field of the hello messages; static so the measured calls allocate nothing for it.</summary>
    private static readonly byte[] _Random32 = new byte[32];

    /// <summary>Cipher suites of the measured ClientHello.</summary>
    private static readonly ushort[] _Ciphers = [0x1301, 0x1302];

    /// <summary>DHCPv4 options of the measured message, Pad included.</summary>
    private static readonly FB.DhcpV4Option[] _DhcpV4Options = [new(53, new byte[] { 1 }), new(0, ReadOnlyMemory<byte>
        .Empty)];

    /// <summary>DHCPv6 options of the measured message.</summary>
    private static readonly FB.DhcpV6Option[] _DhcpV6Options = [new(1, new byte[] { 0xAB, 0xCD })];

    /// <summary>Answer data of the measured DNS response.</summary>
    private static readonly byte[] _Rdata = [192, 0, 2, 1];

    /// <summary>
    /// Every <see cref="IBufferWriter{T}"/> twin of the application payload builders allocates 0 bytes once the writer
    /// buffer has grown: a ClientHello with SNI, ALPN and supported_versions is composed from reused writers into a
    /// record, and every other writer appends once. The smallest of three rounds counts (allocation counter rule).
    /// </summary>
    [Test]
    public async Task ApplicationPayloadWritersAllocateZeroBytesAfterWarmup()
    {
        ArrayBufferWriter<byte> extensions = new(1024);
        ArrayBufferWriter<byte> body = new(1024);
        ArrayBufferWriter<byte> output = new(4096);
        int written = _WriteApplicationPayloads(extensions, body, output);

        long smallest = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            _WriteApplicationPayloads(extensions, body, output);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(written).IsGreaterThan(400);
        await Assert.That(smallest).IsEqualTo(0L);
    }

    /// <summary>
    /// Resets the writers and runs every application writer twin once; returns the output byte count. Synchronous on
    /// purpose: no await between the counter reads.
    /// </summary>
    /// <param name="extensions">Scratch for the ClientHello extensions.</param>
    /// <param name="body">Scratch for the ClientHello body and the handshake message.</param>
    /// <param name="output">Destination of every complete message.</param>
    /// <returns>The bytes written to <paramref name="output"/>.</returns>
    private static int _WriteApplicationPayloads(
        ArrayBufferWriter<byte> extensions, ArrayBufferWriter<byte> body, ArrayBufferWriter<byte> output)
    {
        extensions.ResetWrittenCount();
        body.ResetWrittenCount();
        output.ResetWrittenCount();

        // TLS: extensions -> ClientHello body -> handshake message -> record, each from the previous writer's span.
        FB.TlsRecordLayer.WriteSniExtension(extensions, "www.example.com");
        FB.TlsRecordLayer.WriteAlpnExtension(extensions, "h2", "http/1.1");
        FB.TlsRecordLayer.WriteSupportedVersionsExtension(extensions, FB.TlsRecordLayer.Tls13, FB.TlsRecordLayer.Tls12);
        FB.TlsRecordLayer.WriteExtension(extensions, FB.TlsExtensionType.KeyShare, _Rdata);
        FB.TlsRecordLayer.WriteClientHelloBody(body, FB.TlsRecordLayer.Tls12, _Random32, [], _Ciphers, [0], extensions
            .WrittenSpan);
        int helloLength = body.WrittenCount;
        FB.TlsRecordLayer.WriteHandshakeMessage(body, FB.TlsHandshakeType.ClientHello, body.WrittenSpan[..helloLength]);
        FB.TlsRecordLayer.WriteRecord(output, FB.TlsContentType.Handshake, FB.TlsRecordLayer.Tls12, body.WrittenSpan[
            helloLength..]);
        FB.TlsRecordLayer.WriteServerHelloBody(output, FB.TlsRecordLayer.Tls12, _Random32, [], 0x1301, 0, []);
        FB.DtlsRecordLayer.WriteHandshakeMessage(output, FB.TlsHandshakeType.ClientHello, 1, _Rdata);
        FB.DtlsRecordLayer.WriteRecord(output, FB.TlsContentType.Handshake, FB.DtlsRecordLayer.Dtls12, 1, 2, _Rdata);

        // DNS.
        FB.DnsLayer.WriteQuery(output, 1, "www.example.com", FB.DnsLayer.DnsType.A);
        FB.DnsLayer.WriteResponseSingleRR(output, 1, "www.example.com", FB.DnsLayer.DnsType.A, _Rdata, 300);
        FB.DnsLayer.WriteName(output, "mail.example.com.");
        FB.DnsLayer.WriteNamePointer(output, 12);
        FB.DnsLayer.WriteMxRdata(output, 10, "mx.example.com");
        FB.DnsLayer.WriteSrvRdata(output, 1, 2, 5060, "sip.example.com");
        FB.DnsLayer.WriteTxtRdata(output, "v=spf1", "-all");

        // DHCP.
        FB.DhcpV4Layer.WriteMessage(output, 1, 0x12345678, _DhcpV4Options);
        FB.DhcpV6Layer.WriteMessage(output, 1, 0x00ABCDEF, _DhcpV6Options);

        // HTTP/2.
        FB.Http2Layer.WriteFrame(output, FB.Http2FrameType.Data, 0, 1, _Rdata);
        FB.Http2Layer.WriteSettingsBody(output, ((ushort)3, 100u), ((ushort)4, 65535u));
        FB.Http2Layer.WritePingBody(output, 42);
        FB.Http2Layer.WriteWindowUpdateBody(output, 0x10000);
        FB.Http2Layer.WriteRstStreamBody(output, 8);
        FB.Http2Layer.WriteGoawayBody(output, 7, 0, _Rdata);
        FB.Http2Layer.WriteHpackIndexed(output, 2);
        return output.WrittenCount;
    }

    /// <summary>
    /// A composite <c>Build…</c> helper allocates only the array it returns or wraps: the bytes allocated are at most
    /// the
    /// result length plus one array header and padding (32 bytes), so an intermediate name, body or params array would
    /// exceed the bound. Each case runs once to warm up; the smallest of three rounds counts.
    /// </summary>
    /// <param name="name">Helper under test, for the test name.</param>
    /// <param name="build">Builds once and returns the result length.</param>
    [Test]
    [MethodDataSource(nameof(BuildHelpers))]
    public async Task BuildHelpersAllocateOnlyTheReturnedArray(string name, Func<int> build)
    {
        int length = build();

        long smallest = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            build();
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        await Assert.That(name).IsNotEmpty();
        await Assert.That(smallest).IsLessThanOrEqualTo(length + 32L);
    }

    /// <summary>
    /// Composite build helpers whose result is assembled from intermediate parts (name, body, parameters); each must
    /// allocate only its returned array.
    /// </summary>
    /// <returns>The helper name and a call that returns its result length.</returns>
    public static IEnumerable<Func<(string, Func<int>)>> BuildHelpers()
    {
        yield return static () => ("DnsLayer.EncodeName", static () => FB.DnsLayer.EncodeName("mail.example.com.").Length);
        yield return static () => ("DnsLayer.BuildQuery", static () => FB.DnsLayer.BuildQuery(1, "www.example.com", 1).HeaderSize);
        yield return static () => ("DnsLayer.BuildResponseSingleRR",
            static () => FB.DnsLayer.BuildResponseSingleRR(1, "www.example.com", 1, _Rdata, 300).HeaderSize);
        yield return static () => ("DnsLayer.BuildMxRdata", static () => FB.DnsLayer.BuildMxRdata(10, "mx.example.com").Length);
        yield return static () => ("DnsLayer.BuildSrvRdata", static () => FB.DnsLayer.BuildSrvRdata(1, 2, 3, "sip.example.com").Length);
        yield return static () => ("TlsRecordLayer.BuildClientHelloBody",
            static () => FB.TlsRecordLayer.BuildClientHelloBody(FB.TlsRecordLayer.Tls12, _Random32, [], _Ciphers, [0],
                _Rdata).Length);
        yield return static () => ("TlsRecordLayer.BuildSniExtensionBody", static () => FB.TlsRecordLayer.BuildSniExtensionBody("www.example.com").Length);
        yield return static () => ("DhcpV4Layer", static () => new FB.DhcpV4Layer(1, 0x12345678, _DhcpV4Options).HeaderSize);
        yield return static () => ("DhcpV6Layer", static () => new FB.DhcpV6Layer(1, 0x00ABCDEF, _DhcpV6Options).HeaderSize);
        yield return static () => ("Http2Layer.BuildFrame", static () => FB.Http2Layer.BuildFrame(0, 0, 1, _Rdata).HeaderSize);
    }

    #endregion

    #region Allocation measurement

    /// <summary>Same measurement as <see cref="_MeasureEmit"/> for packets of an open session.</summary>
    /// <typeparam name="TStack">Cons-list of the session.</typeparam>
    /// <param name="session">Open session; its counters advance by <paramref name="warmup"/> +
    /// <paramref name="measured"/> packets.</param>
    /// <param name="payload">Payload of every packet.</param>
    /// <param name="buffer">Destination of every frame; large enough for one frame.</param>
    /// <param name="warmup">Packets built before the counter is read.</param>
    /// <param name="measured">Packets built between the two counter reads.</param>
    /// <returns>Bytes the calling thread allocated during the measured packets.</returns>
    private static long _MeasureSession<TStack>(
        FB.Session<TStack, FB.NoTrailer, FB.NoInterceptor> session, byte[] payload, byte[] buffer, int warmup,
            int measured)
        where TStack : struct, FB.IStackNode
    {
        _EmitPackets(session, payload, buffer, warmup);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _EmitPackets(session, payload, buffer, measured);
        long after = GC.GetAllocatedBytesForCurrentThread();
        return after - before;
    }

    /// <summary>Builds <paramref name="count"/> packets of <paramref name="session"/>, each drained to its last
    /// frame.</summary>
    /// <typeparam name="TStack">Cons-list of the session.</typeparam>
    /// <param name="session">Open session.</param>
    /// <param name="payload">Payload of every packet.</param>
    /// <param name="buffer">Destination of every frame; the frames are discarded.</param>
    /// <param name="count">Number of packets.</param>
    private static void _EmitPackets<TStack>(FB.Session<TStack, FB.NoTrailer, FB.NoInterceptor> session, byte[] payload,
        byte[] buffer, int count)
        where TStack : struct, FB.IStackNode
    {
        for (int i = 0; i < count; i++)
        {
            using FB.StatefulFrameSequence<TStack, FB.NoTrailer, FB.NoInterceptor> seq = session.NextPacket(payload);
            while (seq.MoveNext(buffer, out _))
            {
            }
        }
    }

    /// <summary>
    /// Emits <paramref name="warmup"/> builds (JIT tiering, first-call statics, pooled
    /// scratch growth), then returns the bytes the calling thread allocated during
    /// <paramref name="measured"/> further builds.  Synchronous on purpose: no await
    /// between the two counter reads, so the work stays on one thread.
    /// </summary>
    /// <param name="stack">Created stack under test.</param>
    /// <param name="payload">Payload of every build.</param>
    /// <param name="buffer">Destination of every frame; large enough for one frame or fragment.</param>
    /// <param name="warmup">Builds run before the counter is read.</param>
    /// <param name="measured">Builds run between the two counter reads.</param>
    /// <returns>Bytes the calling thread allocated during the measured builds.</returns>
    private static long _MeasureEmit(
        in FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack, byte[] payload, byte[] buffer, int warmup,
            int measured)
    {
        _Emit(in stack, payload, buffer, warmup);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _Emit(in stack, payload, buffer, measured);
        long after = GC.GetAllocatedBytesForCurrentThread();
        return after - before;
    }

    /// <summary>Runs one build of <paramref name="payload"/> to its end and returns its final status.</summary>
    /// <param name="stack">Created stack under test.</param>
    /// <param name="payload">Payload of the build.</param>
    /// <param name="buffer">Destination of every frame; the frames are discarded.</param>
    /// <returns>The sequence status after the last <c>MoveNext</c>.</returns>
    private static FB.BuildStatus _BuildOnce(
        in FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack, byte[] payload, byte[] buffer)
    {
        using FB.FrameSequence<UdpStack, FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
        while (seq.MoveNext(buffer, out _))
        {
        }

        return seq.Status;
    }

    /// <summary>Runs <paramref name="count"/> builds of <paramref name="payload"/>, each drained to its last
    /// frame.</summary>
    /// <typeparam name="TStack">Stateless cons-list of the created stack.</typeparam>
    /// <param name="stack">Created stack under test.</param>
    /// <param name="payload">Payload of every build.</param>
    /// <param name="buffer">Destination of every frame; the frames are discarded.</param>
    /// <param name="count">Number of builds.</param>
    private static void _Emit<TStack>(
        in FB.CreatedStack<TStack, FB.NoTrailer, FB.NoInterceptor> stack, ReadOnlySpan<byte> payload, Span<byte> buffer,
            int count)
        where TStack : struct, FB.IStackNode, FB.IStatelessStack
    {
        for (int i = 0; i < count; i++)
        {
            using FB.FrameSequence<TStack, FB.NoTrailer, FB.NoInterceptor> seq = stack.Build(payload);
            while (seq.MoveNext(buffer, out _))
            {
            }
        }
    }

    #endregion
}
