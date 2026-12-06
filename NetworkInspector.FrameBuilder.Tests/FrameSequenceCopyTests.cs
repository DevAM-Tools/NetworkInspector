// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

using AutoIdUdpStack = FB.Stack<FB.UdpLayer, FB.Stack<FB.IPv4LayerWithAutoIpId, FB.StatelessStack<FB.EthernetLayer,
    FB.StackEnd>>>;
using UdpStack = FB.StatelessStack<FB.UdpLayer, FB.StatelessStack<FB.IPv4Layer, FB.StatelessStack<FB.EthernetLayer,
    FB.StackEnd>>>;

/// <summary>
/// By-value copies of a fragmenting <see cref="FB.FrameSequence{TStack,TTrailer,TInterceptor}"/> or
/// <see cref="FB.StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/> share the per-thread scratch
/// reservation.  These tests prove that the reservation is released once per lease: a stale copy neither frees a
/// buffer a later build holds nor emits from it.
/// </summary>
/// <remarks>
/// The scenarios run in synchronous helpers, so every sequence (a <c>ref struct</c>) and the thread-static
/// scratch stay on one thread.
/// </remarks>
internal sealed class FrameSequenceCopyTests
{
    #region Fixtures

    /// <summary>Destination MAC address of every frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x10, 0x20, 0x30, 0x40, 0x50, 0x60]);

    /// <summary>Source MAC address of every frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x11, 0x22, 0x33, 0x44, 0x55, 0x66]);

    /// <summary>Source IPv4 address (10.0.0.1) of every frame.</summary>
    private static readonly IPv4Address _SrcIp4 = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination IPv4 address (10.0.0.2) of every frame.</summary>
    private static readonly IPv4Address _DstIp4 = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Frame budget that splits a 3,000-byte UDP payload into three IPv4 fragments.</summary>
    private const int _Mtu = 1500;

    /// <summary>Builds the fragmenting Ethernet / IPv4 (DF clear) / UDP stack.</summary>
    private static FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> _FragmentingStack()
        => FB.FrameStack.Start(new FB.EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _Mtu))
            .Then(new FB.IPv4Layer(_SrcIp4, _DstIp4, dontFragment: false))
            .Then(new FB.UdpLayer(1, 2))
            .CreateWithFixedValues();

    /// <summary>
    /// A 3,000-byte payload filled with <paramref name="fill"/>, so frames of different builds differ.
    /// </summary>
    private static byte[] _Payload(byte fill)
    {
        byte[] payload = new byte[3000];
        payload.AsSpan().Fill(fill);
        return payload;
    }

    #endregion

    #region Double release

    /// <summary>
    /// A fragmenting build A is copied and the copy disposed (lease ended); build C then takes the pooled scratch;
    /// disposing A afterwards must not free C's scratch, so a further build D gets a private buffer and C's later
    /// fragments are exactly those of a clean build of C's payload.
    /// </summary>
    [Test]
    public async Task DisposingCopyAndOriginalReleasesScratchOnce()
    {
        FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack = _FragmentingStack();
        byte[] payloadC = _Payload(0xCC);
        List<byte[]> expected = FrameTestHelpers.CollectFrames(in stack, payloadC, _Mtu);

        List<byte[]> actual = _InterleaveAfterStaleDispose(in stack, _Payload(0xAA), payloadC, _Payload(0xDD));

        await Assert.That(actual.Count).IsEqualTo(3);
        for (int i = 0; i < expected.Count; i++)
        {
            await Assert.That(actual[i].AsSpan().SequenceEqual(expected[i])).IsTrue();
        }
    }

    /// <summary>
    /// Runs the scenario of <see cref="DisposingCopyAndOriginalReleasesScratchOnce"/> and returns the frames of C.
    /// </summary>
    private static List<byte[]> _InterleaveAfterStaleDispose(
        in FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack,
        byte[] payloadA,
        byte[] payloadC,
        byte[] payloadD)
    {
        byte[] buffer = new byte[_Mtu];
        List<byte[]> framesC = [];

        // A holds the pooled scratch; its copy ends the lease.
        FB.FrameSequence<UdpStack, FB.NoTrailer, FB.NoInterceptor> a = stack.Build(payloadA);
        _ = a.MoveNext(buffer, out _);
        FB.FrameSequence<UdpStack, FB.NoTrailer, FB.NoInterceptor> copy = a;
        copy.Dispose();

        // C rents the pooled scratch and emits its first fragment.
        using FB.FrameSequence<UdpStack, FB.NoTrailer, FB.NoInterceptor> c = stack.Build(payloadC);
        _ = c.MoveNext(buffer, out int written);
        framesC.Add(buffer.AsSpan(0, written).ToArray());

        // The stale original must not free C's lease; D must therefore build into a private buffer.
        a.Dispose();
        _ = FrameTestHelpers.CollectFrames(in stack, payloadD, _Mtu);

        while (c.MoveNext(buffer, out written))
        {
            framesC.Add(buffer.AsSpan(0, written).ToArray());
        }

        return framesC;
    }

    #endregion

    #region Stale copy emission

    /// <summary>
    /// After a copy ended the lease (by <c>Dispose</c> or by draining to the last fragment), <c>MoveNext</c> on the
    /// original throws <see cref="InvalidOperationException"/> instead of emitting from the released scratch, and a
    /// later <c>Dispose</c> of the original is a no-op.
    /// </summary>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StaleCopyMoveNextThrows(bool drainCopy)
    {
        FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack = _FragmentingStack();

        (string? message, bool disposeThrew) = _MoveNextOnStaleCopy(in stack, _Payload(0x11), drainCopy);

        await Assert.That(message).Contains("stale copy");
        await Assert.That(disposeThrew).IsFalse();
    }

    /// <summary>
    /// Returns the message of the stale <c>MoveNext</c> exception (null when none) and whether Dispose threw.
    /// </summary>
    private static (string? Message, bool DisposeThrew) _MoveNextOnStaleCopy(
        in FB.CreatedStack<UdpStack, FB.NoTrailer, FB.NoInterceptor> stack, byte[] payload, bool drainCopy)
    {
        byte[] buffer = new byte[_Mtu];
        FB.FrameSequence<UdpStack, FB.NoTrailer, FB.NoInterceptor> original = stack.Build(payload);
        _ = original.MoveNext(buffer, out _);
        FB.FrameSequence<UdpStack, FB.NoTrailer, FB.NoInterceptor> copy = original;
        if (drainCopy)
        {
            while (copy.MoveNext(buffer, out _))
            {
            }
        }
        else
        {
            copy.Dispose();
        }

        string? message = null;
        try
        {
            _ = original.MoveNext(buffer, out _);
        }
        catch (InvalidOperationException error)
        {
            message = error.Message;
        }

        bool disposeThrew = false;
        try
        {
            original.Dispose();
        }
        catch (InvalidOperationException)
        {
            disposeThrew = true;
        }

        return (message, disposeThrew);
    }

    /// <summary>
    /// The stateful sequence shares the engine: a stale copy of a fragmenting session packet throws on
    /// <c>MoveNext</c>, and the session's next packet builds normally afterwards (the lease is free).
    /// </summary>
    [Test]
    public async Task StaleStatefulCopyMoveNextThrows()
    {
        FB.StatefulCreatedStack<AutoIdUdpStack, FB.NoTrailer, FB.NoInterceptor> stack =
            FB.StatefulFrameStack.CreateForSession(
                FB.FrameStack.Start(new FB.EthernetLayer(_DstMac, _SrcMac, maxFrameSize: _Mtu))
                    .Then(new FB.IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4, initialIdentification: 1, dontFragment: false))
                    .Then(new FB.UdpLayer(1, 2)));
        using FB.Session<AutoIdUdpStack, FB.NoTrailer, FB.NoInterceptor> session = stack.OpenSession();

        (bool threw, int nextFrames) = _StaleStatefulCopy(session, _Payload(0x22));

        await Assert.That(threw).IsTrue();
        await Assert.That(nextFrames).IsEqualTo(3);
    }

    /// <summary>
    /// Copies a fragmenting session packet mid-way, disposes the copy, drives the original, then builds again.
    /// </summary>
    private static (bool Threw, int NextFrames) _StaleStatefulCopy(
        FB.Session<AutoIdUdpStack, FB.NoTrailer, FB.NoInterceptor> session, byte[] payload)
    {
        byte[] buffer = new byte[_Mtu];
        bool threw = false;
        {
            FB.StatefulFrameSequence<AutoIdUdpStack, FB.NoTrailer, FB.NoInterceptor> original =
                session.NextPacket(payload);
            _ = original.MoveNext(buffer, out _);
            FB.StatefulFrameSequence<AutoIdUdpStack, FB.NoTrailer, FB.NoInterceptor> copy = original;
            copy.Dispose();
            try
            {
                _ = original.MoveNext(buffer, out _);
            }
            catch (InvalidOperationException)
            {
                threw = true;
            }
        }

        int nextFrames = 0;
        using FB.StatefulFrameSequence<AutoIdUdpStack, FB.NoTrailer, FB.NoInterceptor> next =
            session.NextPacket(payload);
        while (next.MoveNext(buffer, out _))
        {
            nextFrames++;
        }

        return (threw, nextFrames);
    }

    #endregion
}
