// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Smoke tests for the trailer and delegate-interceptor extensions
/// (concept §4.4 / §6.3).  Builds an Ethernet/IPv4/UDP frame with an
/// <see cref="EthernetFcs"/> trailer and verifies the FCS round-trip,
/// and exercises a <see cref="DelegateInterceptor"/> end-to-end.
/// </summary>
internal sealed class TrailerAndInterceptorSmokeTests
{
    #region Frame fixture

    /// <summary>Destination MAC of every test frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC of every test frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Four-byte UDP payload of every test frame; never mutated.</summary>
    private static readonly byte[] _Payload = [0xDE, 0xAD, 0xBE, 0xEF];

    #endregion

    #region Ethernet FCS trailer

    /// <summary>
    /// An Ethernet/IPv4/UDP stack with the <see cref="EthernetFcs"/> CRC-32 trailer writes header, payload and a
    /// 4-byte little-endian FCS that equals the reference CRC-32 over the preceding frame bytes.
    /// </summary>
    [Test]
    public async Task EthernetFcsAppendsValidCrc32()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002));
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.EthernetFcs,
            FB.NoInterceptor> stack = FB.FrameStack
                .Start(eth)
                .Then(ip)
                .Then(udp)
                .WithTrailer(FB.EthernetFcs.Crc32)
                .CreateWithFixedValues();

        // Total = 14 + 20 + 8 + payload + 4 (FCS).
        int expectedTotal = 14 + 20 + 8 + _Payload.Length + 4;
        byte[] frame = new byte[expectedTotal];
        int written = FrameTestHelpers.EmitOnceLength(in stack, _Payload, frame);

        await Assert.That(written).IsEqualTo(expectedTotal);

        // The CRC verifies to a fixed magic value (0xDEBB20E3) when computed
        // over (data || CRC), per the standard self-test property of CRC-32.
        // Equivalent: re-computing the CRC over the data and reading the FCS
        // back must match.
        ReadOnlySpan<byte> data = frame.AsSpan(0, written - 4);
        uint expectedCrc = FrameTestHelpers.ComputeReferenceCrc32(data);
        uint actualCrc = BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(written - 4, 4));
        await Assert.That(actualCrc).IsEqualTo(expectedCrc);
    }

    #endregion

    #region Delegate interceptor

    /// <summary>
    /// A <see cref="DelegateInterceptor"/> with both callbacks on a three-layer single-frame build receives one
    /// header callback per layer and one frame-complete callback with the full frame length.
    /// </summary>
    [Test]
    public async Task DelegateInterceptorReceivesFrameComplete()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002));
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));

        int written;
        int frameLen;
        int headerCount;

        unsafe
        {
            _LastFrameLength = -1;
            _HeaderCount = 0;

            FB.DelegateInterceptor interceptor = new(
                onHeader: &_OnHeaderStatic,
                onFrame: &_OnFrameStatic);

            FB.CreatedStack<
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
                FB.NoTrailer,
                FB.DelegateInterceptor> stack = FB.FrameStack
                    .Start(eth)
                    .Then(ip)
                    .Then(udp)
                    .CreateWithFixedValues(in interceptor);

            byte[] frame = new byte[14 + 20 + 8 + _Payload.Length];
            written = FrameTestHelpers.EmitOnceLength(in stack, _Payload, frame);
            frameLen = _LastFrameLength;
            headerCount = _HeaderCount;
        }

        await Assert.That(written).IsEqualTo(14 + 20 + 8 + _Payload.Length);
        await Assert.That(frameLen).IsEqualTo(written);
        // Three layers ⇒ three OnHeaderWritten invocations.
        await Assert.That(headerCount).IsEqualTo(3);
    }

    /// <summary>An interceptor without callbacks skips both hooks and leaves the frame identical to a stack without
    /// interceptor.</summary>
    [Test]
    public async Task DelegateInterceptorWithoutCallbacksBuildsTheSameFrame()
    {
        FB.EthernetLayer eth = new(_DstMac, _SrcMac);
        FB.IPv4Layer ip = new(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002));
        FB.UdpLayer udp = new(53, 53, FB.Auto.Explicit((ushort)0));
        byte[] withInterceptor = new byte[14 + 20 + 8 + _Payload.Length];
        byte[] withoutInterceptor = new byte[withInterceptor.Length];

        int written;
        unsafe
        {
            FB.DelegateInterceptor interceptor = new(onHeader: null, onFrame: null);
            FB.CreatedStack<
                FB.StatelessStack<FB.UdpLayer,
                    FB.StatelessStack<FB.IPv4Layer,
                        FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
                FB.NoTrailer,
                FB.DelegateInterceptor> stack = FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues(
                    in interceptor);
            written = FrameTestHelpers.EmitOnceLength(in stack, _Payload, withInterceptor);
        }

        FB.CreatedStack<
            FB.StatelessStack<FB.UdpLayer,
                FB.StatelessStack<FB.IPv4Layer,
                    FB.StatelessStack<FB.EthernetLayer, FB.StackEnd>>>,
            FB.NoTrailer,
            FB.NoInterceptor> plain = FB.FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues();
        int plainWritten = FrameTestHelpers.EmitOnceLength(in plain, _Payload, withoutInterceptor);

        await Assert.That(written).IsEqualTo(withInterceptor.Length);
        await Assert.That(plainWritten).IsEqualTo(written);
        await Assert.That(Convert.ToHexString(withInterceptor)).IsEqualTo(Convert.ToHexString(withoutInterceptor));
    }

    /// <summary>Last frame length captured by the static OnFrame callback.</summary>
    private static volatile int _LastFrameLength;

    /// <summary>Header callback invocation count.</summary>
    private static volatile int _HeaderCount;

    /// <summary>Static callback target; function pointers can only point to non-instance methods.</summary>
    private static void _OnFrameStatic(Span<byte> frame) => _LastFrameLength = frame.Length;

    /// <summary>Static callback target for OnHeaderWritten.</summary>
    private static void _OnHeaderStatic(Span<byte> header) => Interlocked.Increment(ref _HeaderCount);

    #endregion
}
