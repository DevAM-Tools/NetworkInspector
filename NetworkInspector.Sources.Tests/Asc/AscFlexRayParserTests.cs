// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Asc;

/// <summary>
/// Unit tests for <see cref="AscFlexRayParser.TryParse"/> covering FlexRay V9 message parsing,
/// channel/frame ID/cycle/header CRC extraction, and edge cases.
/// Verifies the LINKTYPE_FLEXRAY binary layout (measurement header + ISO 17458-2 header + data).
/// <para>This type is not thread-safe.</para>
/// </summary>
internal sealed class AscFlexRayParserTests
{
    // ========================================================================
    // Basic FlexRay parsing (hex base)
    // ========================================================================

    [Test]
    [Property("Card", "TEST-SOURCES-ASC-BUSES")]
    public async Task BasicHex_ParsedCorrectly()
    {
        bool ok = AscFlexRayParser.TryParse(
            "0.800000 Fr 1 V9 0A 4 0 0 1234 x 8 01 02 03 04 05 06 07 08"u8,
            16, out AscTimestamp ts, out int ch, out byte[] frame);

        await Assert.That(ok).IsTrue();
        await Assert.That(ts.WholeSeconds).IsEqualTo(0);
        await Assert.That(ts.Nanoseconds).IsEqualTo(800_000_000);
        await Assert.That(ch).IsEqualTo(1);

        await Assert.That(frame.Length).IsGreaterThanOrEqualTo(FlexRayLinkTypeFrame.MinHeaderSize);
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> payloadSpan);
        byte[] payload = payloadSpan.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsFalse();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)0x0A);
        await Assert.That(fields.Cycle).IsEqualTo((byte)4);
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)(0x1234 & 0x7FF));
        await Assert.That(payload.Length).IsEqualTo(8);
        await Assert.That(payload[0]).IsEqualTo((byte)0x01);
        await Assert.That(payload[7]).IsEqualTo((byte)0x08);
    }

    // ========================================================================
    // Channel variations
    // ========================================================================

    [Test]
    public async Task Channel2_ParsedCorrectly()
    {
        bool ok = AscFlexRayParser.TryParse(
            "1.000000 Fr 2 V9 10 2 5 0 ABCD x 4 DEADBEEF"u8,
            16, out _, out int ch, out byte[] frame);

        await Assert.That(ok).IsTrue();
        await Assert.That(ch).IsEqualTo(2);

        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(
            frame, out FlexRayLinkTypeFrame.Fields fields, out ReadOnlySpan<byte> payloadSpan);
        byte[] payload = payloadSpan.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)0x10);
        await Assert.That(fields.Cycle).IsEqualTo((byte)2);
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)(0xABCD & 0x7FF));
        await Assert.That(payload.SequenceEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF })).IsTrue();
    }

    // ========================================================================
    // Decimal base
    // ========================================================================

    [Test]
    public async Task DecimalBase_FrameIdParsedAsDecimal()
    {
        // In decimal mode, frame_id "10" = decimal 10 (not hex 0x10)
        bool ok = AscFlexRayParser.TryParse(
            "1.200000 Fr 1 V9 10 2 0 0 100 x 4 01020304"u8,
            10, out _, out _, out byte[] frame);

        await Assert.That(ok).IsTrue();

        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(
            frame, out FlexRayLinkTypeFrame.Fields fields, out ReadOnlySpan<byte> payloadSpan);
        byte[] payload = payloadSpan.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)10);
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)100);
        await Assert.That(payload.SequenceEqual(new byte[] { 0x01, 0x02, 0x03, 0x04 })).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-SOURCES-ASC-HEADER")]
    public async Task AscHardening_Bom_Tabs_Dates_LinGarbage_CanIdBounds_MaxReportedSkips()
    {
        // 1. UTF-8 BOM + tab-separated header & data + UTF-8 German "Mär"
        string ascText = "date\tMit Mär 15 10:30:00 2023\n"
            + "base\thex\ttimestamps\tabsolute\n"
            + "Begin Triggerblock\n"
            + "0.100000\t1\t123\tRx\td\t2\tAA\tBB\n";
        byte[] bomBytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(ascText)];
        using AscSource bomSource = AscSource.FromData(bomBytes, "bom.asc");
        SourceTestFixture.InitializeAndStartSource(bomSource);
        Frame? bomFrame = bomSource.NextFrame();
        await Assert.That(bomFrame).IsNotNull();
        await Assert.That(bomFrame!.Value.Timestamp.AsNanos).IsGreaterThan(1_678_000_000_000_000_000L);

        // 2. Explicit ISO offset date does not leak host local timezone; "Mrz" parses cleanly
        long isoUtc = AscDateParser.TryParseToUnixNanos("2023-03-15T10:30:00+02:00", TimeZoneInfo.Utc);
        long isoExpected = new DateTimeOffset(2023, 3, 15, 8, 30, 0, TimeSpan.Zero)
            .ToUnixTimeMilliseconds() * 1_000_000L;
        await Assert.That(isoUtc).IsEqualTo(isoExpected);
        await Assert.That(AscDateParser.TryParseToUnixNanos("Mit Mrz 15 10:30:00 2023", TimeZoneInfo.Utc))
            .IsGreaterThan(0L);

        // 3. LIN trailing garbage on ID rejected; CAN out-of-range standard ID (> 0x7FF) rejected
        await Assert.That(AscLinParser.TryParse("0.100000 Li 3Cgarbage Rx 2 01 02"u8, 16, out _, out _, out byte[] _))
            .IsFalse();
        await Assert.That(AscCanParser.TryParse("0.100000 1 800 Rx d 1 AA"u8, 16, out _, out _, out byte[] _))
            .IsFalse();

        // 4. asc.maxReportedSkips caps individual FrameSkipped events at N + 1 summary while counting all errors
        StringBuilder badLines = new();
        badLines.AppendLine("date Sun Nov 24 11:44:00 AM 2019");
        badLines.AppendLine("base hex timestamps absolute");
        for (int i = 0; i < 10; i++)
        {
            badLines.AppendLine(Invariant($"{(i + 1) * 0.1:F6} 1 800 Rx d 1 AA"));
        }

        AscSourceOptions skipOpts = new() { MaxReportedSkips = LimitValue.Of(3) };
        using AscSource skipSource = AscSource.FromText(badLines.ToString(), "skips.asc", skipOpts);
        List<FrameReadErrorEventArgs> events = [];
        skipSource.FrameSkipped += (_, e) => events.Add(e);
        SourceTestFixture.InitializeAndStartSource(skipSource);
        while (skipSource.NextFrame() is not null)
        {
        }

        await Assert.That(skipSource.SkippedFrameCount).IsEqualTo(10);
        await Assert.That(events.Count).IsEqualTo(4); // 3 individual + 1 summary
        await Assert.That(events[3].Message).Contains("asc.maxReportedSkips");

        // 5. AscStreamSource honors options.UiName
        using AscStreamSource namedStream = AscStreamSource.FromStream(
            new MemoryStream(bomBytes), "default", options: new AscSourceOptions { UiName = "CustomAsc" });
        await Assert.That(namedStream.UiName).IsEqualTo("CustomAsc");
    }

    // ========================================================================
    // Payload variations
    // ========================================================================

    [Test]
    public async Task EmptyPayload_HeaderOnly()
    {
        bool ok = AscFlexRayParser.TryParse(
            "1.400000 Fr 1 V9 01 0 0 0 0000 x 0"u8,
            16, out _, out _, out byte[] frame);

        await Assert.That(ok).IsTrue();
        await Assert.That(frame.Length).IsEqualTo(FlexRayLinkTypeFrame.MinHeaderSize);
    }

    [Test]
    public async Task LargePayload_32Bytes()
    {
        bool ok = AscFlexRayParser.TryParse(
            "1.600000 Fr 1 V9 FF 10 0 0 FFFF x 20 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10 11 12 13 14 15 16 17 18 19 1A 1B 1C 1D 1E 1F 20"u8,
            16, out _, out _, out byte[] frame);

        await Assert.That(ok).IsTrue();
        await Assert.That(frame.Length - FlexRayLinkTypeFrame.MinHeaderSize).IsGreaterThanOrEqualTo(32);
    }

    // ========================================================================
    // Edge cases
    // ========================================================================

    [Test]
    public async Task EmptyLine_ReturnsFalse()
    {
        bool ok = AscFlexRayParser.TryParse(""u8, 16, out _, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task TruncatedLine_ReturnsFalse()
    {
        bool ok = AscFlexRayParser.TryParse("0.100000 Fr"u8, 16, out _, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    // ========================================================================
    // OOM guard — F3: dataLen clamp when payloadLenWords == 0
    // ========================================================================

    /// <summary>
    /// F3 regression (byte-span variant): When <c>payloadLenWords</c> is 0 (unspecified),
    /// the guard <c>dataLen &gt; payloadLenWords * 2</c> is always false and does not
    /// constrain <c>dataLen</c>. Without the clamp a malicious ASC line could declare an
    /// arbitrarily large data length, causing an unbounded heap allocation.
    /// The clamp must cap the resulting frame data to at most MaxPayloadBytes = 254.
    /// </summary>
    [Test]
    public async Task PayloadLenWordsZero_DataLen255_ByteVariant_ClampedTo254()
    {
        System.Text.StringBuilder sb = new("1.000000 Fr 1 V9 01 0 0 0 0000 x 255 ");
        for (int i = 0; i < 255; i++)
        {
            sb.Append("01");
        }

        byte[] lineBytes = System.Text.Encoding.ASCII.GetBytes(sb.ToString());
        bool ok = AscFlexRayParser.TryParse(lineBytes, 16, out _, out _, out byte[] frame);

        await Assert.That(ok).IsFalse();
        await Assert.That(frame.Length).IsEqualTo(0);
    }

    /// <summary>
    /// Negative <c>dataLen</c> must return <c>false</c> without throwing.
    /// </summary>
    [Test]
    public async Task NegativeDataLen_ReturnsFalse()
    {
        bool ok = AscFlexRayParser.TryParse(
            "1.000000 Fr 1 V9 01 0 0 0 0000 x -1"u8,
            16, out _, out _, out _);

        await Assert.That(ok).IsFalse();
    }

    [Test]
    public async Task SpecExampleCycleIs25()
    {
        bool ok = AscFlexRayParser.TryParse(
            "0.042000 Fr 1 V9 4 25 0 1 151 x 4 21 87 22 148"u8,
            10, out _, out _, out byte[] frame);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> payloadSpan);
        byte[] payload = payloadSpan.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)4);
        await Assert.That(fields.Cycle).IsEqualTo((byte)25);
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)151);
        await Assert.That(payload.Length).IsEqualTo(4);
        await Assert.That(payload[0]).IsEqualTo((byte)21);
        await Assert.That(payload[3]).IsEqualTo((byte)148);
    }

    [Test]
    public async Task Cycle1WithEightBytesParses()
    {
        bool ok = AscFlexRayParser.TryParse(
            "0.042000 Fr 1 V9 4 1 0 0 151 x 8 1 2 3 4 5 6 7 8"u8,
            10, out _, out _, out byte[] frame);

        await Assert.That(ok).IsTrue();
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> payloadSpan);
        byte[] payload = payloadSpan.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.Cycle).IsEqualTo((byte)1);
        await Assert.That(payload.Length).IsEqualTo(8);
    }

    [Test]
    public async Task RmsgExampleReadsSlotAndCycle()
    {
        bool ok = AscFlexRayParser.TryParse(
            "0.039255 Fr RMSG 0 0 1 1 4 7 Rx 0 14 5 32 151 Message_2 4 4 27 24 29 241 0 0 0"u8,
            10, out _, out int channel, out byte[] frame);

        await Assert.That(ok).IsTrue();
        await Assert.That(channel).IsEqualTo(1);
        bool parsed = FlexRayLinkTypeFrame.TryParseDataFrame(frame, out FlexRayLinkTypeFrame.Fields fields,
            out ReadOnlySpan<byte> payloadSpan);
        byte[] payload = payloadSpan.ToArray();
        await Assert.That(parsed).IsTrue();
        await Assert.That(fields.ChannelB).IsFalse();
        await Assert.That(fields.FrameId).IsEqualTo((ushort)4);
        await Assert.That(fields.Cycle).IsEqualTo((byte)7);
        await Assert.That(fields.HeaderCrc).IsEqualTo((ushort)151);
        await Assert.That(payload.Length).IsEqualTo(4);
        await Assert.That(payload[0]).IsEqualTo((byte)27);
        await Assert.That(payload[3]).IsEqualTo((byte)241);
    }
}
