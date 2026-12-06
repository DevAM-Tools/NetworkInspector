// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Asc;

/// <summary>
/// The trust-boundary limits of the ASC readers (declared on <see cref="AscSource"/>, carried by
/// <see cref="AscSourceOptions"/>)
/// and the reports that replaced silent drops and clamps: each limit at its value (accepted), one above (refused, the
/// sentence
/// names the key, the value, and the limit), <c>off</c>, and the default, in the in-memory, disk and stream readers;
/// tolerant
/// reads skip and report, strict reads stop with the same sentence, and nothing throws.
/// </summary>
internal sealed class AscLimitsTests
{
    #region Helpers

    /// <summary>The smallest value of both ASC size limits, 8 KiB.</summary>
    private const int _Min = 8 * 1024;

    private const string _Header = "base hex timestamps absolute\n";

    /// <summary>The ways a test opens one capture: both backends of the file source, a stream, a trickling
    /// stream.</summary>
    public static IEnumerable<Func<string>> Readers() => [() => "memory", () => "disk", () => "stream", () => "trickle"];

    /// <summary>A source and the temporary file it reads (disk backend only).</summary>
    private sealed class Opened(IFrameSource source, TempCaptureFile? file) : IDisposable
    {
        internal IFrameSource Source { get; } = source;

        public void Dispose()
        {
            Source.Dispose();
            file?.Dispose();
        }
    }

    /// <summary>A stream that returns at most a few bytes per read, so every line straddles the read chunks.</summary>
    private sealed class TrickleStream(byte[] data, int step, Action<int>? afterRead = null) : Stream
    {
        private int _Position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int n = Math.Min(Math.Min(buffer.Length, step), data.Length - _Position);
            data.AsSpan(_Position, n).CopyTo(buffer);
            _Position += n;
            afterRead?.Invoke(_Position);
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Opens <paramref name="text"/> with the reader <paramref name="reader"/>.</summary>
    private static Opened _Open(string reader, string text, AscSourceOptions options)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        switch (reader)
        {
            case "memory":
                return new Opened(AscSource.FromData(bytes, "limits", options), null);
            case "disk":
            {
                TempCaptureFile file = new(bytes, ".asc");
                AscSourceOptions disk = new()
                {
                    MaxPreloadSize = LimitValue.Of(0),
                    LineLengthLimitValue = options.LineLengthLimitValue,
                    MaxEthernetRecordSize = options.MaxEthernetRecordSize,
                    ErrorTolerance = options.ErrorTolerance,
                };
                return new Opened(AscSource.Open(file.Path, disk), file);
            }

            case "stream":
                return new Opened(AscStreamSource.FromStream(new MemoryStream(bytes), "limits", options: options), null);
            default:
                return new Opened(AscStreamSource.FromStream(new TrickleStream(bytes, 7), "limits", options: options), null);
        }
    }

    /// <summary>Reads every frame and collects every report of a source.</summary>
    private static (List<Frame> Frames, List<FrameReadErrorEventArgs> Errors) _ReadAll(IFrameSource source)
    {
        List<FrameReadErrorEventArgs> errors = [];
        ((IErrorTolerantFrameSource)source).FrameSkipped += (_, e) => errors.Add(e);
        _ = SourceTestFixture.InitializeAndStartSource(source);
        List<Frame> frames = [];
        while (source.NextFrame() is Frame frame)
        {
            frames.Add(frame);
        }

        return (frames, errors);
    }

    /// <summary>A CAN line padded with trailing blanks to exactly <paramref name="length"/> bytes, without its line
    /// end.</summary>
    private static string _CanLine(string time, uint id, int length)
    {
        string line = Invariant($"{time} 1 {id:X3} Rx d 1 AA");
        return line.PadRight(length);
    }

    /// <summary>
    /// A 1518-byte Ethernet packet written one byte per line, whose record measure (lines without line ends, plus one
    /// per
    /// joining line feed) is exactly <paramref name="recordSize"/>: the packet line is padded with trailing blanks.
    /// </summary>
    private static string _Packet(int recordSize, string lineEnd)
    {
        const string first = "0.500000 ETH 1 Rx 5EE:";
        int padding = recordSize - first.Length - (1518 * 3);
        StringBuilder text = new();
        _ = text.Append(first).Append(' ', padding).Append(lineEnd);
        for (int i = 0; i < 1518; i++)
        {
            _ = text.Append("AA").Append(lineEnd);
        }

        return text.ToString();
    }

    #endregion

    [Test]
    public async Task CancelledEthernetContinuationResumesTheSameFrame()
    {
        string text = _Header + _Packet(_Min, "\n") + "1.000000 1 101 Rx d 1 BB\n";
        byte[] data = Encoding.Latin1.GetBytes(text);
        using CancellationTokenSource cancel = new();
        using TrickleStream input = new(data, 32, position =>
        {
            if (position >= 4096)
            {
                cancel.Cancel();
            }
        });
        using AscStreamSource source = AscStreamSource.FromStream(input);
        SourceTestFixture.InitializeAndStartSource(source);
        await Assert.That(() => source.NextFrame(cancel.Token)).Throws<OperationCanceledException>();
        Frame packet = source.NextFrame()!.Value;
        await Assert.That(packet.Data.Length).IsEqualTo(1518);
        await Assert.That(packet.Data.Span.IndexOfAnyExcept((byte)0xAA)).IsEqualTo(-1);
        await Assert.That(source.NextFrame()!.Value.Data.Span[8]).IsEqualTo((byte)0xBB);
        await Assert.That(source.NextFrame()).IsNull();
    }

    #region Declarations

    [Test]
    [Arguments("asc.maxPreloadSize", 256L << 20, 0L, -1L)]
    [Arguments("asc.maxLineLength", 64L << 10, 8L << 10, 64L << 20)]
    [Arguments("asc.maxEthernetRecordSize", 32L << 10, 8L << 10, 16L << 20)]
    public async Task EveryLimitHasTheAgreedDefaultRangeAndOff(string key, long defaultValue, long minimum,
        long maximum)
    {
        LimitDefinition[] limits =
            [AscSource.MaxPreloadSizeLimit, AscSource.MaxLineLengthLimit, AscSource.MaxEthernetRecordSizeLimit];

        LimitDefinition definition = limits.Single(d => d.Key == key);

        await Assert.That(definition.Default).IsEqualTo(defaultValue);
        await Assert.That(definition.Minimum).IsEqualTo(minimum);
        await Assert.That(definition.Maximum).IsEqualTo(maximum < 0
            ? Array.MaxLength
            : maximum);
        await Assert.That(definition.AllowOff).IsTrue();
        await Assert.That(definition.ReadOnly).IsFalse();
        await Assert.That(definition.Group).IsEqualTo("asc");
    }

    [Test]
    public async Task OptionsStartFromTheDeclaredDefaultsAndAcceptOffAndTheEndsOfTheRange()
    {
        AscSourceOptions defaults = new();
        AscSourceOptions off = new() { LineLengthLimitValue = LimitValue.Off, MaxEthernetRecordSize = LimitValue.Off };
        AscSourceOptions low = new() { LineLengthLimitValue = LimitValue.Of(_Min), MaxEthernetRecordSize = LimitValue
            .Of(_Min) };
        AscSourceOptions high = new()
        {
            LineLengthLimitValue = LimitValue.Of(64L << 20),
            MaxEthernetRecordSize = LimitValue.Of(16L << 20),
        };

        await Assert.That(defaults.LineLengthLimitValue).IsEqualTo(LimitValue.Of(64L << 10));
        await Assert.That(defaults.MaxEthernetRecordSize).IsEqualTo(LimitValue.Of(32L << 10));
        await Assert.That(off.LineLengthLimitValue.IsOff && off.MaxEthernetRecordSize.IsOff).IsTrue();
        await Assert.That(low.LineLengthLimitValue.Value + low.MaxEthernetRecordSize.Value).IsEqualTo(2L * _Min);
        await Assert.That(high.LineLengthLimitValue.Value).IsEqualTo(64L << 20);
    }

    [Test]
    [Arguments("LineLengthLimitValue", _Min - 1L)]
    [Arguments("LineLengthLimitValue", (64L << 20) + 1)]
    [Arguments("MaxEthernetRecordSize", _Min - 1L)]
    [Arguments("MaxEthernetRecordSize", (16L << 20) + 1)]
    public async Task OptionsRefuseAValueOutsideTheRangeNamingTheKey(string property, long value)
    {
        LimitValue limit = LimitValue.Of(value);
        Func<AscSourceOptions> create = property == "LineLengthLimitValue"
            ? () => new AscSourceOptions { LineLengthLimitValue = limit }
            : () => new AscSourceOptions { MaxEthernetRecordSize = limit };

        ArgumentOutOfRangeException? refused = await Assert.That(() => create()).Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.Message).Contains("asc.");
    }

    #endregion

    #region Line limit

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task LineAtTheLimitIsReadAndOneAboveIsSkippedWithTheHitSentence(string reader)
    {
        string text = _Header + _CanLine("0.100000", 0x100, _Min) + "\r\n" + _CanLine("0.200000", 0x101, _Min + 1) + "\n"
            + "0.300000 1 102 Rx d 1 CC\n";
        long skippedOffset = _Header.Length + _Min + 2;
        using Opened opened = _Open(reader, text, new AscSourceOptions { LineLengthLimitValue = LimitValue.Of(_Min) });

        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].FileOffset).IsEqualTo(skippedOffset);
        await Assert.That(errors[0].Message)
            .StartsWith(Invariant($"ASC line at offset {skippedOffset} has 8193 B and was skipped."));
        await Assert.That(errors[0].Message).Contains("Limit: 8 KiB (setting asc.maxLineLength).");
        await Assert.That(errors[0].Message).Contains("ni settings set asc.maxLineLength");
        await Assert.That(((IErrorTolerantFrameSource)opened.Source).SkippedFrameCount).IsEqualTo(1);
    }

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task HeaderLineAboveTheLimitIsSkippedAndTheHeaderGoesOn(string reader)
    {
        string text = "// " + new string('x', _Min) + "\n" + _Header + "0.100000 1 100 Rx d 1 AA\n";
        using Opened opened = _Open(reader, text, new AscSourceOptions { LineLengthLimitValue = LimitValue.Of(_Min) });

        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).StartsWith("ASC line at offset 0 has 8195 B and was skipped.");
    }

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task StrictReadStopsAtTheLineLimitWithoutThrowing(string reader)
    {
        string text = _Header + _CanLine("0.100000", 0x100, _Min + 1) + "\n" + "0.200000 1 101 Rx d 1 BB\n";
        AscSourceOptions options = new() { LineLengthLimitValue = LimitValue.Of(_Min), ErrorTolerance =
            ErrorToleranceMode.Strict };
        using Opened opened = _Open(reader, text, options);

        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).Contains("setting asc.maxLineLength");
    }

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task LineLimitOffReadsALongLineAndTheDefaultRefusesIt(string reader)
    {
        string text = _Header + _CanLine("0.100000", 0x100, (64 * 1024) + 1) + "\n"
            + _CanLine("0.200000", 0x101, 64 * 1024) + "\n";
        using Opened off = _Open(reader, text, new AscSourceOptions { LineLengthLimitValue = LimitValue.Off });
        using Opened standard = _Open(reader, text, new());

        (List<Frame> offFrames, List<FrameReadErrorEventArgs> offErrors) = _ReadAll(off.Source);
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(standard.Source);

        await Assert.That(offFrames.Count).IsEqualTo(2);
        await Assert.That(offErrors.Count).IsEqualTo(0);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).Contains("has 65537 B and was skipped. Limit: 64 KiB (setting asc.maxLineLength).");
    }

    [Test]
    [Arguments(1)]
    [Arguments(7)]
    [Arguments(8193)]
    [Arguments(1 << 22)]
    public async Task LineReaderHoldsTheLimitWhereverTheLineLiesInTheChunks(int step)
    {
        // Every read returns at most `step` bytes: with 1 or 7 every line straddles chunks, with 4 MiB none does.
        byte[] data = Encoding.ASCII.GetBytes(new string('a', _Min) + "\r\n" + new string('b', _Min + 1) + "\n" + "c");
        AscChunkLineReader reader = new((buffer, position) =>
        {
            int n = (int)Math.Min(Math.Min(step, buffer.Length), data.Length - position);
            data.AsSpan((int)position, n).CopyTo(buffer);
            return n;
        }, new AscSourceOptions { LineLengthLimitValue = LimitValue.Of(_Min) });
        List<(AscLineRead Read, long Offset, long End, int Length)> lines = [];

        while (true)
        {
            AscLineRead read = reader.Next(out ReadOnlySpan<byte> line, out long offset, out long end);
            if (read == AscLineRead.End)
            {
                break;
            }

            lines.Add((read, offset, end, line.Length));
        }

        await Assert.That(lines.Count).IsEqualTo(3);
        await Assert.That(lines[0]).IsEqualTo((AscLineRead.Line, 0L, (long)_Min + 2, _Min));
        await Assert.That(lines[1]).IsEqualTo((AscLineRead.TooLong, (long)_Min + 2, (long)_Min + 1, 0));
        await Assert.That(lines[2]).IsEqualTo((AscLineRead.Line, (2L * _Min) + 4, (2L * _Min) + 5, 1));
        await Assert.That(reader.ConsumedBytes).IsEqualTo((long)data.Length);
    }

    [Test]
    public async Task BothBackendsIndexTheSameFramesWhenALineIsSkipped()
    {
        string text = _Header + "0.100000 1 100 Rx d 1 AA\n" + _CanLine("0.200000", 0x101, _Min + 1) + "\n"
            + "0.300000 1 102 Rx d 1 CC\n";
        AscSourceOptions options = new() { LineLengthLimitValue = LimitValue.Of(_Min) };
        using AscSource memory = AscSource.FromText(text, "memory", options);
        using TempCaptureFile file = new(Encoding.Latin1.GetBytes(text), ".asc");
        using AscSource disk = AscSource.Open(
            file.Path, new AscSourceOptions { MaxPreloadSize = LimitValue.Of(0), LineLengthLimitValue = LimitValue.Of(
                _Min) });

        List<Frame> memoryFrames = RandomAccessEquivalence.StartAndReadAll(memory);
        List<Frame> diskFrames = RandomAccessEquivalence.StartAndReadAll(disk);

        await Assert.That(memory.EstimatedFrameCount).IsEqualTo(2);
        await Assert.That(disk.EstimatedFrameCount).IsEqualTo(2);
        await Assert.That(RandomAccessEquivalence.FindMismatch(memory, memoryFrames, "memory")).IsNull();
        await Assert.That(RandomAccessEquivalence.FindMismatch(disk, diskFrames, "disk")).IsNull();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DiskBackendReadsALineLongerThanTheOldWindowWithoutCuttingIt(bool disk)
    {
        // The packet line is 200 KB long (its hex follows 200 000 blanks): above the old fixed read window of 128 KiB,
        // which
        // cut it on disk, and above the old in-memory record window of 16 KiB.
        string text = _Header + "0.500000 ETH 1 Rx 4:" + new string(' ', 200_000) + "AABBCCDD\n" + "0.600000 1 100 Rx d 1 AA\n";
        AscSourceOptions options = new()
        {
            MaxPreloadSize = LimitValue.Of(disk ? 0 : 256L << 20),
            LineLengthLimitValue = LimitValue.Of(1L << 20),
            MaxEthernetRecordSize = LimitValue.Of(1L << 20),
        };
        using TempCaptureFile file = new(Encoding.Latin1.GetBytes(text), ".asc");
        using AscSource source = AscSource.Open(file.Path, options);

        List<Frame> frames = RandomAccessEquivalence.StartAndReadAll(source);

        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(frames[0].Data.ToArray()).IsEquivalentTo(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD });
        await Assert.That(RandomAccessEquivalence.FindMismatch(source, frames, "long")).IsNull();
    }

    [Test]
    public async Task ReadWindowAboveTheLargestTheIndexCanExpressIsRefused()
    {
        AscFrameIndex index = new(relativeClock: false, trackReadWindows: true);
        index.Add(0, default, folded: true);

        bool largest = index.RequireReadBytes(0, AscFrameIndex.MaxWindow);
        bool above = index.RequireReadBytes(0, AscFrameIndex.MaxWindow + 1L);
        index.Complete();

        await Assert.That(largest).IsTrue();
        await Assert.That(above).IsFalse();
        await Assert.That(index.ReadWindow(0)).IsEqualTo(AscFrameIndex.MaxWindow);
    }

    #endregion

    #region Ethernet record limit

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task PacketAtTheRecordLimitIsReadAndOneAboveIsSkippedWithTheSameSentence(string reader)
    {
        foreach (string lineEnd in new[] { "\n", "\r\n" })
        {
            string text = _Header + _Packet(_Min, lineEnd) + "0.550000 1 100 Rx d 1 AA" + lineEnd
                + _Packet(_Min + 1, lineEnd) + "0.600000 1 101 Rx d 1 BB" + lineEnd;
            long secondPacket = _Header.Length + ((long)Encoding.Latin1.GetByteCount(_Packet(_Min, lineEnd)))
                + "0.550000 1 100 Rx d 1 AA".Length + lineEnd.Length;
            using Opened opened = _Open(reader, text, new AscSourceOptions { MaxEthernetRecordSize = LimitValue.Of(
                _Min) });

            (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

            // The packet at the limit is read whole; the one above is refused, its 1518 continuation lines are consumed
            // (no
            // phantom frames), and the CAN line after it is read.
            await Assert.That(frames.Count).IsEqualTo(3);
            await Assert.That(frames[0].Data.Length).IsEqualTo(1518);
            await Assert.That(frames[2].LinkType).IsEqualTo(LinkType.CanSocketcan);
            await Assert.That(errors.Count).IsEqualTo(1);
            await Assert.That(errors[0].FileOffset).IsEqualTo(secondPacket);
            await Assert.That(errors[0].Message).StartsWith(Invariant(
                $"Ethernet packet at offset {secondPacket} reaches 8193 B of text with its continuation lines and was skipped."));
            await Assert.That(errors[0].Message).Contains("Limit: 8 KiB (setting asc.maxEthernetRecordSize).");
        }
    }

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task RecordLimitOffReadsALargePacketAndTheDefaultRefusesIt(string reader)
    {
        string text = _Header + _Packet((32 * 1024) + 1, "\n") + "0.600000 1 101 Rx d 1 BB\n";
        using Opened off = _Open(reader, text, new AscSourceOptions { MaxEthernetRecordSize = LimitValue.Off });
        using Opened standard = _Open(reader, text, new());

        (List<Frame> offFrames, List<FrameReadErrorEventArgs> offErrors) = _ReadAll(off.Source);
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(standard.Source);

        await Assert.That(offFrames.Count).IsEqualTo(2);
        await Assert.That(offErrors.Count).IsEqualTo(0);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).Contains("reaches 32769 B of text");
        await Assert.That(errors[0].Message).Contains("Limit: 32 KiB (setting asc.maxEthernetRecordSize).");
    }

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task OverLongLineEndsAnOpenPacketInEveryReader(string reader)
    {
        // The packet needs 4 bytes; two arrive before an over-long continuation line, so every reader parses the packet
        // without that line (and fails it), reports the line, and reads the frame after it.
        string text = _Header + "0.500000 ETH 1 Rx 4:AABB\n" + new string('C', _Min + 1) + "\n" + "0.600000 1 101 Rx d 1 BB\n";
        using Opened opened = _Open(reader, text, new AscSourceOptions { LineLengthLimitValue = LimitValue.Of(_Min) });

        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(2);
        await Assert.That(errors.Any(static e => e.Message.Contains("setting asc.maxLineLength", StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(errors.Any(static e => e.Message.StartsWith("Failed to parse EthernetPacket", StringComparison.Ordinal)))
            .IsTrue();
    }

    #endregion

    #region Channels, clamps, clocks, header-only files

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task ChannelsOutsideTheBusRangeAreSkippedWithTheRangeAndNeverRegistered(string reader)
    {
        string text = _Header
            + "0.100000 0 100 Rx d 1 AA\n"
            + "0.200000 65536 100 Rx d 1 AA\n"
            + "0.300000 65535 100 Rx d 1 AA\n"
            + "0.400000 1x 100 Rx d 1 AA\n"
            + "0.500000 CANFD 70000 Rx 100 1 0 1 1 AA\n"
            + "0.600000 ETH 256 Rx 2:AABB\n";
        using Opened opened = _Open(reader, text, new());
        List<FrameReadErrorEventArgs> errors = [];
        ((IErrorTolerantFrameSource)opened.Source).FrameSkipped += (_, e) => errors.Add(e);
        FrameInterfaceRegistry registry = SourceTestFixture.InitializeAndStartSource(opened.Source);

        List<Frame> frames = [];
        while (opened.Source.NextFrame() is Frame frame)
        {
            frames.Add(frame);
        }

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(registry.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(5);
        await Assert.That(errors[0].Message).Contains("names channel 0, outside 1..65535");
        await Assert.That(errors[1].Message).Contains("names channel 65536, outside 1..65535");
        await Assert.That(errors[2].Message).Contains("has no valid channel number (1..65535)");
        await Assert.That(errors[3].Message).Contains("CanFdMessage line at offset");
        await Assert.That(errors[4].Message).Contains("names channel 256, outside 1..255");
    }

    [Test]
    [Arguments("0.100000 CANFD 1 Rx 100 1 0 F 65 AA")]
    [Arguments("0.100000 CANFD 1 Rx 100 1 0 F 200 AA")]
    [Arguments("0.100000 Li 3C Rx 9 01 02 03 04 05 06 07 08 09")]
    [Arguments("0.100000 Li 3C Rx 8abc 01 02 03 04 05 06 07 08")]
    public async Task DeclaredLengthsAboveTheBusMaximumAreRefusedInsteadOfClamped(string line)
    {
        using AscSource source = AscSource.FromText(_Header + line + "\n", "clamp");

        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(source);

        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).StartsWith("Failed to parse");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FrameLinesWithoutAUsableClockAreReportedAndKeepNoClock(bool relative)
    {
        string header = relative
            ? "base hex timestamps relative\n"
            : _Header;
        // The huge clock comes last: in relative mode every later line would add to it and fail as well.
        string text = header + "1.2.3 1 100 Rx d 1 AA\n" + "0.100000 1 102 Rx d 1 CC\n" + "9300000000.000000 1 101 Rx d 1 BB\n";
        using AscSource source = AscSource.FromText(text, "clock");

        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(2);
        await Assert.That(errors.All(static e => e.Message.Contains("has no usable timestamp", StringComparison.Ordinal)
            || e.Message.StartsWith("Failed to parse", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    [MethodDataSource(nameof(Readers))]
    public async Task AFileThatNeverLeavesItsHeaderReportsOneEvent(string reader)
    {
        string[] texts = ["", "date Sun Nov 24 11:44:00 AM 2019\nbase hex timestamps absolute\ninternal events logged\n"];
        foreach (string text in texts)
        {
            using Opened opened = _Open(reader, text, new());

            (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);
            IErrorTolerantFrameSource tolerant = (IErrorTolerantFrameSource)opened.Source;

            await Assert.That(frames.Count).IsEqualTo(0);
            await Assert.That(errors.Count).IsEqualTo(1);
            await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
            await Assert.That(errors[0].Message).Contains("has no data line");
            await Assert.That(tolerant.ErrorCount).IsEqualTo(1);
            await Assert.That(tolerant.SkippedFrameCount).IsEqualTo(0);
        }
    }

    #endregion
}
