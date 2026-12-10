// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Blf;

/// <summary>
/// Scan-path channel peek coverage: indexers must read channel without reconstructing frames.
/// </summary>
internal sealed class BlfChannelPeekTests
{
    [Test]
    [Arguments(BlfConstants.ObjTypeCanMessage, 16, 0, (ushort)9)]
    [Arguments(BlfConstants.ObjTypeCanFdMessage, 20, 0, (ushort)9)]
    [Arguments(BlfConstants.ObjTypeEthernetFrame, 32, 6, (ushort)9)]
    [Arguments(BlfConstants.ObjTypeFlexRayData, 12, 0, (ushort)9)]
    [Arguments(BlfConstants.ObjTypeLinMessage, 12, 0, (ushort)9)]
    public async Task TryGetChannel_MinSizePayload_ReadsChannel(
        uint objectType, int minSize, int channelOffset, ushort expected)
    {
        byte[] payload = new byte[minSize];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(channelOffset), expected);

        bool ok = BlfFrameDispatcher.TryGetChannel(objectType, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo(expected);
    }

    [Test]
    [Property("Card", "TEST-SOURCES-BLF-BUSES")]
    public async Task TryGetChannel_EthernetFrameEx_ValidatesFrameLength()
    {
        byte[] valid = new byte[32 + 14];
        BinaryPrimitives.WriteUInt16LittleEndian(valid.AsSpan(4), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(valid.AsSpan(22), 14);
        bool ok = BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeEthernetFrameEx, valid, out ushort channel);
        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)9);

        // Header-only (frameLength=0) or truncated payload must be rejected during index scan.
        byte[] headerOnly = new byte[32];
        BinaryPrimitives.WriteUInt16LittleEndian(headerOnly.AsSpan(4), 9);
        await Assert.That(BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeEthernetFrameEx, headerOnly, out _))
            .IsFalse();

        byte[] truncated = new byte[32 + 14];
        BinaryPrimitives.WriteUInt16LittleEndian(truncated.AsSpan(4), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(truncated.AsSpan(22), 60);
        await Assert.That(BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeEthernetFrameEx, truncated, out _))
            .IsFalse();
    }

    [Test]
    public async Task TryGetChannel_UnknownType_ReturnsFalse()
    {
        bool ok = BlfFrameDispatcher.TryGetChannel(0xFFFF_FFFFu, new byte[64], out ushort channel);

        await Assert.That(ok).IsFalse();
        await Assert.That(channel).IsEqualTo((ushort)0);
    }

    [Test]
    public async Task TryGetChannel_ShortPayload_ReturnsFalse()
    {
        bool ok = BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeCanMessage, new byte[15], out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task TryGetChannel_CanFd64_ReadsByte0()
    {
        byte[] payload = new byte[40];
        payload[0] = 7;

        bool ok = BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeCanFdMessage64, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)7);
    }

    [Test]
    public async Task TryGetChannel_LinMessage2_ReadsOffset12()
    {
        byte[] payload = new byte[121];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(12), 11);

        bool ok = BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeLinMessage2, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)11);
    }

    [Test]
    public async Task TryGetChannel_EthernetRxError_ReadsOffset2()
    {
        byte[] payload = new byte[20 + 14];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(2), 6);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(12), 14);

        bool ok = BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeEthernetRxError, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)6);

        // Header-only or short frame_length must be rejected.
        await Assert.That(BlfFrameDispatcher.TryGetChannel(BlfConstants.ObjTypeEthernetRxError, new byte[20], out _))
            .IsFalse();
    }

    [Test]
    [Property("Card", "TEST-SOURCES-BLF-HEADER")]
    [Property("Card", "TEST-SOURCES-BLF-APPTEXT")]
    public async Task BlfHardening_HeaderUnderflow_Pre1970Date_ZlibBomb_AppTextBidi_NestedRtr()
    {
        // 1. HeaderSize underflow (< 32 B for V1) must fail BlfObjectHeaderParser.TryParse.
        byte[] underflowObj = new byte[48];
        BlfConstants.ObjectMagicBytes.CopyTo(underflowObj);
        BinaryPrimitives.WriteUInt16LittleEndian(underflowObj.AsSpan(4), 16); // underflowed HeaderSize
        BinaryPrimitives.WriteUInt16LittleEndian(underflowObj.AsSpan(6), 1);  // V1 (needs 32)
        BinaryPrimitives.WriteUInt32LittleEndian(underflowObj.AsSpan(8), 48); // ObjectLength
        BinaryPrimitives.WriteUInt32LittleEndian(underflowObj.AsSpan(12), BlfConstants.ObjTypeCanMessage);
        await Assert.That(BlfObjectHeaderParser.TryParse(underflowObj, 0, out _, out _)).IsFalse();

        // 2. BlfTimestamp.DateToUnixNanoseconds clamps pre-1970 underflow in UTC+2 to 0.
        BlfDate epochCivil = new() { Year = 1970, Month = 1, Day = 1, Hour = 0, Minute = 0, Second = 0 };
        TimeZoneInfo utcPlus2 = TimeZoneInfo.CreateCustomTimeZone("UTC+2", TimeSpan.FromHours(2), "UTC+2", "UTC+2");
        await Assert.That(BlfTimestamp.DateToUnixNanoseconds(in epochCivil, utcPlus2)).IsEqualTo(0L);

        // 3. BlfContainer rejects invalid zlib header and implausible ratio before allocating.
        byte[] badZlib = [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        await Assert.That(() => BlfContainer.Decompress(badZlib, BlfConstants.CompressionZlib, 1024))
            .Throws<BlfException>();
        byte[] tinyValidHeaderZlib = [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01];
        await Assert.That(() => BlfContainer.Decompress(tinyValidHeaderZlib, BlfConstants.CompressionZlib, 100_000_000))
            .Throws<BlfException>();

        // 4. AppText trims multiple trailing NULs and rejects bidi override characters.
        byte[] nulPaddedText = Encoding.UTF8.GetBytes("Path;BusA\0\0\0");
        byte[] appTextPayload = new byte[16 + nulPaddedText.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(appTextPayload, BlfConstants.AppTextSourceChannel);
        BinaryPrimitives.WriteUInt32LittleEndian(appTextPayload.AsSpan(4), (1u << 8) | (1u << 16));
        BinaryPrimitives.WriteUInt32LittleEndian(appTextPayload.AsSpan(8), (uint)nulPaddedText.Length);
        nulPaddedText.CopyTo(appTextPayload.AsSpan(16));
        await Assert.That(AppTextParser.TryParseChannelName(appTextPayload, out _, out _, out string? parsedName))
            .IsTrue();
        await Assert.That(parsedName).IsEqualTo("BusA");

        byte[] bidiText = Encoding.UTF8.GetBytes("Path;Bus\u202EA");
        byte[] bidiPayload = new byte[16 + bidiText.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bidiPayload, BlfConstants.AppTextSourceChannel);
        BinaryPrimitives.WriteUInt32LittleEndian(bidiPayload.AsSpan(4), (1u << 8) | (1u << 16));
        BinaryPrimitives.WriteUInt32LittleEndian(bidiPayload.AsSpan(8), (uint)bidiText.Length);
        bidiText.CopyTo(bidiPayload.AsSpan(16));
        await Assert.That(AppTextParser.TryParseChannelName(bidiPayload, out _, out _, out _)).IsFalse();

        // 5. Type 139 nested classic RTR preserves requested DLC in byte 4 while omitting data bytes.
        byte[] xlRtr = new byte[BlfConstants.CanXlChannelFrameHeaderSize];
        xlRtr[0] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(xlRtr.AsSpan(12), 0x123u);
        BinaryPrimitives.WriteUInt16LittleEndian(xlRtr.AsSpan(20), 6); // requested DLC = 6
        BinaryPrimitives.WriteUInt32LittleEndian(xlRtr.AsSpan(48), BlfConstants.BlfCanXlFlagRemoteFrame);
        await Assert.That(CanParser.TryParseCanXlChannelFrame(xlRtr, out byte[] rtrBytes, out _)).IsTrue();
        await Assert.That(rtrBytes.Length).IsEqualTo(8);
        await Assert.That(rtrBytes[BlfConstants.SocketCanLenOffset]).IsEqualTo((byte)6);
    }

    [Test]
    [Arguments(BlfConstants.ObjTypeCanError, 8)]
    [Arguments(BlfConstants.ObjTypeCanOverload, 4)]
    [Arguments(BlfConstants.ObjTypeCanErrorExt, 24)]
    [Arguments(BlfConstants.ObjTypeCanMessage2, 16)]
    [Arguments(BlfConstants.ObjTypeLinCrcError, 4)]
    [Arguments(BlfConstants.ObjTypeLinSleep, 4)]
    [Arguments(BlfConstants.ObjTypeLinWakeup, 4)]
    [Arguments(BlfConstants.ObjTypeFlexRayMessage, 32)]
    [Arguments(BlfConstants.ObjTypeFlexRayRcvMessage, 44)]
    [Arguments(BlfConstants.ObjTypeFlexRayRcvMessageEx, 84)]
    public async Task TryGetChannel_U16AtOffset0(uint objectType, int minSize)
    {
        byte[] payload = new byte[minSize];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 13);

        bool ok = BlfFrameDispatcher.TryGetChannel(objectType, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)13);
    }

    [Test]
    [Arguments(BlfConstants.ObjTypeCanFdError64, 44)]
    [Arguments(BlfConstants.ObjTypeCanXlChannelFrame, 104)]
    public async Task TryGetChannel_U8AtOffset0(uint objectType, int minSize)
    {
        byte[] payload = new byte[minSize];
        payload[0] = 4;

        bool ok = BlfFrameDispatcher.TryGetChannel(objectType, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)4);
    }

    [Test]
    [Arguments(BlfConstants.ObjTypeLinCrcError2, 38)]
    [Arguments(BlfConstants.ObjTypeLinWakeup2, 20)]
    public async Task TryGetChannel_LinV2_U16AtOffset12(uint objectType, int minSize)
    {
        byte[] payload = new byte[minSize];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(12), 8);

        bool ok = BlfFrameDispatcher.TryGetChannel(objectType, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)8);
    }

    [Test]
    [Arguments(BlfConstants.ObjTypeLinRcvError)]
    [Arguments(BlfConstants.ObjTypeLinSndError)]
    [Arguments(BlfConstants.ObjTypeLinRcvError2)]
    [Arguments(BlfConstants.ObjTypeLinSndError2)]
    public async Task TryGetChannel_RemainingLinErrorTypes(uint objectType)
    {
        int minSize;
        int offset;
        if (objectType is BlfConstants.ObjTypeLinRcvError2 or BlfConstants.ObjTypeLinSndError2)
        {
            minSize = 38;
            offset = 12;
        }
        else
        {
            minSize = 4;
            offset = 0;
        }

        byte[] payload = new byte[minSize];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(offset), 3);

        bool ok = BlfFrameDispatcher.TryGetChannel(objectType, payload, out ushort channel);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo((ushort)3);
    }

    [Test]
    [Arguments(BlfConstants.ObjTypeCanMessage, 15)]
    [Arguments(BlfConstants.ObjTypeCanMessage2, 15)]
    [Arguments(BlfConstants.ObjTypeCanError, 7)]
    [Arguments(BlfConstants.ObjTypeCanOverload, 3)]
    [Arguments(BlfConstants.ObjTypeCanErrorExt, 23)]
    [Arguments(BlfConstants.ObjTypeCanFdMessage, 19)]
    [Arguments(BlfConstants.ObjTypeCanFdMessage64, 39)]
    [Arguments(BlfConstants.ObjTypeCanFdError64, 43)]
    [Arguments(BlfConstants.ObjTypeCanXlChannelFrame, 103)]
    [Arguments(BlfConstants.ObjTypeEthernetFrame, 31)]
    [Arguments(BlfConstants.ObjTypeEthernetFrameEx, 31)]
    [Arguments(BlfConstants.ObjTypeEthernetRxError, 19)]
    [Arguments(BlfConstants.ObjTypeLinMessage, 11)]
    [Arguments(BlfConstants.ObjTypeLinCrcError, 3)]
    [Arguments(BlfConstants.ObjTypeLinSleep, 3)]
    [Arguments(BlfConstants.ObjTypeLinWakeup, 3)]
    [Arguments(BlfConstants.ObjTypeLinMessage2, 120)]
    [Arguments(BlfConstants.ObjTypeLinCrcError2, 37)]
    [Arguments(BlfConstants.ObjTypeLinWakeup2, 19)]
    [Arguments(BlfConstants.ObjTypeFlexRayData, 11)]
    [Arguments(BlfConstants.ObjTypeFlexRayMessage, 31)]
    [Arguments(BlfConstants.ObjTypeFlexRayRcvMessage, 43)]
    [Arguments(BlfConstants.ObjTypeFlexRayRcvMessageEx, 83)]
    public async Task TryGetChannel_BelowMinSize_ReturnsFalse(uint objectType, int shortSize)
    {
        bool ok = BlfFrameDispatcher.TryGetChannel(objectType, new byte[shortSize], out ushort channel);

        await Assert.That(ok).IsFalse();
        await Assert.That(channel).IsEqualTo((ushort)0);
    }

    [Test]
    public async Task TryGetChannel_ParserUnknownType_ReturnsFalse()
    {
        bool can = CanParser.TryGetChannel(0xFFFF_FFFFu, new byte[64], out _);
        bool lin = LinParser.TryGetChannel(0xFFFF_FFFFu, new byte[64], out _);
        bool flex = FlexRayParser.TryGetChannel(0xFFFF_FFFFu, new byte[64], out _);

        await Assert.That(can).IsFalse();
        await Assert.That(lin).IsFalse();
        await Assert.That(flex).IsFalse();
    }
}
