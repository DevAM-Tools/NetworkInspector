// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Pins what <c>new T()</c> and <c>default(T)</c> produce for the public value types whose zero-initialized
/// form could otherwise throw or emit wrong wire bytes: option records read back their documented defaults, layers
/// with a parameterless constructor emit their protocol defaults, and layers that cannot be valid when
/// zero-initialized fail the build through <see cref="BuildStatus"/> instead of throwing.
/// </summary>
internal sealed class DefaultConstructionTests
{
    #region Shared fixtures

    /// <summary>Destination MAC of the carrier frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC of the carrier frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>
    /// Builds the first frame of <paramref name="stack"/> and reports whether it was written and the status.
    /// </summary>
    /// <typeparam name="TStack">Stateless cons-list of the stack.</typeparam>
    /// <param name="stack">Stack to build.</param>
    /// <param name="payload">Payload appended after the innermost layer.</param>
    /// <returns>Whether a frame was written, and the build status.</returns>
    private static (bool Wrote, BuildStatus Status) _BuildFirst<TStack>(
        CreatedStack<TStack, NoTrailer, NoInterceptor> stack, ReadOnlySpan<byte> payload)
        where TStack : struct, IStackNode, IStatelessStack
    {
        byte[] buffer = new byte[stack.HeaderSize + payload.Length];
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build(payload);
        bool wrote = sequence.MoveNext(buffer, out _);
        return (wrote, sequence.Status);
    }

    /// <summary>Writes the header of <paramref name="layer"/> into a buffer of its header size.</summary>
    /// <typeparam name="TLayer">Layer type.</typeparam>
    /// <param name="layer">Layer to write.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] _Header<TLayer>(TLayer layer)
        where TLayer : struct, IStatelessLayer
    {
        byte[] buffer = new byte[layer.HeaderSize];
        layer.WriteHeader(buffer);
        return buffer;
    }

    #endregion

    #region TcpConnectionOptions

    /// <summary><c>new()</c> reads back the documented defaults.</summary>
    [Test]
    public async Task TcpConnectionOptionsNewReadsDocumentedDefaults()
    {
        TcpConnectionOptions options = new();

        await Assert.That(options.ClientIsn).IsEqualTo(1000u);
        await Assert.That(options.ServerIsn).IsEqualTo(9000u);
        await Assert.That(options.Mss).IsEqualTo((ushort)1460);
        await Assert.That(options.WindowSize).IsEqualTo((ushort)65535);
    }

    /// <summary><c>default</c> reads back the documented defaults and equals <c>new()</c>.</summary>
    [Test]
    public async Task TcpConnectionOptionsDefaultEqualsNew()
    {
        TcpConnectionOptions options = default;

        await Assert.That(options.Mss).IsEqualTo((ushort)1460);
        await Assert.That(options.WindowSize).IsEqualTo((ushort)65535);
        await Assert.That(options.ClientIsn).IsEqualTo(1000u);
        await Assert.That(options.ServerIsn).IsEqualTo(9000u);
        TcpConnectionOptions created = new();
        await Assert.That(options).IsEqualTo(created);
    }

    /// <summary>
    /// Explicit values, including 0 and the maximum, read back unchanged through constructor and <c>with</c>.
    /// </summary>
    [Test]
    public async Task TcpConnectionOptionsExplicitValuesReadBackUnchanged()
    {
        TcpConnectionOptions zeros = new(ClientIsn: 0, ServerIsn: 0, Mss: 0, WindowSize: 0);
        TcpConnectionOptions maxima = zeros with
        {
            ClientIsn = uint.MaxValue,
            ServerIsn = uint.MaxValue,
            Mss = ushort.MaxValue,
            WindowSize = ushort.MaxValue,
        };

        await Assert.That(zeros.ClientIsn).IsEqualTo(0u);
        await Assert.That(zeros.ServerIsn).IsEqualTo(0u);
        await Assert.That(zeros.Mss).IsEqualTo((ushort)0);
        await Assert.That(zeros.WindowSize).IsEqualTo((ushort)0);
        await Assert.That(maxima.ClientIsn).IsEqualTo(uint.MaxValue);
        await Assert.That(maxima.ServerIsn).IsEqualTo(uint.MaxValue);
        await Assert.That(maxima.Mss).IsEqualTo(ushort.MaxValue);
        await Assert.That(maxima.WindowSize).IsEqualTo(ushort.MaxValue);
    }

    #endregion

    #region WebSocketFrameOptions

    /// <summary>Encodes a ping with <paramref name="options"/> and returns byte 0 (FIN, RSV, opcode).</summary>
    /// <param name="options">Frame options to encode with.</param>
    /// <returns>The first frame byte.</returns>
    private static byte _PingByte0(WebSocketFrameOptions options)
    {
        ArrayBufferWriter<byte> writer = new();
        new WebSocketLayer(new byte[] { 0x01 }, WebSocketOpcode.Ping, options).WriteStream(writer);
        return writer.WrittenSpan[0];
    }

    /// <summary><c>new()</c> and <c>default</c> both set FIN, so a control frame is valid (RFC 6455 §5.5).</summary>
    [Test]
    public async Task WebSocketFrameOptionsNewAndDefaultSetFin()
    {
        WebSocketFrameOptions created = new();
        WebSocketFrameOptions zeroed = default;

        await Assert.That(created.Fin).IsTrue();
        await Assert.That(zeroed.Fin).IsTrue();
        await Assert.That(_PingByte0(created)).IsEqualTo((byte)0x89);
        await Assert.That(_PingByte0(zeroed)).IsEqualTo((byte)0x89);
    }

    /// <summary>The omitted options argument of <see cref="WebSocketLayer"/> sets FIN.</summary>
    [Test]
    public async Task WebSocketLayerOmittedOptionsSetsFin()
    {
        ArrayBufferWriter<byte> writer = new();

        new WebSocketLayer(new byte[] { 0x01 }, WebSocketOpcode.Ping).WriteStream(writer);

        await Assert.That(writer.WrittenSpan[0]).IsEqualTo((byte)0x89);
    }

    /// <summary>
    /// An explicit <c>Fin: false</c> still clears FIN. A ping without FIN breaks RFC 6455 §5.5, so the frame is built
    /// with the malformed-control-frame opt-in.
    /// </summary>
    [Test]
    public async Task WebSocketFrameOptionsExplicitFinFalseClearsFin()
    {
        WebSocketFrameOptions options = new(Fin: false);
        WebSocketFrameOptions viaWith = default(WebSocketFrameOptions) with { Fin = false };

        await Assert.That(options.Fin).IsFalse();
        await Assert.That(viaWith.Fin).IsFalse();
        await Assert.That(_PingByte0(options with { AllowMalformedControlFrame = true })).IsEqualTo((byte)0x09);
    }

    #endregion

    #region ICMP layers

    /// <summary><c>new IcmpV4EchoLayer()</c> emits an Echo Request (type 8) with identifier 1 and sequence 1.</summary>
    [Test]
    public async Task IcmpV4EchoNewEmitsEchoRequest()
    {
        IcmpV4EchoLayer layer = new();
        byte[] header = _Header(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("0800000000010001");
    }

    /// <summary><c>default(IcmpV4EchoLayer)</c> stays all-zero (type 0, Echo Reply), as documented.</summary>
    [Test]
    public async Task IcmpV4EchoDefaultIsAllZero()
    {
        byte[] header = _Header(default(IcmpV4EchoLayer));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("0000000000000000");
    }

    /// <summary>
    /// <c>new IcmpV6EchoLayer()</c> emits an Echo Request (type 128) with identifier 1 and sequence 1.
    /// </summary>
    [Test]
    public async Task IcmpV6EchoNewEmitsEchoRequest()
    {
        IcmpV6EchoLayer layer = new();
        byte[] header = _Header(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8000000000010001");
    }

    /// <summary><c>default(IcmpV6EchoLayer)</c> stays all-zero, as documented.</summary>
    [Test]
    public async Task IcmpV6EchoDefaultIsAllZero()
    {
        byte[] header = _Header(default(IcmpV6EchoLayer));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("0000000000000000");
    }

    /// <summary>
    /// <c>new()</c> and <c>default</c> Router Solicitation both emit type 133 with zero reserved bytes.
    /// </summary>
    [Test]
    public async Task IcmpV6RouterSolicitationNewAndDefaultEmitType133()
    {
        const string expected = "8500000000000000";

        IcmpV6RouterSolicitationLayer created = new();
        await Assert.That(Convert.ToHexString(_Header(created))).IsEqualTo(expected);
        await Assert.That(Convert.ToHexString(_Header(default(IcmpV6RouterSolicitationLayer)))).IsEqualTo(expected);
    }

    /// <summary>
    /// <c>new IcmpV6RouterAdvertisementLayer()</c> emits type 134, Cur Hop Limit 64 and Router Lifetime 1800.
    /// </summary>
    [Test]
    public async Task IcmpV6RouterAdvertisementNewEmitsRfcDefaults()
    {
        IcmpV6RouterAdvertisementLayer layer = new();
        byte[] header = _Header(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8600000040000708" + "0000000000000000");
    }

    /// <summary><c>default(IcmpV6RouterAdvertisementLayer)</c> keeps type 134 and zero fields, as documented.</summary>
    [Test]
    public async Task IcmpV6RouterAdvertisementDefaultKeepsTypeAndZeroFields()
    {
        byte[] header = _Header(default(IcmpV6RouterAdvertisementLayer));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("8600000000000000" + "0000000000000000");
    }

    #endregion

    #region Linux cooked capture layers

    /// <summary><c>new LinuxSllLayer()</c> emits hatype 1 (Ethernet), halen 0 and an empty address.</summary>
    [Test]
    public async Task LinuxSllNewEmitsEthernetHaType()
    {
        LinuxSllLayer layer = new();
        byte[] header = _Header(layer);

        await Assert.That(Convert.ToHexString(header)).IsEqualTo("000000010000" + "0000000000000000" + "0000");
    }

    /// <summary><c>default(LinuxSllLayer)</c> stays all-zero, as documented.</summary>
    [Test]
    public async Task LinuxSllDefaultIsAllZero()
    {
        byte[] header = _Header(default(LinuxSllLayer));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo(new string('0', 32));
    }

    /// <summary><c>new LinuxSll2Layer()</c> emits interface index 1, hatype 1 (Ethernet) and halen 0.</summary>
    [Test]
    public async Task LinuxSll2NewEmitsInterfaceIndexOneAndEthernetHaType()
    {
        LinuxSll2Layer layer = new();
        byte[] header = _Header(layer);

        // EtherType, reserved, interface index, hatype, pkttype, halen, address.
        await Assert.That(Convert.ToHexString(header))
            .IsEqualTo("0000" + "0000" + "00000001" + "0001" + "00" + "00" + "0000000000000000");
    }

    /// <summary><c>default(LinuxSll2Layer)</c> stays all-zero, as documented.</summary>
    [Test]
    public async Task LinuxSll2DefaultIsAllZero()
    {
        byte[] header = _Header(default(LinuxSll2Layer));

        await Assert.That(Convert.ToHexString(header)).IsEqualTo(new string('0', 40));
    }

    #endregion

    #region PDU-Transport layers

    /// <summary>
    /// A zero-initialized <see cref="PduTransportLayer"/> fails the build with InvalidLayerState instead of throwing.
    /// </summary>
    [Test]
    public async Task PduTransportDefaultFailsBuildWithInvalidLayerState()
    {
        (bool wrote, BuildStatus status) = _BuildFirst(
            FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002)))
                .Then(new UdpLayer(1234, 80))
                .Then(default(PduTransportLayer))
                .CreateWithFixedValues(),
            [0x01, 0x02]);

        await Assert.That(wrote).IsFalse();
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    /// <summary>
    /// A zero-initialized <see cref="PduTransportMultiLayer"/> fails the build with InvalidLayerState instead of
    /// throwing.
    /// </summary>
    [Test]
    public async Task PduTransportMultiDefaultFailsBuildWithInvalidLayerState()
    {
        PduTransportMultiLayer multi = default;

        (bool wrote, BuildStatus status) = _BuildFirst(
            FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002)))
                .Then(new UdpLayer(1234, 80))
                .Then(multi)
                .CreateWithFixedValues(),
            ReadOnlySpan<byte>.Empty);

        await Assert.That(multi.SlotCount).IsEqualTo(0);
        await Assert.That(wrote).IsFalse();
        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    #endregion

    #region SocketCAN FD and XL layers

    /// <summary><c>new()</c> and <c>default</c> CAN FD layers still carry the mandatory FDF flag.</summary>
    [Test]
    public async Task SocketCanFdNewAndDefaultSetFdfFlag()
    {
        SocketCanFdLayer layer = new();
        byte[] created = _Header(layer);
        byte[] zeroed = _Header(default(SocketCanFdLayer));

        await Assert.That(created[5]).IsEqualTo(SocketCanFdLayer.FdfFlag);
        await Assert.That(zeroed[5]).IsEqualTo(SocketCanFdLayer.FdfFlag);
        await Assert.That(zeroed.Where(static (_, index) => index != 5).All(static b => b == 0)).IsTrue();
    }

    /// <summary><c>new()</c> and <c>default</c> CAN XL layers still carry the mandatory XLF flag.</summary>
    [Test]
    public async Task SocketCanXlNewAndDefaultSetXlfFlag()
    {
        SocketCanXlLayer layer = new();
        byte[] created = _Header(layer);
        byte[] zeroed = _Header(default(SocketCanXlLayer));

        await Assert.That(created[4]).IsEqualTo(SocketCanXlLayer.XlfFlag);
        await Assert.That(zeroed[4]).IsEqualTo(SocketCanXlLayer.XlfFlag);
        await Assert.That(zeroed.Where(static (_, index) => index != 4).All(static b => b == 0)).IsTrue();
    }

    #endregion
}
