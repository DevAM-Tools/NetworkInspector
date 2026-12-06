// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Blf;

/// <summary>
/// Unit tests for <see cref="FlexRayParser"/> covering Types 29/41/50/66,
/// payload-length validation, and oversize rejection.
/// </summary>
internal sealed class FlexRayParserTests
{
    [Test]
    public async Task Type29_ValidPayload_Parsed()
    {
        byte[] payload = new byte[12 + 4];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 0);
        payload[2] = 0x07;
        payload[3] = 4;
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0A);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(6), 0x1234);
        payload[12] = 0x11;
        payload[13] = 0x22;
        payload[14] = 0x33;
        payload[15] = 0x44;

        bool ok = FlexRayParser.TryParseFlexRayData(payload, out byte[] frame, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)0);
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> data);
        byte[] dataBytes = data.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)0x0A);
        await Assert.That(fields.Cycle).IsEqualTo((byte)0x07);
        await Assert.That(fields.ChannelB).IsFalse();
        await Assert.That(fields.Nfi).IsTrue();
        await Assert.That(dataBytes.Length).IsEqualTo(4);
    }

    [Test]
    public async Task Type29_Channel1_SetsChannelB()
    {
        byte[] payload = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 1);

        bool ok = FlexRayParser.TryParseFlexRayData(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsTrue();
    }

    [Test]
    public async Task Type29_DeclaredLength255_ReturnsFalse()
    {
        byte[] payload = new byte[12];
        payload[3] = 255;

        bool ok = FlexRayParser.TryParseFlexRayData(payload, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task Type29_HeaderTooShort_ReturnsFalse()
    {
        bool ok = FlexRayParser.TryParseFlexRayData([0x01, 0x00, 0x01], out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task Type41_ValidPayload_Parsed()
    {
        byte[] payload = new byte[32 + 2];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20), 0x20);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(22), 0xABCD);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 0x02);
        payload[26] = 2;
        payload[27] = 5;
        payload[32] = 0xDE;
        payload[33] = 0xAD;

        bool ok = FlexRayParser.TryParseFlexRayMessage(payload, out byte[] frame, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)2);
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> data);
        byte[] dataBytes = data.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)0x20);
        await Assert.That(fields.Cycle).IsEqualTo((byte)5);
        await Assert.That(fields.Sfi).IsTrue();
        await Assert.That(fields.ChannelB).IsTrue();
        await Assert.That(dataBytes.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Type41Channel0IsChannelA()
    {
        byte[] payload = new byte[32];

        bool ok = FlexRayParser.TryParseFlexRayMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsFalse();
    }

    [Test]
    public async Task Type29Channel2IsChannelB()
    {
        byte[] payload = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 2);

        bool ok = FlexRayParser.TryParseFlexRayData(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsTrue();
    }

    [Test]
    public async Task Type41WideFrameIdAndCycleAreMasked()
    {
        byte[] payload = new byte[32];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20), 0x800);
        payload[27] = 0x40;

        bool ok = FlexRayParser.TryParseFlexRayMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)0);
        await Assert.That(fields.Cycle).IsEqualTo((byte)0);
    }

    [Test]
    public async Task Type41_FrameStateNull_ClearsNfi()
    {
        byte[] payload = new byte[32];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 0x08);

        bool ok = FlexRayParser.TryParseFlexRayMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.Nfi).IsFalse();
    }

    [Test]
    public async Task Type41_DeclaredLength300_ReturnsFalse()
    {
        byte[] payload = new byte[32];
        payload[26] = 255;

        bool ok = FlexRayParser.TryParseFlexRayMessage(payload, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task Type50_ValidPayload_Parsed()
    {
        byte[] payload = new byte[44 + 8];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0001);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(16), 42);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(18), 0x1234);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(22), 8);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 8);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(26), 7);
        payload[44] = 0x11;
        payload[51] = 0x88;

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)1);
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> data);
        byte[] dataBytes = data.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)42);
        await Assert.That(fields.Cycle).IsEqualTo((byte)7);
        await Assert.That(fields.ChannelB).IsFalse();
        await Assert.That(dataBytes.Length).IsEqualTo(8);
    }

    [Test]
    public async Task Type50ExclusiveBUsesHeaderCrc2()
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0002);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(18), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20), 0x5A3);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsTrue();
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)0x5A3);
    }

    [Test]
    public async Task Type50ChannelAIgnoresHeaderCrc2()
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0001);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(18), 0x111);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20), 0x5A3);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsFalse();
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)0x111);
    }

    [Test]
    [Arguments((ushort)0, true)]
    [Arguments((ushort)1, false)]
    [Arguments((ushort)2, true)]
    [Arguments((ushort)3, true)]
    public async Task Type50ChannelMaskSelectsBus(ushort channelMask, bool expectChannelB)
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), channelMask);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsEqualTo(expectChannelB);
    }

    [Test]
    public async Task Type50TruncatedValidBytesKeepDeclaredIsoLength()
    {
        byte[] payload = new byte[44 + 8];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0001);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(22), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 8);
        payload[44] = 0xAA;
        payload[51] = 0xBB;

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> data);
        byte[] dataBytes = data.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.PayloadByteCount).IsEqualTo(16);
        await Assert.That(dataBytes.Length).IsEqualTo(16);
        await Assert.That(dataBytes[0]).IsEqualTo((byte)0xAA);
        await Assert.That(dataBytes[7]).IsEqualTo((byte)0xBB);
        await Assert.That(dataBytes[8]).IsEqualTo((byte)0);
        await Assert.That(dataBytes[15]).IsEqualTo((byte)0);
    }

    [Test]
    public async Task Type50DeclaredPayloadLength300ReturnsFalse()
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(22), 300);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task Type50_EmptyPayload_Parsed()
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(16), 99);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(22), 0);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(frame.Length).IsEqualTo(FlexRayLinkTypeFrame.MinHeaderSize);
    }

    [Test]
    public async Task Type50_PayloadLengthValid300_ReturnsFalse()
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 300);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task Type66_ValidPayload_Parsed()
    {
        byte[] payload = new byte[84 + 4];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 3);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0002);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(16), 0x55);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(18), 0x111);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(20), 0x777);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(22), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 4);
        payload[26] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(36), 0x10);
        payload[84] = 0xAA;
        payload[87] = 0xBB;

        bool ok = FlexRayParser.TryParseFlexRayRcvMessageEx(payload, out byte[] frame, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)3);
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> data);
        byte[] dataBytes = data.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)0x55);
        await Assert.That(fields.Cycle).IsEqualTo((byte)3);
        await Assert.That(fields.Ppi).IsTrue();
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)0x777);
        await Assert.That(dataBytes.Length).IsEqualTo(4);
        await Assert.That(dataBytes[0]).IsEqualTo((byte)0xAA);
        await Assert.That(dataBytes[3]).IsEqualTo((byte)0xBB);
    }

    [Test]
    public async Task Type66_PayloadLengthValid400_ReturnsFalse()
    {
        byte[] payload = new byte[84];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), 400);

        bool ok = FlexRayParser.TryParseFlexRayRcvMessageEx(payload, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task Type50WideCycleIsMasked()
    {
        byte[] payload = new byte[44];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), 0x0001);
        payload[26] = 0x40;

        bool ok = FlexRayParser.TryParseFlexRayRcvMessage(payload, out byte[] frame, out _);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields, out _);
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.Cycle).IsEqualTo((byte)0);
    }
}
