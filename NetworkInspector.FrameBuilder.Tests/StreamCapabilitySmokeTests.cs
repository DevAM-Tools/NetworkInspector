// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Smoke tests for the stream capability surface that <see cref="TcpConnection{TC2S,TS2C}"/> builds on:
/// the <see cref="IStreamCarrier"/> and <see cref="IStreamProducer"/>
/// markers, plus the <see cref="FrameSink"/> delegate contract.
/// </summary>
/// <remarks>
/// The markers themselves carry no behaviour; these tests pin the
/// expected type-system shape (TCP layers carry <see cref="IStreamCarrier"/>,
/// UDP deliberately does not) and exercise the
/// <see cref="IStreamProducer"/> contract end-to-end against a
/// pooled <see cref="ArrayBufferWriter{T}"/>.
/// </remarks>
[NotInParallel(nameof(StreamCapabilitySmokeTests))]
internal sealed class StreamCapabilitySmokeTests
{
    /// <summary><see cref="TcpLayer"/> implements <see cref="IStreamCarrier"/>.</summary>
    [Test]
    public async Task TcpLayerIsStreamCarrier()
        => await Assert.That(typeof(IStreamCarrier).IsAssignableFrom(typeof(TcpLayer))).IsTrue();

    /// <summary><see cref="TcpLayerWithOptions"/> implements <see cref="IStreamCarrier"/>.</summary>
    [Test]
    public async Task TcpLayerWithOptionsIsStreamCarrier()
        => await Assert.That(typeof(IStreamCarrier).IsAssignableFrom(typeof(TcpLayerWithOptions))).IsTrue();

    /// <summary><see cref="TcpLayerWithAutoSequence"/> implements <see cref="IStreamCarrier"/>.</summary>
    [Test]
    public async Task TcpLayerWithAutoSequenceIsStreamCarrier()
        => await Assert.That(typeof(IStreamCarrier).IsAssignableFrom(typeof(TcpLayerWithAutoSequence))).IsTrue();

    /// <summary><see cref="UdpLayer"/> does not implement <see cref="IStreamCarrier"/>: UDP carries datagrams, not a
    /// stream.</summary>
    [Test]
    public async Task UdpLayerIsNotStreamCarrier()
        => await Assert.That(typeof(IStreamCarrier).IsAssignableFrom(typeof(UdpLayer))).IsFalse();

    /// <summary>A producer called through <see cref="IStreamProducer"/> writes exactly its bytes into the supplied
    /// writer.</summary>
    [Test]
    public async Task IStreamProducerWritesIntoSuppliedBufferWriter()
    {
        EchoProducer producer = new("hello-stream"u8.ToArray());
        ArrayBufferWriter<byte> writer = new();

        ((IStreamProducer)producer).WriteStream(writer);

        await Assert.That(writer.WrittenCount).IsEqualTo("hello-stream"u8.Length);
        await Assert.That(writer.WrittenSpan.SequenceEqual("hello-stream"u8)).IsTrue();
    }

    /// <summary>A <see cref="FrameSink"/> receives each frame once, in call order, including an empty frame.</summary>
    [Test]
    public async Task FrameSinkDelegateInvokedOncePerFrame()
    {
        List<byte[]> frames = [];
        FrameSink sink = frame => frames.Add(frame.ToArray());

        sink([0x01, 0x02]);
        sink([0xAA, 0xBB, 0xCC]);
        sink([]);

        await Assert.That(frames.Count).IsEqualTo(3);
        await Assert.That(frames[0].AsSpan().SequenceEqual([(byte)0x01, (byte)0x02])).IsTrue();
        await Assert.That(frames[1].AsSpan().SequenceEqual([(byte)0xAA, (byte)0xBB, (byte)0xCC])).IsTrue();
        await Assert.That(frames[2].Length).IsEqualTo(0);
    }

    /// <summary>
    /// Reference <see cref="IStreamProducer"/> implementation used by the
    /// smoke test above; copies a fixed buffer into the supplied writer.
    /// </summary>
    private sealed class EchoProducer(byte[] payload) : IStreamProducer
    {
        /// <summary>Copies the whole payload into <paramref name="writer"/> and advances it by the payload
        /// length.</summary>
        /// <param name="writer">Destination writer; receives exactly the payload bytes.</param>
        public void WriteStream(IBufferWriter<byte> writer)
        {
            Span<byte> dst = writer.GetSpan(payload.Length);
            payload.CopyTo(dst);
            writer.Advance(payload.Length);
        }
    }
}
