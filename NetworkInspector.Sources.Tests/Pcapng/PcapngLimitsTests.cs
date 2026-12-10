// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Pcapng;

/// <summary>
/// The trust-boundary limits of the PCAPNG and legacy PCAP readers (declared on <see cref="PcapngSource"/>, carried by
/// <see cref="PcapngSourceOptions"/>) and the reports that replaced silent drops and scan ends: each limit at its value
/// (accepted), one above (refused, the sentence names the key, the value, and the limit), <c>off</c>, and the default;
/// the
/// file reader (preloaded, mapped lazy, mapped full) and the stream reader refuse the same input with the same
/// sentence,
/// tolerant reads skip and go on, strict reads stop, and nothing throws.
/// </summary>
internal sealed class PcapngLimitsTests
{
    #region Helpers

    /// <summary>The limit values and the tolerance of one test; null takes the default of the declaration.</summary>
    private readonly record struct Settings(
        LimitValue? MaxBlockSize = null,
        LimitValue? MaxRecordSize = null,
        LimitValue? MaxRecordSizeWithoutSnapLength = null,
        LimitValue? MaxInterfaces = null,
        LimitValue? MaxReportedSkips = null,
        bool Strict = false);

    /// <summary>A source and the temporary file it reads (null for memory and stream); disposes both.</summary>
    /// <param name="source">The opened source.</param>
    /// <param name="file">The file it reads, or null.</param>
    private sealed class OpenedSource(IErrorTolerantFrameSource source, TempCaptureFile? file) : IDisposable
    {
        /// <summary>The source.</summary>
        internal IErrorTolerantFrameSource Source { get; } = source;

        /// <inheritdoc/>
        public void Dispose()
        {
            Source.Dispose();
            file?.Dispose();
        }
    }

    /// <summary>Options of <paramref name="settings"/> for one scan mode and preload value.</summary>
    private static PcapngSourceOptions _Options(Settings settings, ScanMode mode, LimitValue preload) => new()
    {
        ScanMode = mode,
        MaxPreloadSize = preload,
        ErrorTolerance = settings.Strict
            ? ErrorToleranceMode.Strict
            : ErrorToleranceMode.Tolerant,
        MaxBlockSize = settings.MaxBlockSize ?? PcapngSource.MaxBlockSizeLimit.DefaultValue,
        MaxRecordSize = settings.MaxRecordSize ?? PcapngSource.MaxRecordSizeLimit.DefaultValue,
        MaxRecordSizeWithoutSnapLength = settings.MaxRecordSizeWithoutSnapLength
            ?? PcapngSource.MaxRecordSizeWithoutSnapLengthLimit.DefaultValue,
        MaxInterfaces = settings.MaxInterfaces ?? PcapngSource.MaxInterfacesLimit.DefaultValue,
        MaxReportedSkips = settings.MaxReportedSkips ?? PcapngSource.MaxReportedSkipsLimit.DefaultValue,
    };

    /// <summary>
    /// Opens <paramref name="data"/> with one reader: <c>memory</c> (preloaded, full scan), <c>lazy</c> or <c>full</c>
    /// (mapped
    /// file), or <c>stream</c>.
    /// </summary>
    private static OpenedSource _Open(string reader, byte[] data, Settings settings)
    {
        switch (reader)
        {
            case "memory":
                return new(PcapngSource.FromData(data, "limits.pcapng", _Options(settings, ScanMode.Full, LimitValue.Off)), null);
            case "stream":
                return new(PcapngStreamSource.FromStream(new MemoryStream(data), "limits.pcapng",
                    options: _Options(settings, ScanMode.Lazy, LimitValue.Off)), null);
            default:
                TempCaptureFile file = new(data, ".pcapng");
                ScanMode mode = reader == "lazy"
                    ? ScanMode.Lazy
                    : ScanMode.Full;
                return new(PcapngSource.Open(file.Path, _Options(settings, mode, LimitValue.Of(0))), file);
        }
    }

    /// <summary>Starts a source, reads every frame, and collects every report.</summary>
    private static (List<Frame> Frames, List<FrameReadErrorEventArgs> Errors) _ReadAll(IErrorTolerantFrameSource source)
    {
        List<FrameReadErrorEventArgs> errors = [];
        source.FrameSkipped += (_, e) => errors.Add(e);
        SourceTestFixture.InitializeAndStartSource(source);
        List<Frame> frames = [];
        while (source.NextFrame() is { } frame)
        {
            frames.Add(frame);
        }

        return (frames, errors);
    }

    /// <summary>A payload of <paramref name="length"/> bytes, all <paramref name="fill"/>.</summary>
    private static byte[] _Payload(int length, byte fill)
    {
        byte[] payload = new byte[length];
        payload.AsSpan().Fill(fill);
        return payload;
    }

    /// <summary>SHB, one Ethernet IDB, and <paramref name="blocks"/>.</summary>
    private static byte[] _File(params byte[][] blocks)
    {
        byte[] file = PcapngBlocks.ShbAndEthernetIdb();
        foreach (byte[] block in blocks)
        {
            file = PcapngBlocks.Append(file, block);
        }

        return file;
    }

    /// <summary>
    /// A raw block of <paramref name="type"/>: the fixed fields <paramref name="fixedFields"/>, then a comment option
    /// of
    /// <paramref name="commentLength"/> bytes (none when 0) and the end-of-options entry, then the trailing length.
    /// </summary>
    private static byte[] _BlockWithComment(uint type, ReadOnlySpan<byte> fixedFields, int commentLength)
    {
        int padded = (commentLength + 3) & ~3;
        int options = commentLength > 0
            ? 4 + padded + 4
            : 0;
        int length = 8 + fixedFields.Length + options + 4;
        byte[] block = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(block, type);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), (uint)length);
        fixedFields.CopyTo(block.AsSpan(8));
        if (commentLength > 0)
        {
            int at = 8 + fixedFields.Length;
            BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(at), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(at + 2), (ushort)commentLength);
            block.AsSpan(at + 4, commentLength).Fill((byte)'c');
        }

        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(length - 4), (uint)length);
        return block;
    }

    /// <summary>An IDB of <paramref name="linkType"/> with a comment of <paramref name="commentLength"/>
    /// bytes.</summary>
    private static byte[] _Idb(LinkType linkType, int commentLength)
    {
        Span<byte> fixedFields = stackalloc byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(fixedFields, (ushort)linkType);
        BinaryPrimitives.WriteUInt32LittleEndian(fixedFields[4..], 65_535);
        return _BlockWithComment(1, fixedFields, commentLength);
    }

    /// <summary>
    /// A section header (little endian, unknown section length) with a comment of <paramref name="commentLength"/>
    /// bytes.
    /// </summary>
    private static byte[] _Shb(int commentLength)
    {
        Span<byte> fixedFields = stackalloc byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(fixedFields, PcapngBlocks.ByteOrderMagic);
        BinaryPrimitives.WriteUInt16LittleEndian(fixedFields[4..], 1);
        BinaryPrimitives.WriteInt64LittleEndian(fixedFields[8..], -1);
        return _BlockWithComment(PcapngBlocks.ShbType, fixedFields, commentLength);
    }

    /// <summary>A legacy PCAP file (little endian, microseconds, Ethernet) with one record per payload.</summary>
    private static byte[] _LegacyPcap(uint snapLength, params byte[][] payloads)
    {
        int length = 24 + payloads.Sum(static p => 16 + p.Length);
        byte[] file = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, 0xA1B2_C3D4u);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(6), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), snapLength);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(20), 1);
        int at = 24;
        foreach (byte[] payload in payloads)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 8), (uint)payload.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 12), (uint)payload.Length);
            payload.CopyTo(file, at + 16);
            at += 16 + payload.Length;
        }

        return file;
    }

    /// <summary>The five limits besides the preload limit (that one is tested with the other preload limits).</summary>
    private static LimitDefinition[] _AllLimits() =>
    [
        PcapngSource.MaxPreloadSizeLimit,
        PcapngSource.MaxBlockSizeLimit,
        PcapngSource.MaxRecordSizeLimit,
        PcapngSource.MaxRecordSizeWithoutSnapLengthLimit,
        PcapngSource.MaxInterfacesLimit,
        PcapngSource.MaxReportedSkipsLimit,
    ];

    #endregion

    #region Declarations

    [Test]
    [Property("Card", "TEST-SOURCES-PCAPNG-LIMITS")]
    [Arguments("pcapng.maxPreloadSize", 256L << 20, 0L, -1L)]
    [Arguments("pcapng.maxBlockSize", 134_348_832L, 4096L, 2_147_483_644L)]
    [Arguments("pcap.maxRecordSize", 134_348_832L, 4096L, -1L)]
    [Arguments("pcap.maxRecordSizeWithoutSnapLength", 262_144L, 65_535L, -1L)]
    [Arguments("pcapng.maxInterfaces", 1_048_576L, 1L, -2L)]
    [Arguments("pcapng.maxReportedSkips", 100_000L, 1L, (long)int.MaxValue)]
    public async Task EveryLimitHasTheAgreedDefaultRangeAndOff(string key, long defaultValue, long minimum,
        long maximum)
    {
        LimitDefinition definition = _AllLimits().Single(d => d.Key == key);
        long expectedMaximum = maximum switch
        {
            -1L => Array.MaxLength,
            -2L => CoreLimits.MaxInterfaces.Maximum,
            _ => maximum,
        };

        await Assert.That(definition.Default).IsEqualTo(defaultValue);
        await Assert.That(definition.Minimum).IsEqualTo(minimum);
        await Assert.That(definition.Maximum).IsEqualTo(expectedMaximum);
        await Assert.That(definition.AllowOff).IsTrue();
        await Assert.That(definition.ReadOnly).IsFalse();
    }

    [Test]
    public async Task KeysAreUniqueAndInThePcapngOrPcapGroup()
    {
        LimitDefinition[] limits = _AllLimits();

        await Assert.That(limits.Select(static d => d.Key).Distinct().Count()).IsEqualTo(limits.Length);
        await Assert.That(limits.All(static d => d.Group is "pcapng" or "pcap")).IsTrue();

        // The option of a request is the local name of the key, so the local names must be unique too.
        string[] localNames = [.. limits.Select(static d => d.Key[(d.Key.IndexOf('.') + 1)..])];
        await Assert.That(localNames.Distinct().Count()).IsEqualTo(limits.Length);
    }

    [Test]
    public async Task OptionsStartFromTheDeclaredDefaults()
    {
        PcapngSourceOptions options = new();

        await Assert.That(options.MaxBlockSize).IsEqualTo(LimitValue.Of(134_348_832));
        await Assert.That(options.MaxRecordSize).IsEqualTo(LimitValue.Of(134_348_832));
        await Assert.That(options.MaxRecordSizeWithoutSnapLength).IsEqualTo(LimitValue.Of(262_144));
        await Assert.That(options.MaxInterfaces).IsEqualTo(LimitValue.Of(1_048_576));
        await Assert.That(options.MaxReportedSkips).IsEqualTo(LimitValue.Of(100_000));
    }

    [Test]
    [Arguments("MaxBlockSize", 4095L)]
    [Arguments("MaxBlockSize", 2_147_483_645L)]
    [Arguments("MaxRecordSize", 4095L)]
    [Arguments("MaxRecordSizeWithoutSnapLength", 65_534L)]
    [Arguments("MaxInterfaces", 0L)]
    [Arguments("MaxReportedSkips", 0L)]
    [Arguments("MaxReportedSkips", (long)int.MaxValue + 1)]
    public async Task OptionsRefuseAValueOutsideTheRangeNamingTheKey(string property, long value)
    {
        LimitValue limit = LimitValue.Of(value);
        Func<PcapngSourceOptions> create = property switch
        {
            "MaxBlockSize" => () => new PcapngSourceOptions { MaxBlockSize = limit },
            "MaxRecordSize" => () => new PcapngSourceOptions { MaxRecordSize = limit },
            "MaxRecordSizeWithoutSnapLength" => () => new PcapngSourceOptions { MaxRecordSizeWithoutSnapLength = limit },
            "MaxInterfaces" => () => new PcapngSourceOptions { MaxInterfaces = limit },
            _ => () => new PcapngSourceOptions { MaxReportedSkips = limit },
        };

        ArgumentOutOfRangeException? refused = await Assert.That(() => create()).Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.Message).Contains("pcap");
    }

    [Test]
    public async Task OptionsAcceptOffAndTheEndsOfEveryRange()
    {
        PcapngSourceOptions off = new()
        {
            MaxBlockSize = LimitValue.Off,
            MaxRecordSize = LimitValue.Off,
            MaxRecordSizeWithoutSnapLength = LimitValue.Off,
            MaxInterfaces = LimitValue.Off,
            MaxReportedSkips = LimitValue.Off,
        };
        PcapngSourceOptions low = new()
        {
            MaxBlockSize = LimitValue.Of(4096),
            MaxRecordSize = LimitValue.Of(4096),
            MaxRecordSizeWithoutSnapLength = LimitValue.Of(65_535),
            MaxInterfaces = LimitValue.Of(1),
            MaxReportedSkips = LimitValue.Of(1),
        };
        PcapngSourceOptions high = new()
        {
            MaxBlockSize = LimitValue.Of(2_147_483_644),
            MaxRecordSize = LimitValue.Of(Array.MaxLength),
            MaxRecordSizeWithoutSnapLength = LimitValue.Of(Array.MaxLength),
            MaxInterfaces = LimitValue.Of(CoreLimits.MaxInterfaces.Maximum),
            MaxReportedSkips = LimitValue.Of(int.MaxValue),
        };

        await Assert.That(off.MaxBlockSize.IsOff && off.MaxInterfaces.IsOff && off.MaxReportedSkips.IsOff).IsTrue();
        await Assert.That(low.MaxRecordSizeWithoutSnapLength.Value).IsEqualTo(65_535L);
        await Assert.That(high.MaxBlockSize.Value).IsEqualTo(2_147_483_644L);
    }

    [Test]
    public async Task OffLeavesTheBoundsOfTheFormatAndTheArray()
    {
        PcapngReadLimits off = new(new()
        {
            MaxBlockSize = LimitValue.Off,
            MaxRecordSize = LimitValue.Off,
            MaxRecordSizeWithoutSnapLength = LimitValue.Off,
        });
        PcapngReadLimits defaults = new(new());

        await Assert.That(off.BlockCeiling).IsEqualTo(2_147_483_644u);
        await Assert.That(off.RecordCeiling).IsEqualTo(Array.MaxLength);
        await Assert.That(off.UndeclaredSnapCeiling).IsEqualTo(Array.MaxLength);
        await Assert.That(defaults.BlockCeiling).IsEqualTo(134_348_832u);
        await Assert.That(defaults.UndeclaredSnapCeiling).IsEqualTo(262_144L);

        // Off has no limit to name: a block above the format bound gets a plain sentence without a key.
        string plain = PcapngReadLimits.BlockLimitMessage(PcapConstants.BlockTypeEPB, 3_000_000_000L, "was skipped", LimitValue
            .Off);
        await Assert.That(plain).IsEqualTo(
            "Enhanced Packet Block of 3000000000 bytes is larger than the 2147483644 bytes a PCAPNG block can have and "
            + "was skipped.");
    }

    #endregion

    #region Block limit

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("full")]
    [Arguments("stream")]
    public async Task BlockAtTheLimitIsReadAndOneAboveIsSkippedWithTheHitSentence(string reader)
    {
        // An EPB of 32 + 5000 = 5032 bytes between two small packets.
        byte[] large = PcapngBlocks.EnhancedPacket(0, _Payload(5000, 0xAB));
        byte[] data = _File(PcapngBlocks.EnhancedPacket(0, [1, 2, 3, 4]), large, PcapngBlocks.EnhancedPacket(0, [5, 6,
            7, 8]));

        using (OpenedSource at = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(5032))))
        {
            (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(at.Source);
            await Assert.That(frames.Count).IsEqualTo(3);
            await Assert.That(errors).IsEmpty();
        }

        using OpenedSource above = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(5031)));
        (List<Frame> kept, List<FrameReadErrorEventArgs> reports) = _ReadAll(above.Source);

        // The block is skipped, the scan goes on: the frame behind it is read and gets the next id.
        await Assert.That(kept.Count).IsEqualTo(2);
        await Assert.That(kept[1].Data.Span.SequenceEqual((byte[])[5, 6, 7, 8])).IsTrue();
        await Assert.That(reports.Count).IsEqualTo(1);
        await Assert.That(reports[0].Kind).IsEqualTo(FrameReadErrorKind.Other);
        await Assert.That(reports[0].Message).IsEqualTo(
            "Enhanced Packet Block of 5032 B was skipped. Limit: 5031 B (setting pcapng.maxBlockSize). "
            + "Change it with ni settings set pcapng.maxBlockSize <value> or --set pcapng.maxBlockSize=<value>.");
        await Assert.That(above.Source.SkippedFrameCount).IsEqualTo(1);

        // The value is fixed at open: a re-read by id returns what the scan accepted.
        if (above.Source is PcapngSource file)
        {
            Frame? again = file.FrameById(new FrameId(1));
            await Assert.That(again is { } byId && byId.Data.Span.SequenceEqual((byte[])[5, 6, 7, 8])).IsTrue();
        }
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task StrictReadStopsAtTheBlockLimitWithoutThrowing(string reader)
    {
        byte[] data = _File(PcapngBlocks.EnhancedPacket(0, [1, 2, 3, 4]), PcapngBlocks.EnhancedPacket(0, _Payload(5000,
            1)),
            PcapngBlocks.EnhancedPacket(0, [5, 6, 7, 8]));

        using OpenedSource strict = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(4096), Strict: true));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(strict.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).Contains("(setting pcapng.maxBlockSize)");
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task BlockLimitOffAndTheDefaultReadALargeBlock(string reader)
    {
        byte[] data = _File(PcapngBlocks.EnhancedPacket(0, _Payload(70_000, 2)));

        using OpenedSource off = _Open(reader, data, new(MaxBlockSize: LimitValue.Off));
        using OpenedSource standard = _Open(reader, data, default);

        await Assert.That(_ReadAll(off.Source).Frames.Single().Length).IsEqualTo(70_000);
        await Assert.That(_ReadAll(standard.Source).Frames.Single().Length).IsEqualTo(70_000);
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task OversizeBlockOfAnUnknownTypeIsSkippedAndTheScanGoesOn(string reader)
    {
        // A decryption secrets block of 6000 bytes: once it ended the scan and hid every later packet.
        byte[] secrets = _BlockWithComment(PcapngBlocks.DsbType, new byte[8], 5976);
        byte[] data = _File(secrets, PcapngBlocks.EnhancedPacket(0, [9, 9, 9, 9]));

        using OpenedSource opened = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(4096)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message)
            .StartsWith(Invariant($"Decryption Secrets Block of {secrets.Length} B was skipped."));
    }

    [Test]
    [Arguments("memory")]
    [Arguments("stream")]
    public async Task OversizeBlockWithABrokenTrailerEndsTheReadAsCorrupt(string reader)
    {
        byte[] secrets = _BlockWithComment(PcapngBlocks.DsbType, new byte[8], 5976);
        BinaryPrimitives.WriteUInt32LittleEndian(secrets.AsSpan(secrets.Length - 4), 12);
        byte[] data = _File(secrets, PcapngBlocks.EnhancedPacket(0, [9, 9, 9, 9]));

        using OpenedSource opened = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(4096)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames).IsEmpty();
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.CorruptedBlock);
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task OversizeInterfaceBlockKeepsItsPositionSoLaterInterfacesStayRight(string reader)
    {
        // Interface 0 Ethernet (from the prefix), interface 1 oversize, interface 2 raw IPv4; one packet on each.
        byte[] data = _File(_Idb(LinkType.Ethernet, 6000), _Idb(LinkType.Raw, 0),
            PcapngBlocks.EnhancedPacket(0, [1, 1, 1, 1]), PcapngBlocks.EnhancedPacket(1, [2, 2, 2, 2]),
            PcapngBlocks.EnhancedPacket(2, [3, 3, 3, 3]));

        using OpenedSource opened = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(4096)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(frames[0].LinkType).IsEqualTo(LinkType.Ethernet);
        await Assert.That(frames[1].LinkType).IsEqualTo(LinkType.Raw);
        await Assert.That(errors.Count).IsEqualTo(2);
        await Assert.That(errors[0].Message).Contains("was not read; interface 1 keeps its position and its packets are skipped");
        await Assert.That(errors[1].Kind).IsEqualTo(FrameReadErrorKind.UnresolvedInterface);
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task InvalidByteOrderInALaterSectionEndsReading(string reader)
    {
        byte[] broken = _Shb(0);
        broken.AsSpan(8, 4).Clear();
        byte[] data = [.. PcapngBlocks.ShbAndEthernetIdb(), .. broken, .. PcapngBlocks.EnhancedPacket(0, [42])];
        using OpenedSource opened = _Open(reader, data, new());
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task FirstSectionHeaderAboveTheLimitOpensWithoutItsOptions(string reader)
    {
        // Once a PcapException ("not a valid PCAPNG file"); now the section opens from its fixed fields and reports the
        // hit.
        byte[] shb = _Shb(6000);
        byte[] rest = PcapngBlocks.ShbAndEthernetIdb()[28..];
        byte[] data = PcapngBlocks.Append(PcapngBlocks.Append(shb, rest), PcapngBlocks.EnhancedPacket(0, [4, 3, 2, 1]));

        using OpenedSource opened = _Open(reader, data, new(MaxBlockSize: LimitValue.Of(4096)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).StartsWith(
            Invariant($"Section Header Block of {shb.Length} B was read without its options. ")
            + "Limit: 4 KiB (setting pcapng.maxBlockSize).");
    }

    [Test]
    public async Task StreamDoesNotAllocateTheDeclaredSizeOfABlockBeforeItsBytesArrive()
    {
        // 8 header bytes declare a 100 MiB EPB (inside the default limit), then the stream ends.
        byte[] data = PcapngBlocks.Append(PcapngBlocks.ShbAndEthernetIdb(), PcapngBlocks.EpbLengthHeader(100u << 20));

        using PcapngStreamSource source = PcapngStreamSource.FromStream(new MemoryStream(data), "cut.pcapng");
        List<FrameReadErrorEventArgs> errors = [];
        source.FrameSkipped += (_, e) => errors.Add(e);
        SourceTestFixture.InitializeAndStartSource(source);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Frame? frame = source.NextFrame();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(frame).IsNull();
        await Assert.That(allocated < 1024 * 1024).IsTrue();
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.TruncatedStream);
    }

    #endregion

    #region Legacy record limits

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task RecordAtTheLimitIsReadAndOneAboveIsSkippedWithTheHitSentence(string reader)
    {
        byte[] data = _LegacyPcap(65_535, _Payload(4096, 1), _Payload(4097, 2), _Payload(60, 3));

        using OpenedSource opened = _Open(reader, data, new(MaxRecordSize: LimitValue.Of(4096)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(frames[0].Length).IsEqualTo(4096);
        await Assert.That(frames[1].Length).IsEqualTo(60);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).IsEqualTo(
            "Legacy PCAP record of 4097 B was skipped. Limit: 4 KiB (setting pcap.maxRecordSize). "
            + "Change it with ni settings set pcap.maxRecordSize <value> or --set pcap.maxRecordSize=<value>.");
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task RecordWithoutASnapLengthIsBoundByItsOwnLimit(string reader)
    {
        byte[] data = _LegacyPcap(0, _Payload(65_535, 1), _Payload(65_536, 2), _Payload(60, 3));

        using (OpenedSource tight = _Open(reader, data, new(MaxRecordSizeWithoutSnapLength: LimitValue.Of(65_535))))
        {
            (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(tight.Source);
            await Assert.That(frames.Count).IsEqualTo(2);
            await Assert.That(errors.Single().Message).Contains(
                "in a file without a snap length was skipped. Limit: 65535 B (setting pcap.maxRecordSizeWithoutSnapLength).");
        }

        // The default (256 KiB) and off read the 64 KiB packet; off leaves the record limit, which still refuses above
        // it.
        using OpenedSource standard = _Open(reader, data, default);
        using OpenedSource off = _Open(reader, data,
            new(MaxRecordSize: LimitValue.Of(65_535), MaxRecordSizeWithoutSnapLength: LimitValue.Off));
        await Assert.That(_ReadAll(standard.Source).Frames.Count).IsEqualTo(3);
        (List<Frame> offFrames, List<FrameReadErrorEventArgs> offErrors) = _ReadAll(off.Source);
        await Assert.That(offFrames.Count).IsEqualTo(2);
        await Assert.That(offErrors.Single().Message).Contains("(setting pcap.maxRecordSize)");
    }

    [Test]
    [Arguments("memory")]
    [Arguments("stream")]
    public async Task RecordAboveTheDeclaredSnapLengthIsSkippedAndTheReadGoesOn(string reader)
    {
        // Once the end of the scan: a writer that exceeds its own snap length lost the rest of the file.
        byte[] data = _LegacyPcap(64, _Payload(60, 1), _Payload(68, 2), _Payload(60, 3));

        using OpenedSource opened = _Open(reader, data, default);
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(2);
        await Assert.That(errors.Single().Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
        await Assert.That(errors.Single().Message).IsEqualTo(
            "Legacy PCAP record of 68 bytes is larger than the snap length of 64 bytes that the file declares and was skipped.");
    }

    #endregion

    #region Interface limit

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task InterfaceBlockAboveTheLimitEndsTheReadAndBrokenBlocksCount(string reader)
    {
        // Interface 0 from the prefix, interface 1 broken (a 12-byte IDB), interface 2 above a limit of 2.
        byte[] broken = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(broken, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(4), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(8), 12);
        byte[] data = _File(PcapngBlocks.EnhancedPacket(0, [1, 1, 1, 1]), broken, _Idb(LinkType.Ethernet, 0),
            PcapngBlocks.EnhancedPacket(0, [2, 2, 2, 2]));

        using (OpenedSource atLimit = _Open(reader, data, new(MaxInterfaces: LimitValue.Of(3))))
        {
            await Assert.That(_ReadAll(atLimit.Source).Frames.Count).IsEqualTo(2);
        }

        using OpenedSource opened = _Open(reader, data, new(MaxInterfaces: LimitValue.Of(2)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(2);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
        await Assert.That(errors[1].Message).StartsWith(
            "The file declares interface block number 3; reading stopped there. Limit: 2 (setting pcapng.maxInterfaces).");
    }

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task AFullRegistrySkipsTheFramesOfTheRefusedInterfaceWithItsSentence(string reader)
    {
        // The session registry holds one interface (frames.maxInterfaces = 1): the second interface of the file is
        // refused.
        // That used to throw out of Start or NextFrame even in tolerant mode.
        using SettingsManager manager = new();
        FrameInterfaceRegistry registry = new();
        using Stack stack = new StackBuilder(manager, registry).Build();
        Setting setting = manager.GetSetting(NetworkInspector.Core.Limits.CoreLimits.MaxInterfaces
            .Key)!; // StackBuilder registers it
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Of(1)));
        setting.Apply();
        byte[] data = _File(_Idb(LinkType.Raw, 0), PcapngBlocks.EnhancedPacket(0, [1, 1, 1, 1]),
            PcapngBlocks.EnhancedPacket(1, [2, 2, 2, 2]), PcapngBlocks.EnhancedPacket(0, [3, 3, 3, 3]));

        using OpenedSource opened = _Open(reader, data, default);
        List<FrameReadErrorEventArgs> errors = [];
        opened.Source.FrameSkipped += (_, e) => errors.Add(e);
        opened.Source.Start(registry.RegisterSource(opened.Source), registry);
        int frames = 0;
        while (opened.Source.NextFrame() is not null)
        {
            frames++;
        }

        await Assert.That(frames).IsEqualTo(2);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.UnresolvedInterface);
        await Assert.That(errors[0].Message).Contains("(setting frames.maxInterfaces)");
    }

    [Test]
    public async Task InterfaceBlockBeyondWhatASectionCanAddressIsReported()
    {
        // 65 537 interface blocks in one section: the last one is ignored with a report (it used to vanish silently).
        byte[] idb = _Idb(LinkType.Ethernet, 0);
        byte[] data = new byte[28 + (idb.Length * (SectionInfo.MaxInterfaceCount + 1))];
        PcapngBlocks.ShbAndEthernetIdb().AsSpan(0, 28).CopyTo(data);
        for (int i = 0; i <= SectionInfo.MaxInterfaceCount; i++)
        {
            idb.CopyTo(data, 28 + (i * idb.Length));
        }

        using DataBackend backend = DataBackend.FromMemory(data);
        IncrementalScanner scanner = new(backend, backend.FileSize, new(new()));
        List<FrameReadErrorEventArgs> errors = [];
        scanner.OnSkip = errors.Add;
        while (scanner.NextFrame(out _) || !scanner.IsExhausted)
        {
        }

        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message)
            .StartsWith("Section 0 declares more than the 65536 interfaces a section can address");
    }

    [Test]
    public async Task SectionBeyondWhatAReaderCanAddressEndsTheScanWithANamedReport()
    {
        // 65 536 section headers: the last one is refused with a sentence that names the bound (it used to be "failed
        // to parse").
        byte[] shb = PcapngBlocks.ShbAndEthernetIdb()[..28];
        byte[] data = new byte[shb.Length * (IncrementalScanner.MaxSections + 1)];
        for (int i = 0; i <= IncrementalScanner.MaxSections; i++)
        {
            shb.CopyTo(data, i * shb.Length);
        }

        using DataBackend backend = DataBackend.FromMemory(data);
        IncrementalScanner scanner = new(backend, backend.FileSize, new(new()));
        List<FrameReadErrorEventArgs> errors = [];
        scanner.OnSkip = errors.Add;
        while (scanner.NextFrame(out _) || !scanner.IsExhausted)
        {
        }

        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Message).IsEqualTo(
            "The file starts section number 65536, more than the 65535 sections a reader can address; reading stopped there.");
    }

    #endregion

    #region Report limit

    /// <summary>Four packets that name an undeclared interface, then one good packet.</summary>
    private static byte[] _FourProblemsThenAFrame() => _File(
        PcapngBlocks.EnhancedPacket(7, [1, 1, 1, 1]), PcapngBlocks.EnhancedPacket(7, [2, 2, 2, 2]),
        PcapngBlocks.EnhancedPacket(7, [3, 3, 3, 3]), PcapngBlocks.EnhancedPacket(7, [4, 4, 4, 4]),
        PcapngBlocks.EnhancedPacket(0, [5, 5, 5, 5]));

    [Test]
    [Arguments("memory")]
    [Arguments("lazy")]
    [Arguments("full")]
    public async Task ProblemsBeyondTheReportLimitAreCountedWithOneSummary(string reader)
    {
        using OpenedSource opened = _Open(reader, _FourProblemsThenAFrame(), new(MaxReportedSkips: LimitValue.Of(2)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        // Two problems one by one, the third as the summary, the fourth only counted.
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(3);
        await Assert.That(errors[2].Message).StartsWith(
            "The scan found more than 2 problems; later problems are counted but not reported one by one. "
            + "Limit: 2 (setting pcapng.maxReportedSkips).");
        await Assert.That(opened.Source.SkippedFrameCount).IsEqualTo(4);
        await Assert.That(opened.Source.ErrorCount).IsEqualTo(4);
    }

    [Test]
    [Arguments(-1L)]
    [Arguments(4L)]
    [Arguments(100_000L)]
    public async Task ProblemsUpToTheReportLimitAreReportedOneByOne(long limit)
    {
        LimitValue value = limit < 0
            ? LimitValue.Off
            : LimitValue.Of(limit);

        using OpenedSource opened = _Open("memory", _FourProblemsThenAFrame(), new(MaxReportedSkips: value));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(4);
        await Assert.That(errors.All(static e => e.Kind == FrameReadErrorKind.UnresolvedInterface)).IsTrue();
    }

    [Test]
    public async Task AProblemThatEndsTheScanIsReportedBeyondTheReportLimit()
    {
        byte[] data = PcapngBlocks.Append(_FourProblemsThenAFrame(), PcapngBlocks.EpbLengthHeader(33));

        using OpenedSource opened = _Open("memory", data, new(MaxReportedSkips: LimitValue.Of(1)));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);

        // One problem, the summary, then the end of the scan (a block that ends past the file).
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(3);
        await Assert.That(errors[2].Kind).IsEqualTo(FrameReadErrorKind.CorruptedBlock);
    }

    #endregion

    [Test]
    [Arguments("full")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task ShortInterfaceBeforeValidPacketStopsStrictReading(string reader)
    {
        byte[] shortIdb = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(shortIdb, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(shortIdb.AsSpan(4), 16);
        BinaryPrimitives.WriteUInt32LittleEndian(shortIdb.AsSpan(12), 16);
        byte[] data = _File(shortIdb, PcapngBlocks.EnhancedPacket(0, [1, 2, 3, 4]));
        using OpenedSource opened = _Open(reader, data, new Settings(Strict: true));
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);
        await Assert.That(frames).IsEmpty();
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
    }

    [Test]
    [Arguments("full")]
    [Arguments("lazy")]
    [Arguments("stream")]
    public async Task PartialHeaderIsReportedOnceAfterTheLastFrame(string reader)
    {
        byte[] data = _File(PcapngBlocks.EnhancedPacket(0, [1, 2, 3, 4]), [6, 0]);
        using OpenedSource opened = _Open(reader, data, default);
        (List<Frame> frames, List<FrameReadErrorEventArgs> errors) = _ReadAll(opened.Source);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.TruncatedStream);
        await Assert.That(opened.Source.NextFrame()).IsNull();
    }

    [Test]
    public async Task ChangedLiveBlockLimitAppliesAtTheNextBlock()
    {
        LimitWriter writer = new(PcapngSource.MaxBlockSizeLimit);
        PcapngSourceOptions options = new() { LiveLimits = d => d == writer.Limit.Definition ? writer.Limit : null };
        byte[] large = PcapngBlocks.EnhancedPacket(0, _Payload(5000, 1));
        byte[] data = _File(large, large, PcapngBlocks.EnhancedPacket(0, [2, 3, 4, 5]));
        using PcapngStreamSource source = PcapngStreamSource.FromStream(new MemoryStream(data), "live", options: options);
        SourceTestFixture.InitializeAndStartSource(source);
        await Assert.That(source.NextFrame()!.Value.Data.Length).IsEqualTo(5000);
        await Assert.That(writer.TrySet(LimitValue.Of(4096), out _)).IsTrue();
        await Assert.That(source.NextFrame()!.Value.Data.Length).IsEqualTo(4);
        await Assert.That(source.SkippedFrameCount).IsEqualTo(1);
    }

}
