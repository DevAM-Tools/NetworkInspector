// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Entry validation and padding of the bus layers: every payload length and bit field that the wire
/// format cannot carry is rejected at construction with an <see cref="ArgumentOutOfRangeException"/> that
/// names the parameter (never truncated or masked), the largest valid value still builds, and the CAN FD
/// padding bytes are zero even when the stack held other data before the build.
/// </summary>
internal sealed class BusLayersTests
{
    #region Rejection assertion and dirty-stack fixture

    /// <summary>
    /// Asserts that <paramref name="create"/> throws an <see cref="ArgumentOutOfRangeException"/> for
    /// <paramref name="paramName"/>.
    /// </summary>
    /// <param name="create">Constructor call under test.</param>
    /// <param name="paramName">Expected parameter name in the exception.</param>
    /// <returns>A task that completes when the assertion ran.</returns>
    private static async Task _AssertRejects(Func<object> create, string paramName)
    {
        ArgumentOutOfRangeException? error = await Assert.That(create).Throws<ArgumentOutOfRangeException>();
        await Assert.That(error?.ParamName).IsEqualTo(paramName);
    }

    /// <summary>
    /// Fills a large stack area with 0xAA so that a following call in the same caller frame reuses dirty
    /// stack memory.
    /// </summary>
    /// <returns>One of the written bytes, so the fill cannot be optimized away.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte _DirtyStack()
    {
        Span<byte> junk = stackalloc byte[8192];
        junk.Fill(0xAA);
        return junk[junk.Length / 2];
    }

    /// <summary>
    /// Dirties the stack, then constructs a CAN FD layer and builds it into <paramref name="frame"/>, which
    /// the caller pre-fills with non-zero bytes.  Both calls run in this frame, so the layer's scratch
    /// buffer lands on the dirtied stack area.
    /// </summary>
    /// <param name="data">CAN FD data bytes.</param>
    /// <param name="frame">Destination of the 72-byte frame.</param>
    /// <returns>The byte returned by <see cref="_DirtyStack"/> (0xAA).</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte _BuildCanFdOnDirtyStack(byte[] data, byte[] frame)
    {
        byte marker = _DirtyStack();
        SocketCanFdLayer layer = new(0x123, data);
        layer.WriteHeader(frame);
        return marker;
    }

    #endregion

    #region SocketCAN FD padding

    /// <summary>
    /// A 3-byte CAN FD frame writes its data and 61 zero padding bytes even on a dirty stack and buffer.
    /// </summary>
    [Test]
    public async Task SocketCanFdPaddingIsZeroAfterDirtyStack()
    {
        byte[] frame = new byte[SocketCanFdLayer.FrameSize];
        frame.AsSpan().Fill(0x55);

        byte marker = _BuildCanFdOnDirtyStack([0x01, 0x02, 0x03], frame);

        await Assert.That(marker).IsEqualTo((byte)0xAA);
        await Assert.That(Convert.ToHexString(frame, 8, 3)).IsEqualTo("010203");
        await Assert.That(frame.Skip(11).All(static b => b == 0)).IsTrue();
    }

    /// <summary>An empty CAN FD frame writes 64 zero data bytes even on a dirty stack and buffer.</summary>
    [Test]
    public async Task SocketCanFdEmptyDataAreaIsZeroAfterDirtyStack()
    {
        byte[] frame = new byte[SocketCanFdLayer.FrameSize];
        frame.AsSpan().Fill(0x55);

        _ = _BuildCanFdOnDirtyStack([], frame);

        await Assert.That(frame[4]).IsEqualTo((byte)0);
        await Assert.That(frame.Skip(8).All(static b => b == 0)).IsTrue();
    }

    #endregion

    #region SocketCAN classic

    /// <summary>Eight data bytes, the classic CAN maximum, are written with length 8.</summary>
    [Test]
    public async Task SocketCanEightDataBytesBuild()
    {
        byte[] frame = new byte[16];

        new SocketCanLayer(0x123, [1, 2, 3, 4, 5, 6, 7, 8]).WriteHeader(frame);

        await Assert.That(frame[4]).IsEqualTo((byte)8);
        await Assert.That(Convert.ToHexString(frame, 8, 8)).IsEqualTo("0102030405060708");
    }

    /// <summary>Nine data bytes are rejected instead of truncated to eight.</summary>
    [Test]
    public async Task SocketCanNineDataBytesThrow()
        => await _AssertRejects(static () => new SocketCanLayer(0x123, new byte[9]), "data");

    #endregion

    #region SocketCAN FD

    /// <summary>64 data bytes, the CAN FD maximum, are written with length 64.</summary>
    [Test]
    public async Task SocketCanFdSixtyFourDataBytesBuild()
    {
        byte[] data = new byte[SocketCanFdLayer.MaxFdData];
        data.AsSpan().Fill(0x5A);
        byte[] frame = new byte[SocketCanFdLayer.FrameSize];

        new SocketCanFdLayer(0x123, data).WriteHeader(frame);

        await Assert.That(frame[4]).IsEqualTo((byte)64);
        await Assert.That(frame.Skip(8).All(static b => b == 0x5A)).IsTrue();
    }

    /// <summary>65 data bytes are rejected instead of truncated to 64.</summary>
    [Test]
    public async Task SocketCanFdSixtyFiveDataBytesThrow()
        => await _AssertRejects(static () => new SocketCanFdLayer(0x123, new byte[65]), "data");

    #endregion

    #region SocketCAN XL

    /// <summary>One data byte, the CAN XL minimum, is accepted with length 1.</summary>
    [Test]
    public async Task SocketCanXlOneDataByteBuilds()
    {
        byte[] frame = new byte[SocketCanXlLayer.FrameSize];

        new SocketCanXlLayer(0x100, new byte[] { 0x42 }).WriteHeader(frame);

        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6, 2))).IsEqualTo((ushort)1);
        await Assert.That(frame[SocketCanXlLayer.HeaderBytes]).IsEqualTo((byte)0x42);
    }

    /// <summary>2048 data bytes, the CAN XL maximum, are accepted with length 2048.</summary>
    [Test]
    public async Task SocketCanXlMaximumDataBuilds()
    {
        byte[] data = new byte[SocketCanXlLayer.MaxXlData];
        data[^1] = 0x77;
        byte[] frame = new byte[SocketCanXlLayer.FrameSize];

        new SocketCanXlLayer(0x100, data).WriteHeader(frame);

        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6, 2))).IsEqualTo((ushort)2048);
        await Assert.That(frame[^1]).IsEqualTo((byte)0x77);
    }

    /// <summary>Empty data is rejected: a CAN XL frame carries 1..2048 bytes.</summary>
    [Test]
    public async Task SocketCanXlEmptyDataThrows()
        => await _AssertRejects(static () => new SocketCanXlLayer(0x100, Array.Empty<byte>()), "data");

    /// <summary>2049 data bytes are rejected instead of truncated to 2048.</summary>
    [Test]
    public async Task SocketCanXlOversizeDataThrows()
        => await _AssertRejects(
            static () => new SocketCanXlLayer(0x100, new byte[SocketCanXlLayer.MaxXlData + 1]), "data");

    #endregion

    #region LIN

    /// <summary>Frame id 63 and eight data bytes, the LIN maxima, build.</summary>
    [Test]
    public async Task LinMaximumFrameIdAndDataBuild()
    {
        LinLayer layer = new(frameId: 63, data: [1, 2, 3, 4, 5, 6, 7, 8]);
        byte[] frame = new byte[layer.HeaderSize];

        layer.WriteHeader(frame);

        await Assert.That(frame[4] >> 4).IsEqualTo(8);
        await Assert.That(frame[5] & 0x3F).IsEqualTo(63);
        await Assert.That(Convert.ToHexString(frame, 8, 8)).IsEqualTo("0102030405060708");
    }

    /// <summary>Frame id 64 does not fit six bits and is rejected.</summary>
    [Test]
    public async Task LinFrameIdSixtyFourThrows()
        => await _AssertRejects(static () => new LinLayer(frameId: 64), "frameId");

    /// <summary>Nine data bytes are rejected instead of truncated to eight.</summary>
    [Test]
    public async Task LinNineDataBytesThrow()
        => await _AssertRejects(static () => new LinLayer(frameId: 1, data: new byte[9]), "data");

    #endregion

    #region FlexRay

    /// <summary>The largest header CRC (0x7FF) and error flags (0x1F) are written unmasked.</summary>
    [Test]
    public async Task FlexRayMaximumHeaderCrcAndErrorFlagsBuild()
    {
        FlexRayLayer layer = new(1, 0, new byte[] { 0x01, 0x02 }, hcrc: 0x7FF, errorFlags: 0x1F);
        byte[] frame = new byte[layer.HeaderSize];

        layer.WriteHeader(frame);

        await Assert.That(frame.Length).IsEqualTo(9);
        await Assert.That(frame[1]).IsEqualTo((byte)0x1F);
        // Byte 4: payload length 1 word (bits 7..1) | HCRC bit 10; byte 5: HCRC 9..2; byte 6: HCRC 1..0 | cycle.
        await Assert.That(frame[4]).IsEqualTo((byte)0x03);
        await Assert.That(frame[5]).IsEqualTo((byte)0xFF);
        await Assert.That(frame[6]).IsEqualTo((byte)0xC0);
        await Assert.That(Convert.ToHexString(frame, 7, 2)).IsEqualTo("0102");
    }

    /// <summary>An odd payload length has no word encoding and is rejected instead of padded.</summary>
    [Test]
    public async Task FlexRayOddPayloadThrows()
        => await _AssertRejects(static () => new FlexRayLayer(1, 0, new byte[3]), "payload");

    /// <summary>A header CRC above 11 bits is rejected instead of masked.</summary>
    [Test]
    public async Task FlexRayHeaderCrcAbove2047Throws()
        => await _AssertRejects(static () => new FlexRayLayer(1, 0, hcrc: 0x800), "hcrc");

    /// <summary>Error flags above the five defined bits are rejected.</summary>
    [Test]
    public async Task FlexRayErrorFlagsAbove0x1FThrow()
        => await _AssertRejects(static () => new FlexRayLayer(1, 0, errorFlags: 0x20), "errorFlags");

    /// <summary>Frame id 2048 does not fit 11 bits and is rejected.</summary>
    [Test]
    public async Task FlexRayFrameIdAbove2047Throws()
        => await _AssertRejects(static () => new FlexRayLayer(0x800, 0), "frameId");

    /// <summary>Cycle count 64 does not fit six bits and is rejected.</summary>
    [Test]
    public async Task FlexRayCycleCountAbove63Throws()
        => await _AssertRejects(static () => new FlexRayLayer(1, 64), "cycleCount");

    #endregion
}
