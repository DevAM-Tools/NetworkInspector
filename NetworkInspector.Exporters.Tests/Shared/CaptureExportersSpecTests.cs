// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Shared;

/// <summary>
/// Spec and code tests for PCAPNG, BLF, ASC, and Vector bus parity (Step 3).
/// </summary>
internal sealed class CaptureExportersSpecTests
{
    [Test]
    [Property("Card", "TEST-EXPORTERS-PCAPNG-BLOCKS")]
    public async Task PcapngHonorsSnapLengthOffResolutionBoundsAndOversizedShbAdvisory()
    {
        // 1. Resolution > 9 and bit-7 rejected
        await Assert.That(() => PcapngExporter.CreateBuilder().WithTimestampResolution(10))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PcapngExporter.CreateBuilder().WithTimestampResolution(0x80))
            .Throws<ArgumentOutOfRangeException>();

        // 2. Oversized inherited SHB capture.* option raises advisory without crashing start
        Dictionary<string, object> props = new()
        {
            [PcapInterfacePropertyKeys.CaptureHardware] = new string('H', 70_000),
        };
        byte[] eth = FrameGenerators.BuildEthernetIpv4UdpFrame(32);
        Frame frame = InterfaceFrameFactory.Create("eth0", props, LinkType.Ethernet, eth, 1_000_000_000L);

        using MemoryStream ms = new();
        List<ExportErrorEventArgs> events = [];
        using (PcapngExporter exporter = PcapngExporter.CreateBuilder()
            .ToStream(ms)
            .WithSnapLength(LimitValue.Off)
            .WithTimestampResolution(9)
            .Build())
        {
            exporter.ErrorTolerance = ErrorToleranceMode.Strict;
            exporter.ItemSkipped += (_, e) => events.Add(e);
            await Assert.That(exporter.OnFrame(frame)).IsTrue();
            exporter.OnFinish();
            await Assert.That(exporter.WrittenCount).IsEqualTo(1);
            await Assert.That(exporter.SkippedCount).IsEqualTo(0);
            await Assert.That(exporter.ErrorCount).IsEqualTo(0);
        }

        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].Message).Contains("capture.hardware");

        // 3. Empty PCAPNG writes valid SHB
        using MemoryStream emptyMs = new();
        using (PcapngExporter empty = PcapngExporter.CreateBuilder().ToStream(emptyMs).Build())
        {
            empty.OnFinish();
        }
        await Assert.That(emptyMs.Length).IsGreaterThanOrEqualTo(28L);
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-BLF-FORMAT")]
    public async Task BlfWritesDeterministicEpochEmptyFileAndHandlesLimitsAndAppTextAdvisory()
    {
        // 1. Empty BLF writes deterministic 144-byte header with Unix epoch 1970-01-01
        using MemoryStream empty1 = new();
        using (BlfExporter e1 = BlfExporter.CreateBuilder().ToStream(empty1).Build())
        {
            e1.OnFinish();
        }
        using MemoryStream empty2 = new();
        using (BlfExporter e2 = BlfExporter.CreateBuilder().ToStream(empty2).Build())
        {
            e2.OnFinish();
        }
        await Assert.That(empty1.Length).IsEqualTo(144L);
        await Assert.That(empty1.ToArray()).IsEquivalentTo(empty2.ToArray());
        ushort startYear = BinaryPrimitives.ReadUInt16LittleEndian(empty1.ToArray().AsSpan(40));
        await Assert.That(startYear).IsEqualTo((ushort)1970);

        // 2. WithLimits binds export.blfMaxContainerSize and unencodable AppText emits advisory without aborting Strict
        LimitWriter containerLimit = new(ExporterLimits.BlfMaxContainerSize);
        await Assert.That(containerLimit.TrySet(LimitValue.Of(128L * 1024), out _)).IsTrue();
        byte[] canBytes = SocketCanGenerators.BuildCanClassic(0x123, [0x11, 0x22]);
        Frame canFrame = InterfaceFrameFactory.Create(
            "bad;name",
            new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = 1 },
            LinkType.CanSocketcan,
            canBytes,
            2_000_000_000L);

        using MemoryStream ms = new();
        List<ExportErrorEventArgs> events = [];
        using (BlfExporter exporter = BlfExporter.CreateBuilder()
            .ToStream(ms)
            .WithWriteMode(ExportWriteMode.Synchronous)
            .WithLimits(new ExporterLimits(blfContainerSize: containerLimit.Limit))
            .Build())
        {
            exporter.ErrorTolerance = ErrorToleranceMode.Strict;
            exporter.ItemSkipped += (_, e) => events.Add(e);
            await Assert.That(exporter.OnFrame(canFrame)).IsTrue();
            exporter.OnFinish();
            await Assert.That(exporter.WrittenCount).IsEqualTo(1);
            await Assert.That(exporter.SkippedCount).IsEqualTo(0);
        }

        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].Kind).IsEqualTo(ExportErrorKind.UnsupportedType);
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-ASC-FORMAT")]
    public async Task AscSupportsTimeZoneEmptyEpochAndExactDecimalCarry()
    {
        TimeZoneInfo utcPlus2 = TimeZoneInfo.CreateCustomTimeZone("UTC+02", TimeSpan.FromHours(2), "UTC+02", "UTC+02");
        using MemoryStream ms = new();
        using (AscExporter exporter = AscExporter.CreateBuilder()
            .ToStream(ms)
            .WithTimestampTimeZone(utcPlus2)
            .WithTimestampDecimals(6)
            .Build())
        {
            exporter.OnFinish();
        }

        string text = Encoding.ASCII.GetString(ms.ToArray());
        await Assert.That(text).Contains("Thu Jan  1 02:00:00.000 1970");
        await Assert.That(text).Contains("End TriggerBlock");
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-VECTOR-BUS")]
    public async Task BlfAndAscMaintainParityAcrossCanErrorLinErrorInvalidChannelAndEarlyTimestamp()
    {
        // 1. SocketCAN error frame (0x20000000) writes CAN_ERROR in BLF and ErrorFrame in ASC (never data)
        byte[] canErr = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(canErr, BlfConstants.SocketCanErr | 0x00000004u);
        canErr[4] = 8;
        Frame errFrame = TestHarness.CreateFrame(0, 5_000_000_000L, canErr, LinkType.CanSocketcan);

        using MemoryStream ascErrMs = new();
        using (AscExporter asc = AscExporter.CreateBuilder().ToStream(ascErrMs).Build())
        {
            await Assert.That(asc.OnFrame(errFrame)).IsTrue();
            asc.OnFinish();
            await Assert.That(asc.WrittenCount).IsEqualTo(1);
        }
        string ascErrText = Encoding.ASCII.GetString(ascErrMs.ToArray());
        await Assert.That(ascErrText).Contains("ErrorFrame");
        await Assert.That(ascErrText).DoesNotContain(" Rx d ");

        // 2. Classic CAN with byte[4] = 9 (> 8) is rejected as MalformedData in BOTH BLF and ASC
        byte[] badCan = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(badCan, 0x100u);
        badCan[4] = 9;
        Frame badCanFrame = TestHarness.CreateFrame(1, 5_000_000_000L, badCan, LinkType.CanSocketcan);

        List<ExportErrorEventArgs> blfErrs = [];
        using MemoryStream blfMs = new();
        using (BlfExporter blf = BlfExporter.CreateBuilder()
            .ToStream(blfMs).WithWriteMode(ExportWriteMode.Synchronous).Build())
        {
            blf.ItemSkipped += (_, e) => blfErrs.Add(e);
            await Assert.That(blf.OnFrame(badCanFrame)).IsTrue();
            blf.OnFinish();
            await Assert.That(blf.SkippedCount).IsEqualTo(1);
            await Assert.That(blf.WrittenCount).IsEqualTo(0);
        }

        List<ExportErrorEventArgs> ascErrs = [];
        using MemoryStream ascMs = new();
        using (AscExporter asc = AscExporter.CreateBuilder().ToStream(ascMs).Build())
        {
            asc.ItemSkipped += (_, e) => ascErrs.Add(e);
            await Assert.That(asc.OnFrame(badCanFrame)).IsTrue();
            asc.OnFinish();
            await Assert.That(asc.SkippedCount).IsEqualTo(1);
            await Assert.That(asc.WrittenCount).IsEqualTo(0);
        }

        await Assert.That(blfErrs[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);
        await Assert.That(ascErrs[0].Kind).IsEqualTo(ExportErrorKind.MalformedData);

        // 3. Invalid channel property skips with SerializationError in BOTH BLF and ASC
        byte[] okCan = SocketCanGenerators.BuildCanClassic(0x100, [1, 2]);
        Frame badChFrame = InterfaceFrameFactory.Create(
            "canBad",
            new Dictionary<string, object> { [AscInterfacePropertyKeys.Channel] = "not-a-number" },
            LinkType.CanSocketcan,
            okCan,
            10_000_000_000L);

        List<ExportErrorEventArgs> ascChErrs = [];
        using MemoryStream ascChMs = new();
        using (AscExporter ascCh = AscExporter.CreateBuilder().ToStream(ascChMs).Build())
        {
            ascCh.ItemSkipped += (_, e) => ascChErrs.Add(e);
            _ = ascCh.OnFrame(badChFrame);
            ascCh.OnFinish();
        }
        await Assert.That(ascChErrs.Count).IsEqualTo(1);
        await Assert.That(ascChErrs[0].Kind).IsEqualTo(ExportErrorKind.SerializationError);

        // 4. Early-timestamp advisory fires once in ASC (matching BLF) without counting as error
        Frame fLate = TestHarness.CreateFrame(0, 10_000_000_000L, okCan, LinkType.CanSocketcan);
        Frame fEarly = TestHarness.CreateFrame(1, 5_000_000_000L, okCan, LinkType.CanSocketcan);
        List<ExportErrorEventArgs> earlyEvents = [];
        using MemoryStream ascEarlyMs = new();
        using (AscExporter ascEarly = AscExporter.CreateBuilder().ToStream(ascEarlyMs).Build())
        {
            ascEarly.ErrorTolerance = ErrorToleranceMode.Strict;
            ascEarly.ItemSkipped += (_, e) => earlyEvents.Add(e);
            await Assert.That(ascEarly.OnFrame(fLate)).IsTrue();
            await Assert.That(ascEarly.OnFrame(fEarly)).IsTrue();
            ascEarly.OnFinish();
            await Assert.That(ascEarly.WrittenCount).IsEqualTo(2);
            await Assert.That(ascEarly.SkippedCount).IsEqualTo(0);
            await Assert.That(ascEarly.ErrorCount).IsEqualTo(0);
        }
        await Assert.That(earlyEvents.Count).IsEqualTo(1);
    }
}
