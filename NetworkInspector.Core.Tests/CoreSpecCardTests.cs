// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>
/// Dedicated falsifiable specification tests covering boundary, range, off-state, default, concurrency, and
/// contract cards across <c>Packet</c>, <c>Reassembly</c>, <c>ValueCache</c>, and <c>Stack</c>.
/// </summary>
internal sealed class CoreSpecCardTests
{
    #region Packet limit, slab, and protocol-depth cards

    [Test]
    [Property("Card", "TEST-PACKET-LIMIT-IFACE-AT")]
    public async Task PacketLimitInterfaces_AllowsExactCeiling()
    {
        using SettingsManager settings = new();
        FrameInterfaceRegistry registry = new();
        StackBuilder builder = new(settings, registry);
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxInterfaces.Key, LimitValue.Of(3));
        using SpecNullSource source = new();
        FrameSourceId srcId = registry.RegisterSource(source);

        FrameInterfaceId id0 = registry.Register(srcId, "eth0");
        FrameInterfaceId id1 = registry.Register(srcId, "eth1");
        FrameInterfaceId id2 = registry.Register(srcId, "eth2");

        await Assert.That(id0.Value).IsEqualTo(0);
        await Assert.That(id1.Value).IsEqualTo(1);
        await Assert.That(id2.Value).IsEqualTo(2);
        await Assert.That(registry.Count).IsEqualTo(3);
    }

    [Test]
    [Property("Card", "TEST-PACKET-LIMIT-IFACE-RANGE")]
    public async Task PacketLimitInterfaces_RefusesOutOfRangeValues()
    {
        await Assert.That(CoreLimits.MaxInterfaces.TryParse("0", out _, out string? lowErr)).IsFalse();
        await Assert.That(lowErr).IsNotNull();
        await Assert.That(CoreLimits.MaxInterfaces.TryParse("536870909", out _, out string? highErr)).IsFalse();
        await Assert.That(highErr).IsNotNull();
        await Assert.That(CoreLimits.MaxInterfaces.TryParse("536870908", out LimitValue maxVal, out _)).IsTrue();
        await Assert.That(maxVal.Value).IsEqualTo(536_870_908L);
    }

    [Test]
    [Property("Card", "TEST-PACKET-LIMIT-IFACE-OFF")]
    public async Task PacketLimitInterfaces_OffAllowsPastPriorCeiling()
    {
        using SettingsManager settings = new();
        FrameInterfaceRegistry registry = new();
        StackBuilder builder = new(settings, registry);
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxInterfaces.Key, LimitValue.Of(2));
        _ApplyLimit(settings, CoreLimits.MaxInterfaces.Key, LimitValue.Off);
        using SpecNullSource source = new();
        FrameSourceId srcId = registry.RegisterSource(source);

        for (int i = 0; i < 5; i++)
        {
            _ = registry.Register(srcId, Invariant($"eth{i}"));
        }

        await Assert.That(registry.Count).IsEqualTo(5);
    }

    [Test]
    [Property("Card", "TEST-PACKET-LIMIT-IFACE-DEFAULT")]
    public async Task PacketLimitInterfaces_StandaloneRegistryUsesDefaultCeiling()
    {
        await Assert.That(CoreLimits.MaxInterfaces.Default).IsEqualTo(1_048_576L);
        await Assert.That(CoreLimitSet.Defaults.MaxInterfaces.Ceiling).IsEqualTo(1_048_576L);
    }

    [Test]
    [Property("Card", "TEST-PACKET-SLAB-ALLOC-BYPASS")]
    public async Task PacketFrameSlab_AllocatesRolloverBypassEmptyAndZeroed()
    {
        FrameSlabAllocator slabs = new(4_096);
        List<Memory<byte>> slices = [];
        for (int i = 0; i < 10; i++)
        {
            Memory<byte> slice = slabs.Allocate(512);
            slice.Span.Fill((byte)(i + 1));
            slices.Add(slice);
        }

        Memory<byte> bypass = slabs.Allocate(1_025);
        Memory<byte> empty = slabs.Allocate(0);
        Memory<byte> zeroed = FrameSlabAllocator.RentZeroed(slabs, 64);

        await Assert.That(slices[0].Span[0]).IsEqualTo((byte)1);
        await Assert.That(slices[9].Span[0]).IsEqualTo((byte)10);
        await Assert.That(bypass.Length).IsEqualTo(1_025);
        await Assert.That(empty.IsEmpty).IsTrue();
        await Assert.That(zeroed.Length).IsEqualTo(64);
        await Assert.That(zeroed.Span.ContainsAnyExcept((byte)0)).IsFalse();
    }

    [Test]
    [Property("Card", "TEST-PACKET-SLAB-OPTION-RANGE")]
    public async Task PacketFrameSlab_ValidatesAllowedOptionRange()
    {
        await Assert.That(FrameSlabAllocator.CreateOrNull(0)).IsNull();
        await Assert.That(FrameSlabAllocator.ValidateOption(FrameSlabAllocator.MinSlabSize)).IsEqualTo(1_024);
        await Assert.That(FrameSlabAllocator.ValidateOption(FrameSlabAllocator.MaxSlabSize)).IsEqualTo(16_777_216);
        await Assert.That(() => FrameSlabAllocator.ValidateOption(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FrameSlabAllocator.ValidateOption(1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FrameSlabAllocator.ValidateOption(1_023)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FrameSlabAllocator.ValidateOption(16_777_217)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Property("Card", "TEST-PACKET-PROTODEPTH-ABOVE")]
    public async Task PacketProtoDepth_RefusesFifthNestedDispatchWithHitSentence()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        RecursiveDepthProto proto = new();
        ProtocolId protoId = builder.RegisterProtocol(proto);
        proto.SelfId = protoId;
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxProtocolDepth.Key, LimitValue.Of(4));

        Frame frame = Frame.Create(0, Timestamp.FromSecs(0), new byte[] { 5 }, LinkType.Ethernet,
            FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        ParseOptions opts = new(firstProtocol: protoId);
        bool parsed = Packet.TryParse(0, stack, frame, in opts, out Packet? packet, out _);

        await Assert.That(parsed).IsTrue();
        await Assert.That(packet!.ErrorCount).IsEqualTo(1);
        await Assert.That(packet.TryGetFieldValue(stack.PacketErrorFieldId, out FieldValue errVal, false)).IsTrue();
        string errText = errVal.ToString(null, CultureInfo.InvariantCulture);
        await Assert.That(errText).Contains("packet.maxProtocolDepth");
        await Assert.That(errText).Contains("5");
        await Assert.That(errText).Contains("4");
    }

    [Test]
    [Property("Card", "TEST-PACKET-PROTODEPTH-RANGE")]
    public async Task PacketProtoDepth_RefusesValuesOutsideHardRange()
    {
        await Assert.That(CoreLimits.MaxProtocolDepth.TryParse("3", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxProtocolDepth.TryParse("257", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxProtocolDepth.TryParse("4", out _, out _)).IsTrue();
        await Assert.That(CoreLimits.MaxProtocolDepth.TryParse("256", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-PACKET-PROTODEPTH-OFF")]
    public async Task PacketProtoDepth_OffAllowsDeepEncapsulation()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        RecursiveDepthProto proto = new();
        ProtocolId protoId = builder.RegisterProtocol(proto);
        proto.SelfId = protoId;
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxProtocolDepth.Key, LimitValue.Off);

        Frame frame = Frame.Create(0, Timestamp.FromSecs(0), new byte[] { 70 }, LinkType.Ethernet,
            FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        ParseOptions opts = new(firstProtocol: protoId);
        bool parsed = Packet.TryParse(0, stack, frame, in opts, out Packet? packet, out _);

        await Assert.That(parsed).IsTrue();
        await Assert.That(packet!.ErrorCount).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-PACKET-PROTODEPTH-DEFAULT")]
    public async Task PacketProtoDepth_DefaultIs64()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();

        await Assert.That(stack.Limits.MaxProtocolDepth.Ceiling).IsEqualTo(64L);
    }

    #endregion

    #region Reassembly cards

    [Test]
    [Property("Card", "TEST-REASSEMBLY-KEYS-PRESETS")]
    public async Task ReassemblyKeysAndPresets_MatchContract()
    {
        DatagramFragmentKey v4A = new(0x0A000001U, 0x0A000002U, 42, 17);
        DatagramFragmentKey v4B = new(0x0A000001U, 0x0A000002U, 42, 17);
        DatagramFragmentKey v4C = new(0x0A000001U, 0x0A000002U, 43, 17);
        IPv6DatagramFragmentKey v6A = new(0x20010DB800000000UL, 1UL, 0x20010DB800000000UL, 2UL, 99U);
        IPv6DatagramFragmentKey v6B = new(0x20010DB800000000UL, 1UL, 0x20010DB800000000UL, 2UL, 99U);

        await Assert.That(v4A).IsEqualTo(v4B);
        await Assert.That(v4A.GetHashCode()).IsEqualTo(v4B.GetHashCode());
        await Assert.That(v4A).IsNotEqualTo(v4C);
        await Assert.That(v6A).IsEqualTo(v6B);
        await Assert.That(FragmentReassemblyOptions.IPv4.OverlapPolicy)
            .IsEqualTo(FragmentOverlapPolicy.KeepLargestDuplicate);
        await Assert.That(FragmentReassemblyOptions.IPv6.OverlapPolicy)
            .IsEqualTo(FragmentOverlapPolicy.DiscardDatagram);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-OPTS-INVALID")]
    public async Task ReassemblyOptions_RefusesInvalidValues()
    {
        FragmentReassemblyOptions[] invalid =
        [
            FragmentReassemblyOptions.IPv4 with { MaxPending = 0 },
            FragmentReassemblyOptions.IPv4 with { MaxBufferedBytes = 0 },
            FragmentReassemblyOptions.IPv4 with { MaxDatagramLength = 0 },
            FragmentReassemblyOptions.IPv4 with { MaxFragments = 0 },
            FragmentReassemblyOptions.IPv4 with { NonLastAlignment = 0 },
            FragmentReassemblyOptions.IPv4 with { OverlapPolicy = (FragmentOverlapPolicy)99 },
            FragmentReassemblyOptions.IPv4 with { EvictionPolicy = (FragmentEvictionPolicy)99 },
            FragmentReassemblyOptions.IPv4 with { GapPolicy = (FragmentGapPolicy)99 },
        ];

        foreach (FragmentReassemblyOptions bad in invalid)
        {
            await Assert.That(bad.TryValidate(out string? problem)).IsFalse();
            await Assert.That(problem).IsNotNull();
            await Assert.That(() => new FragmentReassembler<int>(bad)).Throws<ArgumentException>();
        }
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-FRAG-PARTIAL")]
    public async Task ReassemblyPartialPrefixAndRestart_FollowContract()
    {
        FragmentReassemblyOptions opts = FragmentReassemblyOptions.IPv4 with
        {
            GapPolicy = FragmentGapPolicy.PrefixOnLastThenComplete,
            RestartOnZeroOffset = true,
        };
        FragmentReassembler<int> reassembler = new(opts);
        byte[] a = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] b = [9, 10, 11, 12, 13, 14, 15, 16];
        byte[] c = [17, 18, 19, 20, 21, 22, 23, 24];

        FragmentOutcome o1 = reassembler.Add(1, 0, true, a, 10);
        FragmentOutcome o2 = reassembler.Add(1, 16, false, c, 12);
        FragmentOutcome o3 = reassembler.Add(1, 8, true, b, 11);

        await Assert.That(o1.Kind).IsEqualTo(FragmentOutcomeKind.Pending);
        await Assert.That(o2.Kind).IsEqualTo(FragmentOutcomeKind.PartialPrefix);
        await Assert.That(o2.PrefixLength).IsEqualTo(8);
        await Assert.That(o2.DatagramLength).IsEqualTo(24);
        await Assert.That(o3.Kind).IsEqualTo(FragmentOutcomeKind.Complete);
        await Assert.That(o3.Payload!.Length).IsEqualTo(24);

        // RestartOnZeroOffset resets when a second offset-0 arrives.
        _ = reassembler.Add(2, 0, true, a, 20);
        FragmentOutcome restarted = reassembler.Add(2, 0, true, b, 21);
        await Assert.That(restarted.Flags.HasFlag(FragmentOutcomeFlags.Restarted)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-PEND-AT")]
    public async Task ReassemblyPendingLimit_AllowsExactCeiling()
    {
        FragmentReassembler<int> reassembler = new(FragmentReassemblyOptions.IPv4 with { MaxPending = 2 });
        FragmentOutcome o1 = reassembler.Add(1, 0, true, [1, 2, 3, 4], 0);
        FragmentOutcome o2 = reassembler.Add(2, 0, true, [5, 6, 7, 8], 1);

        await Assert.That(o1.Kind).IsEqualTo(FragmentOutcomeKind.Pending);
        await Assert.That(o2.Kind).IsEqualTo(FragmentOutcomeKind.Pending);
        await Assert.That(reassembler.PendingCount).IsEqualTo(2);
        await Assert.That(reassembler.EvictedCount).IsEqualTo(0L);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-PEND-RANGE")]
    public async Task ReassemblyPendingLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxPendingDatagrams.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxPendingDatagrams.TryParse("1048577", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxPendingDatagrams.TryParse("1048576", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-PEND-OFF")]
    public async Task ReassemblyPendingLimit_OffAllowsPastDefault()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxPendingDatagrams.Key, LimitValue.Off);

        FragmentReassembler<int> reassembler = new(FragmentReassemblyOptions.IPv4.WithLimits(stack.Limits));
        for (int i = 0; i < 1_030; i++)
        {
            _ = reassembler.Add(i, 0, true, [1, 2, 3, 4], i);
        }

        await Assert.That(reassembler.PendingCount).IsEqualTo(1_030);
        await Assert.That(reassembler.EvictedCount).IsEqualTo(0L);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-PEND-DEFAULT")]
    public async Task ReassemblyPendingLimit_DefaultIs1024()
    {
        await Assert.That(FragmentReassemblyOptions.IPv4.MaxPending).IsEqualTo(1_024);
        await Assert.That(FragmentReassemblyOptions.IPv6.MaxPending).IsEqualTo(1_024);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-STOR-ABOVE")]
    public async Task ReassemblyStorageLimit_EvictsAndDiscardsOversize()
    {
        FragmentReassemblyOptions opts = FragmentReassemblyOptions.IPv4 with { MaxBufferedBytes = 100 };
        FragmentReassembler<int> reassembler = new(opts);
        _ = reassembler.Add(1, 0, true, new byte[40], 1);
        _ = reassembler.Add(2, 0, true, new byte[40], 2);

        FragmentOutcome evicting = reassembler.Add(3, 0, true, new byte[30], 3);
        await Assert.That(evicting.Flags.HasFlag(FragmentOutcomeFlags.EvictedForBudget)).IsTrue();
        await Assert.That(evicting.DescribeLimitHit(opts)).Contains("reassembly.maxFragmentStorage");

        FragmentOutcome singleTooBig = reassembler.Add(4, 0, true, new byte[101], 4);
        await Assert.That(singleTooBig.Kind).IsEqualTo(FragmentOutcomeKind.Discarded);
        await Assert.That(singleTooBig.DiscardReason).IsEqualTo(FragmentDiscardReason.BufferLimit);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-STOR-RANGE")]
    public async Task ReassemblyStorageLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxFragmentStorage.TryParse("512 KiB", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxFragmentStorage.TryParse("2 TiB", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxFragmentStorage.TryParse("1 MiB", out _, out _)).IsTrue();
        await Assert.That(CoreLimits.MaxFragmentStorage.TryParse("1 TiB", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-STOR-OFF")]
    public async Task ReassemblyStorageLimit_OffResolvesUnbounded()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxFragmentStorage.Key, LimitValue.Off);

        FragmentReassemblyOptions opts = FragmentReassemblyOptions.IPv4.WithLimits(stack.Limits);
        await Assert.That(opts.MaxBufferedBytes).IsEqualTo(long.MaxValue);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-STOR-DEFAULT")]
    public async Task ReassemblyStorageLimit_DefaultIs64MiB()
    {
        await Assert.That(FragmentReassemblyOptions.IPv4.MaxBufferedBytes).IsEqualTo(67_108_864L);
        await Assert.That(FragmentReassemblyOptions.IPv6.MaxBufferedBytes).IsEqualTo(67_108_864L);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-FRAGS-AT")]
    public async Task ReassemblyFragsLimit_AllowsExactCeilingAndDuplicates()
    {
        FragmentReassembler<int> reassembler = new(FragmentReassemblyOptions.IPv4 with { MaxFragments = 3 });
        _ = reassembler.Add(1, 0, true, new byte[8], 1);
        _ = reassembler.Add(1, 8, true, new byte[8], 2);
        FragmentOutcome third = reassembler.Add(1, 16, true, new byte[8], 3);
        FragmentOutcome dup = reassembler.Add(1, 0, true, new byte[8], 4);

        await Assert.That(third.Kind).IsEqualTo(FragmentOutcomeKind.Pending);
        await Assert.That(dup.Kind).IsEqualTo(FragmentOutcomeKind.Pending);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-FRAGS-ABOVE")]
    public async Task ReassemblyFragsLimit_DiscardsFourthFragmentAndNamesLimit()
    {
        FragmentReassemblyOptions opts = FragmentReassemblyOptions.IPv4 with { MaxFragments = 3 };
        FragmentReassembler<int> reassembler = new(opts);
        _ = reassembler.Add(1, 0, true, new byte[8], 1);
        _ = reassembler.Add(1, 8, true, new byte[8], 2);
        _ = reassembler.Add(1, 16, true, new byte[8], 3);

        FragmentOutcome fourth = reassembler.Add(1, 24, true, new byte[8], 4);
        await Assert.That(fourth.Kind).IsEqualTo(FragmentOutcomeKind.Discarded);
        await Assert.That(fourth.DiscardReason).IsEqualTo(FragmentDiscardReason.FragmentLimit);
        await Assert.That(reassembler.BufferedBytes).IsEqualTo(0L);
        await Assert.That(fourth.DescribeLimitHit(opts)).Contains("reassembly.maxFragmentsPerDatagram");
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-FRAGS-RANGE")]
    public async Task ReassemblyFragsLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxFragmentsPerDatagram.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxFragmentsPerDatagram.TryParse("1000001", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxFragmentsPerDatagram.TryParse("1000000", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-FRAGS-OFF")]
    public async Task ReassemblyFragsLimit_OffAcceptsPastFiniteCap()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxFragmentsPerDatagram.Key, LimitValue.Off);

        FragmentReassemblyOptions opts = (FragmentReassemblyOptions.IPv4 with { MaxFragments = 3 })
            .WithLimits(stack.Limits);
        FragmentReassembler<int> reassembler = new(opts);
        for (int i = 0; i < 6; i++)
        {
            FragmentOutcome outcome = reassembler.Add(1, i * 8, true, new byte[8], i);
            await Assert.That(outcome.Kind).IsEqualTo(FragmentOutcomeKind.Pending);
        }
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-FRAGS-DEFAULT")]
    public async Task ReassemblyFragsLimit_DefaultIs8192()
    {
        await Assert.That(FragmentReassemblyOptions.IPv4.MaxFragments).IsEqualTo(8_192);
        await Assert.That(FragmentReassemblyOptions.IPv6.MaxFragments).IsEqualTo(8_192);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-STREAM-GUARDS")]
    public async Task ReassemblyStreamBuffer_RefusesInvalidConsumeAndConfigs()
    {
        SequenceStreamBuffer buf = new(new StreamReassemblyConfig());
        await Assert.That(buf.TryAppend(1, ReadOnlyMemory<byte>.Empty)).IsTrue();
        await Assert.That(buf.TryAppend(1, new byte[] { 1, 2, 3, 4 })).IsTrue();
        buf.Consume(0);
        await Assert.That(buf.ContiguousLength).IsEqualTo(4);
        await Assert.That(() => buf.Consume(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => buf.Consume(5)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new StreamReassemblyConfig { MaxRebases = 0 }).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SBUF-AT")]
    public async Task ReassemblyStreamBufLimit_AllowsExactCeiling()
    {
        SequenceStreamBuffer buf = new(new StreamReassemblyConfig { MaxBufferSize = 4_096, MaxPduSize = 4_096 });
        await Assert.That(buf.TryAppend(0, new byte[2_048], 0, out StreamAppendRefusal r1)).IsTrue();
        await Assert.That(buf.TryAppend(4_096, new byte[2_048], 1, out StreamAppendRefusal r2)).IsTrue();
        await Assert.That(r1).IsEqualTo(StreamAppendRefusal.None);
        await Assert.That(r2).IsEqualTo(StreamAppendRefusal.None);
        await Assert.That(buf.BufferedLength).IsEqualTo(4_096L);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SBUF-RANGE")]
    public async Task ReassemblyStreamBufLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxStreamBufferSize.TryParse("2 KiB", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxStreamBufferSize.TryParse("2 GiB", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxStreamBufferSize.TryParse("4 KiB", out _, out _)).IsTrue();
        await Assert.That(CoreLimits.MaxStreamBufferSize.TryParse("1 GiB", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SBUF-OFF")]
    public async Task ReassemblyStreamBufLimit_OffAllowsPastDefault1MiB()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxStreamBufferSize.Key, LimitValue.Off);

        StreamReassemblyConfig resolved = new StreamReassemblyConfig().WithLimits(stack.Limits);
        SequenceStreamBuffer buf = new(resolved);
        await Assert.That(buf.TryAppend(0, new byte[1_200_000], 0, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SPDU-AT")]
    public async Task ReassemblyStreamPduLimit_AllowsExactCeiling()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxStreamPduSize.Key, LimitValue.Of(4_096));

        StreamReassemblyConfig resolved = new StreamReassemblyConfig().WithLimits(stack.Limits);
        LengthPrefixDetector detector = new(0, 2, true, true, 2, resolved.MaxPduSize);
        byte[] pdu = new byte[4_096];
        pdu[0] = 0x10;
        pdu[1] = 0x00;

        await Assert.That(resolved.MaxPduSize).IsEqualTo(4_096);
        await Assert.That(detector.Detect(pdu).IsComplete).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SPDU-ABOVE")]
    public async Task ReassemblyStreamPduLimit_GlobalOverrideCapsProtocolLimit()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxStreamPduSize.Key, LimitValue.Of(4_096));

        StreamReassemblyConfig resolved = new StreamReassemblyConfig { MaxPduSize = 32_768 }.WithLimits(stack.Limits);
        LengthPrefixDetector detector = new(0, 2, true, true, 2, resolved.MaxPduSize);
        byte[] oversize = new byte[4_097];
        oversize[0] = 0x10;
        oversize[1] = 0x01;

        await Assert.That(resolved.MaxPduSize).IsEqualTo(4_096);
        await Assert.That(resolved.PduLimitDefinition.Key).IsEqualTo(CoreLimits.MaxStreamPduSize.Key);
        await Assert.That(detector.Detect(oversize).IsInvalid).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SPDU-RANGE")]
    public async Task ReassemblyStreamPduLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxStreamPduSize.TryParse("512 B", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxStreamPduSize.TryParse("2 GiB", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxStreamPduSize.TryParse("1 KiB", out _, out _)).IsTrue();
        await Assert.That(CoreLimits.MaxStreamPduSize.TryParse("1 GiB", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-SPDU-OFF")]
    public async Task ReassemblyStreamPduLimit_OffRespectsBufferAndWireMax()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();
        _ApplyLimit(settings, CoreLimits.MaxStreamPduSize.Key, LimitValue.Off);
        _ApplyLimit(settings, CoreLimits.MaxStreamBufferSize.Key, LimitValue.Of(2 * 1024 * 1024));

        StreamReassemblyConfig unconstrained = new StreamReassemblyConfig().WithLimits(stack.Limits);
        StreamReassemblyConfig wireCapped = new StreamReassemblyConfig { WirePduMaximum = 65_535 }
            .WithLimits(stack.Limits);

        await Assert.That(unconstrained.MaxPduSize).IsEqualTo(2 * 1024 * 1024);
        await Assert.That(wireCapped.MaxPduSize).IsEqualTo(65_535);
        await Assert.That(wireCapped.PduLimitedByWireFormat).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-REBASE-AT")]
    public async Task ReassemblyRebaseLimit_AllowsExactCeiling()
    {
        SequenceStreamBuffer buf = new(new StreamReassemblyConfig { MaxRebases = 2 });
        await Assert.That(buf.TryAppend(100, new byte[4], 0, out _)).IsTrue();
        await Assert.That(buf.TryAppend(90, new byte[4], 1, out _)).IsTrue();
        await Assert.That(buf.TryAppend(80, new byte[4], 2, out StreamAppendRefusal r)).IsTrue();
        await Assert.That(buf.RebaseCount).IsEqualTo(2);
        await Assert.That(r).IsEqualTo(StreamAppendRefusal.None);
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-REBASE-RANGE")]
    public async Task ReassemblyRebaseLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxStreamRebases.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxStreamRebases.TryParse("65537", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxStreamRebases.TryParse("65536", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-REASSEMBLY-REBASE-DEFAULT")]
    public async Task ReassemblyRebaseLimit_DefaultIs64()
    {
        await Assert.That(new StreamReassemblyConfig().MaxRebases).IsEqualTo(64);
    }

    #endregion

    #region ValueCache limit cards

    [Test]
    [Property("Card", "TEST-VCACHE-ROWS-RANGE")]
    public async Task ValueCacheRowsLimit_RefusesOutOfRange()
    {
        await Assert.That(CoreLimits.MaxValueCacheRows.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxValueCacheRows.TryParse("1099511627777", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxValueCacheRows.TryParse("1099511627776", out _, out _)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-VCACHE-ROWS-DEFAULT")]
    public async Task ValueCacheRowsLimit_DefaultIs100Million()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();

        await Assert.That(stack.Limits.MaxValueCacheRows.Ceiling).IsEqualTo(100_000_000L);
    }

    #endregion

    #region Stack primitives, stores, and protocols cards

    [Test]
    [Property("Card", "TEST-STACK-STANDALONE-TARGETS")]
    public async Task StackStandalone_CoreProjectReferencesOnlyAllowedLibraries()
    {
        string? dir = AppContext.BaseDirectory;
        string? csproj = null;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "NetworkInspector.Core", "NetworkInspector.Core.csproj");
            if (File.Exists(candidate))
            {
                csproj = candidate;
                break;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }

        await Assert.That(csproj).IsNotNull();
        System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(csproj!);
        string[] packageRefs = [.. doc.Descendants("PackageReference").Select(static e => (string?)e.Attribute("Include") ?? "")];
        string[] projectRefs = [.. doc.Descendants("ProjectReference").Select(static e => (string?)e.Attribute("Include") ?? "")];

        await Assert.That(packageRefs).IsEmpty();
        await Assert.That(projectRefs.Any(static p => p.Contains("NetworkInspector.Values.csproj", StringComparison.Ordinal))).IsTrue();
        await Assert.That(projectRefs.Any(static p => p.Contains("NetworkInspector.Limits.csproj", StringComparison.Ordinal))).IsTrue();
        await Assert.That(projectRefs.Any(static p => p.Contains("NetworkInspector.Settings.csproj", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-STACK-NAME-NO-ALLOC")]
    public async Task StackNameValidation_AllocatesZeroBytesInLoop()
    {
        string longDesc = new('a', 12_000);
        // Warmup
        _ = NameValidation.IsValidName("ip.src");
        _ = NameValidation.IsValidUiName("Ethernet");
        _ = NameValidation.IsValidDescription(longDesc);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool ok = true;
        for (int i = 0; i < 1_000; i++)
        {
            ok &= NameValidation.IsValidName("tcp.flags.syn");
            ok &= NameValidation.IsValidUiName("Ethernet");
            ok &= NameValidation.IsValidDescription(longDesc);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        await Assert.That(ok).IsTrue();
        await Assert.That(after - before).IsEqualTo(0L);
    }

    [Test]
    [Property("Card", "TEST-STACK-LIMIT-CACHED-PAYLOAD")]
    public async Task StackLimitCachedPayload_DefaultRangeAndOffHold()
    {
        using SettingsManager settings = new();
        FrameInterfaceRegistry registry = new();
        StackBuilder builder = new(settings, registry);
        using Stack stack = builder.Build();

        await Assert.That(stack.Limits.MaxCachedPayload.Ceiling).IsEqualTo(4L * 1024 * 1024 * 1024);
        await Assert.That(CoreLimits.MaxCachedPayload.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxCachedPayload.TryParse("1125899906842625 B", out _, out _)).IsFalse();
        await Assert.That(CoreLimits.MaxCachedPayload.TryParse("1 B", out _, out _)).IsTrue();
        await Assert.That(CoreLimits.MaxCachedPayload.TryParse("1024 TiB", out LimitValue maxVal, out _)).IsTrue();
        await Assert.That(maxVal.Value).IsEqualTo(1_125_899_906_842_624L);

        _ApplyLimit(settings, CoreLimits.MaxCachedPayload.Key, LimitValue.Off);
        await Assert.That(registry.CachedPayloadLimit.IsOff).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-STACK-ENDIAN-SHORT")]
    public async Task StackEndianReader_ShortSlicesThrowOutOfRange()
    {
        EndianReader be = new(byteSwapped: BitConverter.IsLittleEndian);
        EndianReader le = new(byteSwapped: !BitConverter.IsLittleEndian);

        await Assert.That(() => be.ReadU16(new byte[1])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => be.ReadU32(new byte[3])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => be.ReadU64(new byte[7])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => le.ReadU16(new byte[1])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => le.ReadU32(new byte[3])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => le.ReadU64(new byte[7])).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Property("Card", "TEST-STACK-LZ4-CONCURRENT")]
    public async Task StackLz4Codec_ConcurrentCompressDecompressHasNoInterference()
    {
        int failures = 0;
        Parallel.For(0, 4, threadIdx =>
        {
            byte[] src = new byte[16_384];
            for (int i = 0; i < src.Length; i++)
            {
                src[i] = (byte)((i / 16 + threadIdx * 17) & 0xFF);
            }
            byte[] comp = new byte[Lz4Codec.MaxCompressedSize(src.Length)];
            byte[] dst = new byte[src.Length];

            for (int iter = 0; iter < 50; iter++)
            {
                int compLen = Lz4Codec.Compress(src, comp);
                int dstLen = compLen > 0 ? Lz4Codec.Decompress(comp.AsSpan(0, compLen), dst) : -1;
                if (dstLen != src.Length || !src.AsSpan().SequenceEqual(dst))
                {
                    _ = Interlocked.Increment(ref failures);
                }
            }
        });

        await Assert.That(failures).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-STACK-PRNG-RANGE")]
    public async Task StackPrng_BoundedRangesHandleDegenerateAndFullDomains()
    {
        Xoroshiro128PlusPlus rng = new(42UL);
        await Assert.That(rng.NextRange(5, 5)).IsEqualTo(5);
        await Assert.That(rng.NextRange(10, 3)).IsEqualTo(10);

        for (int i = 0; i < 64; i++)
        {
            int v = rng.NextRange(-10, 10);
            await Assert.That(v >= -10 && v < 10).IsTrue();
            int wide = rng.NextRange(int.MinValue, int.MaxValue);
            await Assert.That(wide < int.MaxValue).IsTrue();
        }
    }

    [Test]
    [Property("Card", "TEST-STACK-PARSE-ERRORS-THREAD")]
    public async Task StackParseErrors_CrossThreadTransferPreservesOriginalError()
    {
        ParseResult<int> first = ParseError.InvalidData("ip", "bad ihl");
        Task<ParseError> reader = Task.Run(() => first.Error);

        // Produce an unrelated error on the original thread right away.
        ParseResult<int> second = ParseError.Custom("tcp", "bad flag");
        ParseError secondErr = second.Error;
        ParseError transferred = await reader;

        await Assert.That(transferred.Kind).IsEqualTo(ParseErrorKind.InvalidData);
        await Assert.That(transferred.ProtocolName).IsEqualTo("ip");
        await Assert.That(transferred.Message).IsEqualTo("bad ihl");
        await Assert.That(secondErr.ProtocolName).IsEqualTo("tcp");
    }

    [Test]
    [Property("Card", "TEST-STACK-BUILD-DIAGNOSTICS")]
    public async Task StackBuildDiagnostics_FormatExactSeveritiesAndMessages()
    {
        BuildCallbackWarning missingFrame = new(BuildCallbackWarningKind.MissingFrameProtocol, "frame", 0);
        BuildCallbackWarning unresolved = new(BuildCallbackWarningKind.Field, "ip.src", 2);
        BuildSettingWarning settingWarn = new("packet.maxProtocolDepth", SettingLoadResult.OutOfRange, "bad");
        BuildStartupError startupErr = new(new ProtocolId(1), "demo", "Demo", new InvalidOperationException("boom"));

        await Assert.That(missingFrame.Severity).IsEqualTo(BuildDiagnosticSeverity.Warning);
        await Assert.That(missingFrame.ToString()).Contains("frame");
        await Assert.That(unresolved.Severity).IsEqualTo(BuildDiagnosticSeverity.Warning);
        await Assert.That(unresolved.CallbackCount).IsEqualTo(2);
        await Assert.That(settingWarn.Severity).IsEqualTo(BuildDiagnosticSeverity.Warning);
        await Assert.That(settingWarn.Message).IsEqualTo("packet.maxProtocolDepth: bad");
        await Assert.That(startupErr.Severity).IsEqualTo(BuildDiagnosticSeverity.Error);
        await Assert.That(startupErr.ToString()).Contains("demo");
        await Assert.That(startupErr.ToString()).Contains("boom");
    }

    [Test]
    [Property("Card", "TEST-STACK-MODES-VOCAB")]
    public async Task StackModesAndErrorVocabularies_CoverAllValuesAnd64BitOffsets()
    {
        FrameReadErrorEventArgs readErr = new()
        {
            FrameIndex = 42,
            FileOffset = 6_000_000_000L,
            Kind = FrameReadErrorKind.SourceFileChanged,
            Message = "changed",
        };
        ExportErrorEventArgs exportErr = new()
        {
            ItemIndex = 99,
            Kind = ExportErrorKind.StackMismatch,
            Message = "mismatch",
        };
        FieldTreeMode defaultTree = default;
        ErrorToleranceMode defaultTolerance = default;

        await Assert.That(defaultTree).IsEqualTo(FieldTreeMode.Build);
        await Assert.That(defaultTolerance).IsEqualTo(ErrorToleranceMode.Tolerant);
        await Assert.That(Enum.GetValues<FrameReadErrorKind>().Length).IsEqualTo(8);
        await Assert.That(Enum.GetValues<ExportErrorKind>().Length).IsEqualTo(7);
        await Assert.That(readErr.FrameIndex).IsEqualTo(42);
        await Assert.That(readErr.FileOffset).IsEqualTo(6_000_000_000L);
        await Assert.That(exportErr.ItemIndex).IsEqualTo(99);
    }

    [Test]
    [Property("Card", "TEST-STACK-LISTENER-EXPORTER")]
    public async Task StackListenerAndExporterContracts_SupportUnsubscribeAndTolerance()
    {
        // Tolerant listener unsubscribes on return false, supports idempotent OnFinish, and reports monotonic bytes.
        TestListener tolerant = new() { ErrorTolerance = ErrorToleranceMode.Tolerant };
        List<ExportErrorEventArgs> tolerantErrors = [];
        tolerant.ItemSkipped += (_, e) => tolerantErrors.Add(e);

        bool keep1 = tolerant.OnPacket(null!); // triggers recoverable skip in Tolerant -> continues
        bool keep2 = tolerant.OnPacket(null!); // written
        bool keep3 = tolerant.OnPacket(null!); // target reached -> unsubscribes
        tolerant.OnFinish();
        tolerant.OnFinish();

        await Assert.That(keep1).IsTrue();
        await Assert.That(keep2).IsTrue();
        await Assert.That(keep3).IsFalse();
        await Assert.That(tolerant.SkippedCount).IsEqualTo(1);
        await Assert.That(tolerantErrors.Count).IsEqualTo(1);
        await Assert.That(tolerantErrors[0].ItemIndex).IsEqualTo(0);
        await Assert.That(tolerant.FinishCalls).IsEqualTo(2);
        await Assert.That(tolerant.EstimatedOutputBytes).IsEqualTo(128L);

        // Strict listener notifies ItemSkipped once for the triggering error and aborts immediately.
        TestListener strict = new() { ErrorTolerance = ErrorToleranceMode.Strict };
        List<ExportErrorEventArgs> strictErrors = [];
        strict.ItemSkipped += (_, e) => strictErrors.Add(e);

        bool strictKeep = strict.OnPacket(null!);
        strict.OnFinish();
        strict.OnFinish();

        await Assert.That(strictKeep).IsFalse();
        await Assert.That(strictErrors.Count).IsEqualTo(1);
        await Assert.That(strictErrors[0].ItemIndex).IsEqualTo(0);
        await Assert.That(strict.SkippedCount).IsEqualTo(1);
        await Assert.That(strict.WrittenCount).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-STACK-OUTER-CONCURRENT")]
    public async Task StackChunkedOuterArray_ConcurrentReadersAcrossGrowth()
    {
        ChunkedOuterArray<int[]> table = new(4);
        int published = 0;
        int misses = 0;

        Task writer = Task.Run(() =>
        {
            for (int c = 0; c < 128; c++)
            {
                int captured = c;
                _ = table.GetOrAllocateChunk(c, () => [captured]);
                Volatile.Write(ref published, c + 1);
            }
        });

        Parallel.For(0, 4, _ =>
        {
            while (Volatile.Read(ref published) < 128)
            {
                int count = Volatile.Read(ref published);
                for (int c = 0; c < count; c++)
                {
                    int[]? chunk = table.GetChunk(c);
                    if (chunk is null || chunk[0] != c)
                    {
                        _ = Interlocked.Increment(ref misses);
                    }
                }
            }
        });

        await writer;
        await Assert.That(misses).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-STACK-CACHE-BAD-BUDGET")]
    public async Task StackTwoQueueCache_RefusesInvalidBudgets()
    {
        await Assert.That(() => TwoQueueCache.CreateBounded<int, int>(-1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TwoQueueCache.Create2QCustom<int, int>(100, 101, 50))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TwoQueueCache.Create2QCustom<int, int>(100, -1, 50))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Property("Card", "TEST-STACK-PROTO-CONTRACTS")]
    public async Task StackProtocolContract_StartupFailureIsolatedAndShutdownRunsForAll()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        LifecycleProto p1 = new("lc.one", throwOnStart: true);
        LifecycleProto p2 = new("lc.two", throwOnStart: false);
        _ = builder.RegisterProtocol(p1);
        _ = builder.RegisterProtocol(p2);

        using Stack stack = builder.Build();
        await Assert.That(p2.Started).IsTrue();
        await Assert.That(stack.BuildDiagnostics.Span.ToArray().OfType<BuildStartupError>().Count()).IsEqualTo(1);

        stack.Shutdown();
        await Assert.That(p1.ShutDown).IsTrue();
        await Assert.That(p2.ShutDown).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-STACK-BUILDER-DEFERRED")]
    public async Task StackBuilderDeferredCallbacks_FireImmediateLateAndWarnWhenUnresolved()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        bool immediateFired = false;
        bool lateFired = false;

        builder.WhenProtocolRegistered("packet", _ => immediateFired = true);
        builder.WhenProtocolRegistered("late.proto", _ => lateFired = true);
        builder.WhenFieldRegistered("never.registered", _ => { });
        _ = builder.RegisterProtocol(new LifecycleProto("late.proto", throwOnStart: false));

        using Stack stack = builder.Build();
        BuildCallbackWarning[] warnings = [.. stack.BuildDiagnostics.Span.ToArray().OfType<BuildCallbackWarning>()];

        await Assert.That(immediateFired).IsTrue();
        await Assert.That(lateFired).IsTrue();
        await Assert.That(warnings.Any(static w => w.Name == "never.registered" && w.CallbackCount == 1)).IsTrue();
    }

    #endregion

    #region Helpers

    private static void _ApplyLimit(SettingsManager settings, string key, LimitValue value)
    {
        Setting setting = settings.GetSetting(key)!;
        setting.SetPendingValue(SettingValue.Limit(value));
        setting.Apply();
    }

    private sealed class SpecNullSource : IFrameSource
    {
        public string UiName => "SpecNull";
        public string? Description => null;
        public bool IsRunning => false;
        public int? EstimatedFrameCount => 0;
        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry) { }
        public Frame? NextFrame(CancellationToken cancellationToken = default) => null;
        public void Stop() => _ = UiName;
        public void Dispose() { }
    }

    private sealed class RecursiveDepthProto : IProtocol
    {
        public string Name => "rec.depth";
        public string UiName => "Rec Depth";
        internal ProtocolId SelfId { get; set; }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            byte remaining = data.Span[0];
            if (remaining <= 1)
            {
                return data.Length;
            }
            return parentField.CallProtocol(SelfId, new byte[] { (byte)(remaining - 1) }, in context);
        }
    }

    private sealed class LifecycleProto(string name, bool throwOnStart) : IProtocol
    {
        public string Name => name;
        public string UiName => name;
        internal bool Started { get; private set; }
        internal bool ShutDown { get; private set; }

        public void OnStart(Stack stack)
        {
            if (throwOnStart)
            {
                throw new InvalidOperationException("startup failed");
            }
            Started = true;
        }

        public void OnShutdown(Stack stack) => ShutDown = true;

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
            => data.Length;
    }

    private sealed class TestListener : IPacketListener, IErrorTolerantExporter
    {
        private int _InputIndex;
        public string UiName => "TestListener";
        public string? Description => null;
        public int WrittenCount { get; private set; }
        public int SkippedCount { get; private set; }
        public int ErrorCount => SkippedCount;
        public bool HasErrors => ErrorCount > 0;
        public bool IsFinished { get; private set; }
        public ErrorToleranceMode ErrorTolerance { get; set; } = ErrorToleranceMode.Tolerant;
        public event EventHandler<ExportErrorEventArgs>? ItemSkipped;
        internal int FinishCalls { get; private set; }
        public long EstimatedOutputBytes => 128L;

        public bool OnPacket(Packet packet)
        {
            int index = _InputIndex++;
            if (index == 0)
            {
                SkippedCount++;
                ItemSkipped?.Invoke(this, new ExportErrorEventArgs
                {
                    ItemIndex = index,
                    Kind = ExportErrorKind.MalformedData,
                    Message = "Malformed packet",
                });
                if (ErrorTolerance == ErrorToleranceMode.Strict)
                {
                    IsFinished = true;
                    return false;
                }
                return true;
            }

            WrittenCount++;
            if (WrittenCount >= 2)
            {
                IsFinished = true;
                return false;
            }
            return true;
        }

        public void OnFinish()
        {
            FinishCalls++;
            IsFinished = true;
        }
    }

    #endregion
}
