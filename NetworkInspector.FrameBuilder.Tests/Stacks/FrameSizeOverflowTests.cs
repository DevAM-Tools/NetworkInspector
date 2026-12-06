// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Stacks;

/// <summary>
/// Proves that frame-size arithmetic never wraps: the cons-list header sum is <c>checked</c>, and the
/// build engine sums the frame length in 64 bits, so an oversized frame fails with an error instead of
/// a negative length that passes every buffer check.
/// </summary>
/// <remarks>
/// A custom layer reports a huge header size and writes nothing, so no test allocates a buffer of that
/// size. Host effect: contained (in-process, a few hundred bytes).
/// </remarks>
internal sealed class FrameSizeOverflowTests
{
    #region Configuration and state

    /// <summary>Source address of the stateful IPv4 layer.</summary>
    private static readonly IPv4Address _SrcIp4 = new(0xC0A80101);

    /// <summary>Destination address of the stateful IPv4 layer.</summary>
    private static readonly IPv4Address _DstIp4 = new(0xC0A80102);

    #endregion

    #region Header sum

    /// <summary>A stateless header sum of exactly <see cref="int.MaxValue"/> is accepted.</summary>
    [Test]
    public async Task StatelessHeaderSumAtIntMaxValueIsAccepted()
    {
        StatelessStack<HugeHeaderLayer, StatelessStack<HugeHeaderLayer, StackEnd>> stack =
            FrameStack.Start(new HugeHeaderLayer(int.MaxValue - 1)).Then(new HugeHeaderLayer(1));

        await Assert.That(stack.TotalHeaderSize).IsEqualTo(int.MaxValue);
    }

    /// <summary>A stateless header sum one above <see cref="int.MaxValue"/> throws instead of wrapping.</summary>
    [Test]
    public async Task StatelessHeaderSumAboveIntMaxValueThrowsOverflow()
    {
        StatelessStack<HugeHeaderLayer, StatelessStack<HugeHeaderLayer, StackEnd>> stack =
            FrameStack.Start(new HugeHeaderLayer(int.MaxValue)).Then(new HugeHeaderLayer(1));

        await Assert.That(() => stack.TotalHeaderSize).Throws<OverflowException>();
    }

    /// <summary>A mixed (stateful) header sum of exactly <see cref="int.MaxValue"/> is accepted.</summary>
    [Test]
    public async Task StatefulHeaderSumAtIntMaxValueIsAccepted()
    {
        Stack<IPv4LayerWithAutoIpId, StatelessStack<HugeHeaderLayer, StackEnd>> stack =
            FrameStack.Start(new HugeHeaderLayer(int.MaxValue - WireSizes.IPv4))
                .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4, initialIdentification: 1));

        await Assert.That(stack.TotalHeaderSize).IsEqualTo(int.MaxValue);
    }

    /// <summary>A mixed (stateful) header sum one above <see cref="int.MaxValue"/> throws, never wraps.</summary>
    [Test]
    public async Task StatefulHeaderSumAboveIntMaxValueThrowsOverflow()
    {
        Stack<IPv4LayerWithAutoIpId, StatelessStack<HugeHeaderLayer, StackEnd>> stack =
            FrameStack.Start(new HugeHeaderLayer(int.MaxValue - WireSizes.IPv4 + 1))
                .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4, initialIdentification: 1));

        await Assert.That(() => stack.TotalHeaderSize).Throws<OverflowException>();
    }

    /// <summary>
    /// Creating a stateless stack whose header sum overflows succeeds; the overflow surfaces on the first
    /// <c>MoveNext</c>, where the frame sequence documents it.
    /// </summary>
    [Test]
    public async Task StatelessHeaderSumOverflowThrowsOnMoveNextNotOnCreate()
    {
        CreatedStack<StatelessStack<HugeHeaderLayer, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> stack =
            FrameStack.Start(new HugeHeaderLayer(int.MaxValue)).Then(new HugeHeaderLayer(1)).CreateWithFixedValues();

        await Assert.That(() => _MoveNextOnce(in stack)).Throws<OverflowException>();
    }

    /// <summary>
    /// Creating a stateful stack whose header sum overflows and opening a session on it succeed; the overflow surfaces
    /// on the first <c>MoveNext</c> of a packet.
    /// </summary>
    [Test]
    public async Task StatefulHeaderSumOverflowThrowsOnMoveNextNotOnCreate()
    {
        StatefulCreatedStack<Stack<IPv4LayerWithAutoIpId, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> stack =
            StatefulFrameStack.CreateForSession(FrameStack.Start(new HugeHeaderLayer(int.MaxValue - WireSizes.IPv4 + 1))
                .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4, initialIdentification: 1)));
        using Session<Stack<IPv4LayerWithAutoIpId, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> session =
            stack.OpenSession();

        await Assert.That(() => _MoveNextOnce(session)).Throws<OverflowException>();
    }

    /// <summary>Builds the first frame of <paramref name="stack"/> with an empty payload into a small buffer.</summary>
    /// <param name="stack">Created stack.</param>
    /// <returns>Whether a frame was written.</returns>
    private static bool _MoveNextOnce(
        in CreatedStack<StatelessStack<HugeHeaderLayer, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> stack)
    {
        using FrameSequence<StatelessStack<HugeHeaderLayer, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> sequence =
            stack.Build([]);
        return sequence.MoveNext(new byte[64], out _);
    }

    /// <summary>Builds the first frame of the next packet of <paramref name="session"/> into a small buffer.</summary>
    /// <param name="session">Open session.</param>
    /// <returns>Whether a frame was written.</returns>
    private static bool _MoveNextOnce(
        Session<Stack<IPv4LayerWithAutoIpId, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> session)
    {
        using StatefulFrameSequence<Stack<IPv4LayerWithAutoIpId, StatelessStack<HugeHeaderLayer, StackEnd>>, NoTrailer,
            NoInterceptor> sequence =
            session.NextPacket([]);
        return sequence.MoveNext(new byte[64], out _);
    }

    #endregion

    #region Frame length

    /// <summary>
    /// Headers of <c>int.MaxValue - 10</c> bytes plus a 100-byte payload exceed <see cref="Array.MaxLength"/>:
    /// the build reports <see cref="BuildStatus.BufferTooSmall"/> and writes nothing.  In 32-bit arithmetic
    /// the length would wrap negative and pass both the MTU and the buffer check.
    /// </summary>
    [Test]
    public async Task FrameLongerThanArrayMaxLengthReportsBufferTooSmall()
    {
        CreatedStack<StatelessStack<HugeHeaderLayer, StackEnd>, NoTrailer, NoInterceptor> stack =
            FrameStack.Start(new HugeHeaderLayer(int.MaxValue - 10)).CreateWithFixedValues();
        byte[] payload = new byte[100];
        byte[] buffer = new byte[64];
        bool wrote;
        int written;
        BuildStatus status;

        {
            using FrameSequence<StatelessStack<HugeHeaderLayer, StackEnd>, NoTrailer, NoInterceptor> sequence =
                stack.Build(payload);
            wrote = sequence.MoveNext(buffer, out written);
            status = sequence.Status;
        }

        await Assert.That(wrote).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(status).IsEqualTo(BuildStatus.BufferTooSmall);
    }

    #endregion

    #region Test layer

    /// <summary>
    /// Root or interior layer that reports <paramref name="headerSize"/> as its header size and writes
    /// nothing; it exists only to drive the size arithmetic.  It composes as a payload layer onto
    /// itself and carries an EtherType field so an IPv4 layer composes onto it.  Thread safety: immutable.
    /// </summary>
    /// <param name="headerSize">Header size in bytes the layer reports; any value.</param>
    private readonly struct HugeHeaderLayer(int headerSize)
        : IStatelessLayer, IRootLayer, IInteriorLayer, IPayloadLayer, IPseudoHeaderIndependent, IAcceptsLinkChild
    {
        /// <summary>The configured header size in bytes.</summary>
        public int HeaderSize => headerSize;

        /// <summary>EtherType namespace, so link children such as IPv4 compose onto this layer.</summary>
        public ProtocolNamespace ConsumedNamespace => ProtocolNamespace.EtherType;

        /// <summary>Patches nothing: the layer has no next-protocol bytes.</summary>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="nextProtocol">Unused value.</param>
        public void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol)
        {
            // No field to patch.
        }

        /// <summary>Writes nothing: the size tests never reach a write walk over this layer.</summary>
        /// <param name="dst">Unused header slice.</param>
        public void WriteHeader(scoped Span<byte> dst)
        {
            // Nothing to write: only the reported size matters to these tests.
        }

        /// <summary>Fixes nothing: the layer has no length or checksum fields.</summary>
        /// <param name="phase">Unused fix phase.</param>
        /// <param name="frame">Unused frame.</param>
        /// <param name="myOffset">Unused offset.</param>
        /// <param name="myLength">Unused length.</param>
        /// <param name="ctx">Unused post-fix context.</param>
        public void ApplyPostFix(
            FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength, scoped ref PostFixContext ctx)
        {
            // No fields to patch.
        }
    }

    #endregion
}
