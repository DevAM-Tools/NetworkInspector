// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Shared;

/// <summary>
/// Spec verification tests for <c>TEST-EXPORTERS-ERRORS</c>: verifies start, item, advisory, packet-0
/// <see cref="ExportErrorKind.StackMismatch"/>, and finish errors across all nine exporters in both
/// <see cref="ErrorToleranceMode.Tolerant"/> and <see cref="ErrorToleranceMode.Strict"/>, uniform 0-based
/// <c>ItemIndex</c> on finish errors, and 32-scalar sanitization of untrusted text.
/// </summary>
internal sealed class ExporterErrorsSpecTests
{
    #region Helpers

    private sealed class AlwaysFailOpenTarget : IExportTarget
    {
        public bool TryOpenWrite(ExportEntryName entry, [NotNullWhen(true)] out Stream? stream, out string error)
        {
            stream = null;
            error = "simulated open failure";
            return false;
        }
    }

    private sealed class FailOnFlushTarget : IExportTarget
    {
        public bool TryOpenWrite(ExportEntryName entry, [NotNullWhen(true)] out Stream? stream, out string error)
        {
            stream = new FailOnFlushStream();
            error = string.Empty;
            return true;
        }
    }

    private sealed class FailOnFlushStream : Stream
    {
        private readonly MemoryStream _Inner = new();
        private bool _Written;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _Inner.Length;
        public override long Position
        {
            get => _Inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            if (_Written)
            {
                throw new IOException("simulated flush failure");
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            _Written = true;
            _Inner.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _Inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    #endregion

    [Test]
    [Property("Card", "TEST-EXPORTERS-ERRORS")]
    public async Task StartErrorReportsOnceAndStopsInBothModesAcrossAllNineExporters()
    {
        Frame[] frames = PacketGenerators.CreateEthernetFrames(1);
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(1);

        foreach (ErrorToleranceMode mode in new[] { ErrorToleranceMode.Tolerant, ErrorToleranceMode.Strict })
        {
            AlwaysFailOpenTarget failingTarget = new();

            // 1-3. Frame exporters
            {
                using PcapngExporter exp = PcapngExporter.CreateBuilder().ToTarget(failingTarget).Build();
                await _AssertStartFailureFrame(exp, frames[0], mode);
            }

            {
                using BlfExporter exp = BlfExporter.CreateBuilder().ToTarget(failingTarget)
                    .WithWriteMode(ExportWriteMode.Synchronous).Build();
                await _AssertStartFailureFrame(exp, frames[0], mode);
            }

            {
                using AscExporter exp = AscExporter.CreateBuilder().ToTarget(failingTarget).Build();
                await _AssertStartFailureFrame(exp, frames[0], mode);
            }

            // 4-8. Stream/target packet exporters
            {
                using TextExporter exp = TextExporter.CreateBuilder().ToTarget(failingTarget).Build();
                await _AssertStartFailurePacket(exp, packets[0], mode);
            }

            {
                using CsvExporter exp = CsvExporter.CreateBuilder().ToTarget(failingTarget).Build();
                await _AssertStartFailurePacket(exp, packets[0], mode);
            }

            {
                using JsonExporter exp = JsonExporter.CreateBuilder().ToTarget(failingTarget).Build();
                await _AssertStartFailurePacket(exp, packets[0], mode);
            }

            {
                using PbfExporter exp = PbfExporter.CreateBuilder().ToTarget(failingTarget)
                    .WithWriteMode(ExportWriteMode.Synchronous).Build();
                await _AssertStartFailurePacket(exp, packets[0], mode);
            }

            {
                using ParquetExporter exp = ParquetExporter.CreateBuilder().ToTarget(failingTarget)
                    .WithWriteMode(ExportWriteMode.Synchronous).WithMaxPacketsPerBlock(1).Build();
                await _AssertStartFailurePacket(exp, packets[0], mode);
            }

            // 9. DuckDB (missing parent directory triggers start failure)
            {
                using TestDir dir = new("err_duckdb_start");
                string badPath = Path.Combine(dir.DirectoryPath, "missing_sub", "out.duckdb");
                using DuckDbExporter exp = DuckDbExporter.CreateBuilder().ToFile(badPath)
                    .WithWriteMode(ExportWriteMode.Synchronous).WithMaxPacketsPerBlock(1).Build();
                await _AssertStartFailurePacket(exp, packets[0], mode);
            }
        }
    }

    private static async Task _AssertStartFailureFrame<T>(T exporter, Frame frame, ErrorToleranceMode mode)
        where T : IFrameListener, IErrorTolerantExporter
    {
        exporter.ErrorTolerance = mode;
        List<ExportErrorEventArgs> events = [];
        exporter.ItemSkipped += (_, e) => events.Add(e);

        bool accepted = exporter.OnFrame(frame);
        exporter.OnFinish();

        await Assert.That(accepted).IsFalse();
        await Assert.That(exporter.ErrorCount).IsGreaterThanOrEqualTo(1);
        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].ItemIndex).IsEqualTo(0);
    }

    private static async Task _AssertStartFailurePacket<T>(T exporter, Packet packet, ErrorToleranceMode mode)
        where T : IPacketListener, IErrorTolerantExporter
    {
        exporter.ErrorTolerance = mode;
        List<ExportErrorEventArgs> events = [];
        exporter.ItemSkipped += (_, e) => events.Add(e);

        bool accepted = exporter.OnPacket(packet);
        exporter.OnFinish();

        await Assert.That(accepted).IsFalse();
        await Assert.That(exporter.ErrorCount).IsGreaterThanOrEqualTo(1);
        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].ItemIndex).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-ERRORS")]
    public async Task StrictItemErrorsNotifyOnceAndAdvisoriesNeverAbortStrict()
    {
        // Advisory test in Strict mode: PCAPNG snap truncation emits an advisory without aborting or counting.
        {
            MemoryExportTarget target = new();
            using PcapngExporter exp = PcapngExporter.CreateBuilder()
                .ToTarget(target)
                .WithSnapLength(LimitValue.Of(16))
                .Build();
            exp.ErrorTolerance = ErrorToleranceMode.Strict;
            List<ExportErrorEventArgs> events = [];
            exp.ItemSkipped += (_, e) => events.Add(e);

            Frame[] frames = PacketGenerators.CreateEthernetFrames(2);
            bool first = exp.OnFrame(frames[0]);
            bool second = exp.OnFrame(frames[1]);
            exp.OnFinish();

            await Assert.That(first).IsTrue();
            await Assert.That(second).IsTrue();
            await Assert.That(exp.WrittenCount).IsEqualTo(2);
            await Assert.That(exp.SkippedCount).IsEqualTo(0);
            await Assert.That(exp.ErrorCount).IsEqualTo(0);
            await Assert.That(events.Count).IsEqualTo(1);
        }

        // Strict item error notifies exactly once and stops on item 0 across frame and packet exporters.
        {
            FrameInterfaceRegistry reg = new();
            Frame badLinkFrame = Frame.Create(
                0, Timestamp.FromNanos(1_000), new byte[14], (LinkType)0x10000, FrameInterfaceId.Invalid, reg).Value;
            MemoryExportTarget target = new();
            using PcapngExporter exp = PcapngExporter.CreateBuilder().ToTarget(target).Build();
            exp.ErrorTolerance = ErrorToleranceMode.Strict;
            List<ExportErrorEventArgs> events = [];
            exp.ItemSkipped += (_, e) => events.Add(e);

            bool accepted = exp.OnFrame(badLinkFrame);
            exp.OnFinish();

            await Assert.That(accepted).IsFalse();
            await Assert.That(exp.ErrorCount).IsEqualTo(1);
            await Assert.That(exp.SkippedCount).IsEqualTo(1);
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].ItemIndex).IsEqualTo(0);
        }

        // Packet exporters (Text, CSV, JSON, PBF, Parquet, DuckDB): Strict on faulty deferred text notifies once.
        using CustomFieldPacketFactory factory = new();
        Packet faulty = factory.Create(1, "boom", faultyText: true);

        await _AssertStrictPacketItemError(
            t => TextExporter.CreateBuilder().ToTarget(t).Build(), faulty);
        await _AssertStrictPacketItemError(
            t => CsvExporter.CreateBuilder().ToTarget(t)
                .WithContent(CsvExporter.ContentTemplate with { Shape = ExportShape.Hierarchy }).Build(),
            faulty);
        await _AssertStrictPacketItemError(
            t => JsonExporter.CreateBuilder().ToTarget(t).Build(), faulty);
        await _AssertStrictPacketItemError(
            t => PbfExporter.CreateBuilder().ToTarget(t).WithWriteMode(ExportWriteMode.Synchronous).Build(), faulty);
        await _AssertStrictPacketItemError(
            t => ParquetExporter.CreateBuilder().ToTarget(t).WithWriteMode(ExportWriteMode.Synchronous).Build(),
            faulty);

        using TestDir duckDir = new("err_duck_strict_item");
        using (DuckDbExporter duck = DuckDbExporter.CreateBuilder()
            .ToFile(duckDir.FilePath("strict.duckdb"))
            .WithWriteMode(ExportWriteMode.Synchronous)
            .Build())
        {
            duck.ErrorTolerance = ErrorToleranceMode.Strict;
            List<ExportErrorEventArgs> events = [];
            duck.ItemSkipped += (_, e) => events.Add(e);

            bool accepted = duck.OnPacket(faulty);
            duck.OnFinish();

            await Assert.That(accepted).IsFalse();
            await Assert.That(duck.ErrorCount).IsEqualTo(1);
            await Assert.That(duck.SkippedCount).IsEqualTo(1);
            await Assert.That(events.Count).IsEqualTo(1);
        }
    }

    private static async Task _AssertStrictPacketItemError<T>(Func<MemoryExportTarget, T> create, Packet faulty)
        where T : IPacketListener, IErrorTolerantExporter, IDisposable
    {
        MemoryExportTarget target = new();
        using T exporter = create(target);
        exporter.ErrorTolerance = ErrorToleranceMode.Strict;
        List<ExportErrorEventArgs> events = [];
        exporter.ItemSkipped += (_, e) => events.Add(e);

        bool accepted = exporter.OnPacket(faulty);
        exporter.OnFinish();

        await Assert.That(accepted).IsFalse();
        await Assert.That(exporter.ErrorCount).IsEqualTo(1);
        await Assert.That(exporter.SkippedCount).IsEqualTo(1);
        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].ItemIndex).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-ERRORS")]
    public async Task PacketZeroStackMismatchCreatesNoOutputAcrossAllSixPacketExporters()
    {
        using CustomFieldPacketFactory factoryA = new();
        using CustomFieldPacketFactory factoryB = new();
        ExportContent selectedOnA = factoryA.SelectFields("tst.number");
        Packet packetFromB = factoryB.Create(42, "other");

        await _AssertPacket0StackMismatch(
            t => TextExporter.CreateBuilder().ToTarget(t).WithContent(selectedOnA).Build(), packetFromB);
        await _AssertPacket0StackMismatch(
            t => CsvExporter.CreateBuilder().ToTarget(t).WithContent(selectedOnA).Build(), packetFromB);
        await _AssertPacket0StackMismatch(
            t => JsonExporter.CreateBuilder().ToTarget(t).WithContent(selectedOnA).Build(), packetFromB);
        await _AssertPacket0StackMismatch(
            t => PbfExporter.CreateBuilder().ToTarget(t).WithContent(selectedOnA)
                .WithWriteMode(ExportWriteMode.Synchronous).Build(),
            packetFromB);
        await _AssertPacket0StackMismatch(
            t => ParquetExporter.CreateBuilder().ToTarget(t).WithContent(selectedOnA)
                .WithWriteMode(ExportWriteMode.Synchronous).Build(),
            packetFromB);

        using TestDir duckDir = new("err_duck_mismatch");
        string dbPath = duckDir.FilePath("mismatch.duckdb");
        using (DuckDbExporter duck = DuckDbExporter.CreateBuilder().ToFile(dbPath).WithContent(selectedOnA)
            .WithWriteMode(ExportWriteMode.Synchronous).Build())
        {
            List<ExportErrorEventArgs> events = [];
            duck.ItemSkipped += (_, e) => events.Add(e);
            bool accepted = duck.OnPacket(packetFromB);
            duck.OnFinish();

            await Assert.That(accepted).IsFalse();
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].Kind).IsEqualTo(ExportErrorKind.StackMismatch);
            await Assert.That(events[0].ItemIndex).IsEqualTo(0);
        }

        await Assert.That(File.Exists(dbPath)).IsFalse();
    }

    private static async Task _AssertPacket0StackMismatch<T>(
        Func<MemoryExportTarget, T> create, Packet wrongStackPacket)
        where T : IPacketListener, IErrorTolerantExporter, IDisposable
    {
        MemoryExportTarget target = new();
        using T exporter = create(target);
        List<ExportErrorEventArgs> events = [];
        exporter.ItemSkipped += (_, e) => events.Add(e);

        bool accepted = exporter.OnPacket(wrongStackPacket);
        exporter.OnFinish();

        await Assert.That(accepted).IsFalse();
        await Assert.That(events.Count).IsEqualTo(1);
        await Assert.That(events[0].Kind).IsEqualTo(ExportErrorKind.StackMismatch);
        await Assert.That(events[0].ItemIndex).IsEqualTo(0);
        await Assert.That(target.EntryNames.Count).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-ERRORS")]
    public async Task FinishErrorsReportZeroBasedInputIndexAndUntrustedTextIsSanitized()
    {
        // Finish error on a stream that fails during OnFinish() must report ItemIndex == 0 (never -1).
        Packet[] packets = PacketGenerators.CreateEthernetUdpPackets(1);
        {
            FailOnFlushTarget target = new();
            using TextExporter exp = TextExporter.CreateBuilder().ToTarget(target).Build();
            List<ExportErrorEventArgs> events = [];
            exp.ItemSkipped += (_, e) => events.Add(e);
            exp.OnPacket(packets[0]);
            exp.OnFinish();
            await Assert.That(events.Count).IsGreaterThanOrEqualTo(1);
            await Assert.That(events[^1].ItemIndex).IsEqualTo(0);
        }

        {
            FailOnFlushTarget target = new();
            using CsvExporter exp = CsvExporter.CreateBuilder().ToTarget(target).Build();
            List<ExportErrorEventArgs> events = [];
            exp.ItemSkipped += (_, e) => events.Add(e);
            exp.OnPacket(packets[0]);
            exp.OnFinish();
            await Assert.That(events.Count).IsGreaterThanOrEqualTo(1);
            await Assert.That(events[^1].ItemIndex).IsEqualTo(0);
        }

        {
            FailOnFlushTarget target = new();
            using JsonExporter exp = JsonExporter.CreateBuilder().ToTarget(target).Build();
            List<ExportErrorEventArgs> events = [];
            exp.ItemSkipped += (_, e) => events.Add(e);
            exp.OnPacket(packets[0]);
            exp.OnFinish();
            await Assert.That(events.Count).IsGreaterThanOrEqualTo(1);
            await Assert.That(events[^1].ItemIndex).IsEqualTo(0);
        }

        {
            Frame[] frames = PacketGenerators.CreateEthernetFrames(1);
            FailOnFlushTarget target = new();
            using AscExporter exp = AscExporter.CreateBuilder().ToTarget(target).Build();
            List<ExportErrorEventArgs> events = [];
            exp.ItemSkipped += (_, e) => events.Add(e);
            exp.OnFrame(frames[0]);
            exp.OnFinish();
            await Assert.That(events.Count).IsGreaterThanOrEqualTo(1);
            await Assert.That(events[^1].ItemIndex).IsEqualTo(0);
        }

        // Hostile field name with ANSI escape, CR/LF, U+2028, U+2029, bidi override U+202E, and > 32 scalars.
        using CustomFieldPacketFactory factory = new();
        string hostile = "\x1B[31m\r\n\u2028\u2029\u202Eabcdefghijklmnopqrstuvwxyz0123456789";
        bool created = FieldSelection.TryCreate(
            factory.Stack, [new FieldRequest(hostile)], Occurrences.All, out _, out FieldSelectionError err);

        await Assert.That(created).IsFalse();
        await Assert.That(err.Message).Contains("\uFFFD");
        await Assert.That(err.Message).Contains("…");
        await Assert.That(err.Message).DoesNotContain("\x1B");
        await Assert.That(err.Message).DoesNotContain("\r");
        await Assert.That(err.Message).DoesNotContain("\n");
        await Assert.That(err.Message).DoesNotContain("\u2028");
        await Assert.That(err.Message).DoesNotContain("\u2029");
        await Assert.That(err.Message).DoesNotContain("\u202E");

        // Zero-item finish error reports ItemIndex == 0 (never -1) across PCAPNG, PBF, Parquet, and DuckDB.
        {
            AlwaysFailOpenTarget fail = new();
            using PcapngExporter pcapng = PcapngExporter.CreateBuilder().ToTarget(fail).Build();
            List<ExportErrorEventArgs> events = [];
            pcapng.ItemSkipped += (_, e) => events.Add(e);
            pcapng.OnFinish();
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].ItemIndex).IsEqualTo(0);
        }

        {
            AlwaysFailOpenTarget fail = new();
            using PbfExporter pbf = PbfExporter.CreateBuilder().ToTarget(fail).Build();
            List<ExportErrorEventArgs> events = [];
            pbf.ItemSkipped += (_, e) => events.Add(e);
            pbf.OnFinish();
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].ItemIndex).IsEqualTo(0);
        }

        {
            AlwaysFailOpenTarget fail = new();
            using ParquetExporter parquet = ParquetExporter.CreateBuilder().ToTarget(fail).Build();
            List<ExportErrorEventArgs> events = [];
            parquet.ItemSkipped += (_, e) => events.Add(e);
            parquet.OnFinish();
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].ItemIndex).IsEqualTo(0);
        }

        // BLF invalid channel value with hostile controls/bidi is sanitized and capped to 32 scalars.
        {
            Frame frame = InterfaceFrameFactory.Create(
                "CAN 1",
                new Dictionary<string, object> { [BlfInterfacePropertyKeys.Channel] = hostile },
                LinkType.CanSocketcan,
                new byte[16],
                1_000L);
            MemoryExportTarget target = new();
            using BlfExporter blf = BlfExporter.CreateBuilder().ToTarget(target)
                .WithWriteMode(ExportWriteMode.Synchronous).Build();
            List<ExportErrorEventArgs> events = [];
            blf.ItemSkipped += (_, e) => events.Add(e);
            blf.OnFrame(frame);
            blf.OnFinish();

            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].Message).Contains("\uFFFD");
            await Assert.That(events[0].Message).Contains("…");
            await Assert.That(events[0].Message).DoesNotContain("\u202E");
            await Assert.That(events[0].Message).DoesNotContain("\n");
        }

        // BLF FlexRay reports distinct messages for header < 7 B, type_index != 0x01, and truncated payload.
        {
            FrameInterfaceRegistry reg = new();
            Frame shortFr = Frame.Create(0, Timestamp.FromNanos(1_000), new byte[4], LinkType.Flexray,
                FrameInterfaceId.Invalid, reg).Value;
            Frame badTypeFr = Frame.Create(1, Timestamp.FromNanos(2_000), new byte[] { 0x02, 0, 0, 0, 0, 0, 0 },
                LinkType.Flexray, FrameInterfaceId.Invalid, reg).Value;
            // type_index=0x01, payload_len field (bits 7..1 of byte 4) = 4 words = 8 bytes declared, 0 bytes present.
            Frame truncFr = Frame.Create(2, Timestamp.FromNanos(3_000), new byte[] { 0x01, 0, 0, 0, 0x08, 0, 0 },
                LinkType.Flexray, FrameInterfaceId.Invalid, reg).Value;
            MemoryExportTarget target = new();
            using BlfExporter blf = BlfExporter.CreateBuilder().ToTarget(target)
                .WithWriteMode(ExportWriteMode.Synchronous).Build();
            List<ExportErrorEventArgs> events = [];
            blf.ItemSkipped += (_, e) => events.Add(e);
            blf.OnFrame(shortFr);
            blf.OnFrame(badTypeFr);
            blf.OnFrame(truncFr);
            blf.OnFinish();

            await Assert.That(events.Count).IsEqualTo(3);
            await Assert.That(events[0].Message).Contains("7-byte");
            await Assert.That(events[1].Message).Contains("type_index");
            await Assert.That(events[2].Message).Contains("truncated");
        }

        // AscExporter.Builder accepts WithLimits(ExporterLimits) and rejects null.
        {
            MemoryExportTarget target = new();
            using AscExporter asc = AscExporter.CreateBuilder().ToTarget(target)
                .WithLimits(new()).Build();
            asc.OnFinish();
            await Assert.That(static () => AscExporter.CreateBuilder().WithLimits(null!))
                .Throws<ArgumentNullException>();
        }
    }
}
