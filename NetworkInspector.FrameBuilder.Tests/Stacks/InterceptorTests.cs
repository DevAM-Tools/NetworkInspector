// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Stacks;

/// <summary>
/// Tests for <see cref="IFrameInterceptor"/> — verifying that interceptors
/// can inspect and modify frame bytes after fixups.
/// </summary>
internal sealed class InterceptorTests
{
    #region Shared frame inputs and test interceptors

    /// <summary>Ethernet destination address of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Ethernet source address of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Four-byte TCP payload; never mutated.</summary>
    private static readonly byte[] _Payload = [0xDE, 0xAD, 0xBE, 0xEF];

    /// <summary>Interceptor that captures the complete frame bytes into a list via
    /// <see cref="IFrameInterceptor.OnFrameComplete"/>.</summary>
    private struct CaptureInterceptor : IFrameInterceptor
    {
        /// <summary>Caller-owned list that receives one copy per completed frame; shared by every copy of the
        /// struct.</summary>
        private readonly List<byte[]> _Frames;

        /// <summary>Creates an interceptor that appends every completed frame to <paramref name="frames"/>.</summary>
        /// <param name="frames">List that receives a copy of each completed frame.</param>
        internal CaptureInterceptor(List<byte[]> frames)
        {
            _Frames = frames;
        }

        /// <summary>Ignores per-header callbacks; this interceptor only records completed frames.</summary>
        /// <typeparam name="TLayer">Layer type whose header was written.</typeparam>
        /// <param name="layer">Ignored.</param>
        /// <param name="headerSlice">Ignored.</param>
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
        {
        }

        /// <summary>Appends a copy of <paramref name="frame"/> to the capture list.</summary>
        /// <param name="frame">The complete frame.</param>
        public void OnFrameComplete(scoped Span<byte> frame)
            => _Frames.Add(frame.ToArray());
    }

    /// <summary>
    /// Interceptor that corrupts the TCP checksum field in <see cref="IFrameInterceptor.OnFrameComplete"/>,
    /// after all post-fix passes have written the valid checksum.
    /// Assumes an Ethernet + IPv4 + TCP stack layout.
    /// </summary>
    private struct CorruptTcpChecksumInterceptor : IFrameInterceptor
    {
        /// <summary>Ignores per-header callbacks; the corruption runs on the finished frame.</summary>
        /// <typeparam name="TLayer">Layer type whose header was written.</typeparam>
        /// <param name="layer">Ignored.</param>
        /// <param name="headerSlice">Ignored.</param>
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
        {
        }

        /// <summary>Overwrites the TCP checksum with 0xDEAD when the frame is long enough to hold it.</summary>
        /// <param name="frame">The complete Ethernet/IPv4/TCP frame; changed in place.</param>
        public void OnFrameComplete(scoped Span<byte> frame)
        {
            // TCP checksum occupies bytes [16..17] within the TCP header.
            // For an Ethernet+IPv4+TCP stack, the TCP header begins at WireSizes.Ethernet + WireSizes.IPv4.
            int tcpChecksumOffset = WireSizes.Ethernet + WireSizes.IPv4 + 16;
            if (frame.Length > tcpChecksumOffset + 1)
            {
                BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(tcpChecksumOffset, 2), 0xDEAD);
            }
        }
    }

    /// <summary>Captures per-layer header sizes and the total frame length reported by
    /// <see cref="IFrameInterceptor.OnFrameComplete"/>.</summary>
    private struct LayerSizeCapture : IFrameInterceptor
    {
        /// <summary>Header sizes, in outer-to-inner order, as reported by
        /// <see cref="IFrameInterceptor.OnHeaderWritten{TLayer}"/>.</summary>
        internal readonly List<int> HeaderSizes = [];

        /// <summary>One-element box holding the last completed frame length; 0 until a frame completes.</summary>
        /// <remarks>
        /// An array instead of a plain int keeps the value visible after the struct is copied when passed by value.
        /// </remarks>
        private readonly int[] _FrameCompleteSize = [0];

        /// <summary>Creates a capture with an empty header-size list and a frame length of 0.</summary>
        public LayerSizeCapture()
        {
        }

        /// <summary>Total frame length received in the last <see cref="IFrameInterceptor.OnFrameComplete"/>
        /// call.</summary>
        internal int FrameCompleteSize => _FrameCompleteSize[0];

        /// <summary>Records the length of <paramref name="headerSlice"/> in <see cref="HeaderSizes"/>.</summary>
        /// <typeparam name="TLayer">Layer type whose header was written.</typeparam>
        /// <param name="layer">Ignored.</param>
        /// <param name="headerSlice">The written header; its length is recorded.</param>
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
            => HeaderSizes.Add(headerSlice.Length);

        /// <summary>Records the length of the completed frame in <see cref="FrameCompleteSize"/>.</summary>
        /// <param name="frame">The complete frame.</param>
        public void OnFrameComplete(scoped Span<byte> frame)
            => _FrameCompleteSize[0] = frame.Length;
    }

    #endregion

    #region NoInterceptor produces same bytes

    /// <summary>A build with an explicit <see cref="NoInterceptor"/> writes the same bytes as a build without
    /// one.</summary>
    [Test]
    public async Task NoInterceptorProducesIdenticalBytesToDefaultBuild()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80, flags: TcpFlags.PshAck);

        // Build without interceptor
        byte[] expected = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().Build(_Payload).MoveNext(expected, out _);

        // Build with explicit NoInterceptor
        byte[] actual = new byte[expected.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues<FB.NoInterceptor>(new()).Build(_Payload)
            .MoveNext(actual, out _);

        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    #endregion

    #region CaptureInterceptor

    /// <summary>A single-frame build calls <c>OnFrameComplete</c> once with exactly the bytes written to the
    /// buffer.</summary>
    [Test]
    public async Task CaptureInterceptorCapturedBytesMatchFrame()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80, flags: TcpFlags.PshAck);

        List<byte[]> captured = [];
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues(new CaptureInterceptor(captured)).Build(
            _Payload).MoveNext(buf, out int len);

        await Assert.That(captured.Count).IsEqualTo(1);
        await Assert.That(captured[0].AsSpan().SequenceEqual(buf.AsSpan(0, len))).IsTrue();
    }

    #endregion

    #region Corrupt TCP checksum

    /// <summary>A change made in <c>OnFrameComplete</c> reaches the caller: the TCP checksum no longer
    /// verifies.</summary>
    [Test]
    public async Task CorruptTcpChecksumProducesBadChecksum()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80, flags: TcpFlags.PshAck);

        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues<CorruptTcpChecksumInterceptor>(new()).Build(
            _Payload).MoveNext(buf, out int total);

        // Verify the TCP checksum is now invalid
        int ipOffset = WireSizes.Ethernet;
        int tcpOffset = ipOffset + WireSizes.IPv4;
        ReadOnlySpan<byte> srcIp = buf.AsSpan(ipOffset + 12, 4);
        ReadOnlySpan<byte> dstIp = buf.AsSpan(ipOffset + 16, 4);

        ushort verification = ChecksumUtils.PseudoHeaderIPv4(
            srcIp, dstIp, IpProtocols.Tcp, buf.AsSpan(tcpOffset, total - tcpOffset));
        await Assert.That(verification).IsNotEqualTo((ushort)0);
    }

    #endregion

    #region Per-layer header callbacks

    /// <summary>
    /// A single-frame Ethernet/IPv4/TCP build calls <c>OnHeaderWritten</c> once per layer, outer first, with each
    /// header's size, then <c>OnFrameComplete</c> with the frame.
    /// </summary>
    [Test]
    public async Task InterceptorOnHeaderWrittenFiresForEachLayerWithCorrectHeaderSize()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002));
        TcpLayer tcp = new(1234, 80, flags: TcpFlags.PshAck);

        LayerSizeCapture capture = new();
        byte[] buf = new byte[eth.HeaderSize + ip.HeaderSize + tcp.HeaderSize + _Payload.Length];
        FB.FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues(capture).Build(_Payload).MoveNext(buf, out _);

        // OnHeaderWritten fires outer-to-inner: link → network → transport.
        await Assert.That(capture.HeaderSizes.Count).IsEqualTo(3);
        await Assert.That(capture.HeaderSizes[0]).IsEqualTo(WireSizes.Ethernet);
        await Assert.That(capture.HeaderSizes[1]).IsEqualTo(WireSizes.IPv4);
        await Assert.That(capture.HeaderSizes[2]).IsEqualTo(WireSizes.Tcp);
        // OnFrameComplete fires once with the complete frame.
        await Assert.That(capture.FrameCompleteSize).IsGreaterThan(0);
    }

    #endregion
}
