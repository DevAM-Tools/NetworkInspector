// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>
/// Field-width validation of <see cref="PduTransportLayer"/>: a PDU id that does not fit the configured ID
/// field is rejected at <see cref="PduTransportLayer.Single"/>, a payload that does not fit the configured
/// Length field fails the build with <see cref="BuildStatus.InvalidLayerState"/>, and every valid 1/2/4-byte
/// width writes exact big-endian bytes.
/// </summary>
internal sealed class PduTransportLayerTests
{
    #region Carrier frames and configurations

    /// <summary>Destination MAC of the carrier frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);

    /// <summary>Source MAC of the carrier frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Offset of the PDU-Transport header in an Ethernet + IPv4 + UDP frame.</summary>
    private const int _PduOffset = 14 + 20 + 8;

    /// <summary>Creates a configuration with the given field widths and no registered PDUs.</summary>
    /// <param name="idSize">ID field width in bytes.</param>
    /// <param name="lengthSize">Length field width in bytes.</param>
    /// <returns>The configuration.</returns>
    private static PduTransportConfigFb _Config(byte idSize, byte lengthSize) => new(idSize, lengthSize, []);

    /// <summary>
    /// Builds Ethernet + IPv4 + UDP + <paramref name="layer"/> with <paramref name="payload"/> and returns the
    /// frame bytes and the build status.
    /// </summary>
    /// <param name="layer">PDU-Transport layer under test.</param>
    /// <param name="payload">Bytes after the PDU-Transport header.</param>
    /// <returns>The frame (empty when no frame was emitted) and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _Build(PduTransportLayer layer, byte[] payload)
        => _BuildStack(
            FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                .Then(new IPv4Layer(new IPv4Address(0xC0A80001), new IPv4Address(0xC0A80002)))
                .Then(new UdpLayer(1234, 80))
                .Then(layer)
                .CreateWithFixedValues(),
            payload);

    /// <summary>Builds the first frame of <paramref name="stack"/> into a buffer of the exact frame size.</summary>
    /// <typeparam name="TStack">Stateless cons-list of the stack.</typeparam>
    /// <param name="stack">Stack to build.</param>
    /// <param name="payload">Payload after the innermost layer.</param>
    /// <returns>The frame (empty when no frame was emitted) and the build status.</returns>
    private static (byte[] Frame, BuildStatus Status) _BuildStack<TStack>(
        CreatedStack<TStack, NoTrailer, NoInterceptor> stack, byte[] payload)
        where TStack : struct, IStackNode, IStatelessStack
    {
        byte[] frame = new byte[stack.HeaderSize + payload.Length];
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build(payload);
        bool wrote = sequence.MoveNext(frame, out _);
        return wrote
            ? (frame, sequence.Status)
            : ([], sequence.Status);
    }

    #endregion

    #region PDU id width

    /// <summary>
    /// The largest id of each width is written big-endian; the Length field carries the payload size.
    /// </summary>
    /// <param name="idSize">ID field width in bytes.</param>
    /// <param name="pduId">Largest id of that width.</param>
    /// <param name="expectedHex">Expected ID field bytes.</param>
    [Test]
    [Arguments((byte)1, 0xFFu, "FF")]
    [Arguments((byte)2, 0xFFFFu, "FFFF")]
    [Arguments((byte)4, 0xFFFF_FFFFu, "FFFFFFFF")]
    public async Task SingleMaximumIdOfEachWidthBuilds(byte idSize, uint pduId, string expectedHex)
    {
        (byte[] frame, BuildStatus status) = _Build(PduTransportLayer.Single(_Config(idSize, 2), pduId), [0xAB, 0xCD]);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(frame, _PduOffset, idSize)).IsEqualTo(expectedHex);
        await Assert.That(Convert.ToHexString(frame, _PduOffset + idSize, 2 + 2)).IsEqualTo("0002ABCD");
    }

    /// <summary>An id one above the width maximum is rejected instead of losing its high bytes.</summary>
    /// <param name="idSize">ID field width in bytes.</param>
    /// <param name="pduId">Smallest id that does not fit.</param>
    [Test]
    [Arguments((byte)1, 0x100u)]
    [Arguments((byte)2, 0x1_0000u)]
    public async Task SingleIdAboveWidthThrows(byte idSize, uint pduId)
    {
        PduTransportConfigFb config = _Config(idSize, 4);

        ArgumentOutOfRangeException? error = await Assert.That(() => PduTransportLayer.Single(config, pduId))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("pduId");
    }

    /// <summary>A null configuration is rejected.</summary>
    [Test]
    public async Task SingleNullConfigThrows()
    {
        ArgumentNullException? error = await Assert.That(
                () => PduTransportLayer.Single(null!, 1)) // null! is deliberate: the null guard is under test
            .Throws<ArgumentNullException>();

        await Assert.That(error?.ParamName).IsEqualTo("config");
    }

    #endregion

    #region Length width

    /// <summary>
    /// Each Length width carries the exact big-endian payload size: 255 (the 1-byte maximum) and a
    /// 1400-byte payload for the 2- and 4-byte widths.
    /// </summary>
    /// <param name="lengthSize">Length field width in bytes.</param>
    /// <param name="payloadLength">Payload size in bytes.</param>
    /// <param name="expectedHex">Expected Length field bytes.</param>
    [Test]
    [Arguments((byte)1, 255, "FF")]
    [Arguments((byte)2, 1400, "0578")]
    [Arguments((byte)4, 1400, "00000578")]
    public async Task SingleLengthFieldOfEachWidthHoldsPayloadSize(
        byte lengthSize, int payloadLength, string expectedHex)
    {
        (byte[] frame, BuildStatus status) = _Build(
            PduTransportLayer.Single(_Config(1, lengthSize), 7), new byte[payloadLength]);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame[_PduOffset]).IsEqualTo((byte)7);
        await Assert.That(Convert.ToHexString(frame, _PduOffset + 1, lengthSize)).IsEqualTo(expectedHex);
    }

    /// <summary>A payload one above the 1-byte Length maximum fails the build instead of a truncated length.</summary>
    [Test]
    public async Task SinglePayloadAboveOneByteLengthFailsWithInvalidLayerState()
    {
        (byte[] frame, BuildStatus status) = _Build(PduTransportLayer.Single(_Config(1, 1), 1), new byte[256]);

        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
        await Assert.That(frame.Length).IsEqualTo(0).Because("no frame is emitted");
    }

    /// <summary>A 300-byte payload behind a 1-byte Length field fails the build.</summary>
    [Test]
    public async Task SingleThreeHundredBytePayloadBehindOneByteLengthFails()
    {
        (_, BuildStatus status) = _Build(PduTransportLayer.Single(_Config(1, 1), 1), new byte[300]);

        await Assert.That(status).IsEqualTo(BuildStatus.InvalidLayerState);
    }

    #endregion
}
