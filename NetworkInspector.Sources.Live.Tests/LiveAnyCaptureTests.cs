// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Unit and integration tests for cross-platform <c>any</c> multi-interface capture, error precedence, and 64-bit
/// kernel ring-buffer tapering in <see cref="LiveSource"/>. Executes strictly in-memory against
/// <see cref="FakePcapNative"/>.
/// </summary>
public sealed class LiveAnyCaptureTests
{
    #region Packet fixtures

    /// <summary>Builds a valid 46-byte synthetic Ethernet/IPv4/UDP packet.</summary>
    private static byte[] _EthernetUdpPacket(ushort dstPort)
    {
        byte[] frame = new byte[46];
        frame[12] = 0x08;
        frame[13] = 0x00;
        frame[14] = 0x45;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(16, 2), 32);
        frame[22] = 64;
        frame[23] = 17;
        frame[26] = 192;
        frame[28] = 2;
        frame[29] = 1;
        frame[30] = 192;
        frame[32] = 2;
        frame[33] = 2;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(34, 2), 12345);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(36, 2), dstPort);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(38, 2), 12);
        return frame;
    }

    /// <summary>Builds a valid 36-byte BSD loopback (<c>DLT_NULL</c>, <c>AF_INET = 2</c>) IPv4/UDP packet.</summary>
    private static byte[] _LoopbackUdpPacket(ushort dstPort)
    {
        byte[] frame = new byte[36];
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(0, 4), 2u);
        frame[4] = 0x45;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(6, 2), 32);
        frame[12] = 64;
        frame[13] = 17;
        frame[16] = 127;
        frame[19] = 1;
        frame[20] = 127;
        frame[23] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(24, 2), 54321);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(26, 2), dstPort);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(28, 2), 12);
        return frame;
    }

    #endregion

    #region Multi-interface any capture

    [Test, Property("Card", "TEST-LIVE-ANY")]
    public async Task AnySelectorCapturesAcrossUsableAdaptersPreservesLinkTypesSurvivesSingleDisconnectAndSumsDrops()
    {
        using FakePcapNative native = new()
        {
            HeaderLayout = PcapHeaderLayout.LinuxLp64,
            SupportsNanoPrecision = true,
        };

        // 4 adapters: eth0 (Up, Ethernet), lo0 (Loopback, DLT_NULL=0), eth1 (Down), usb0 (Up, Activate fails with
        // control chars).
        native.Devices.Add(new NativePcapDevice("eth0", "Ethernet NIC", InterfaceDiscovery.PcapIfUp, [new NativePcapAddress("192.0.2.10",
            null)]));
        native.Devices.Add(new NativePcapDevice("lo0", "Loopback", InterfaceDiscovery.PcapIfLoopback, [new NativePcapAddress("127.0.0.1",
            null)]));
        native.Devices.Add(new NativePcapDevice("eth1", "Down NIC", 0u, []));
        native.Devices.Add(new NativePcapDevice("usb0", "Faulty USB NIC", InterfaceDiscovery.PcapIfUp, []));

        FakeDeviceBehavior eth0 = native.ConfigureDevice("eth0");
        eth0.DataLinkValue = 1; // DLT_EN10MB -> LinkType.Ethernet
        // Record initial stats baseline before Start() so Start() captures the near-wrap counter, then yields two
        // frames and EOF with wrapped stats.
        eth0.CurrentStats = new NativePcapStats(10, 4_294_967_290u, 2u);
        eth0.Steps.Enqueue(new FakePacketStep(0));
        byte[] ethPayload1 = _EthernetUdpPacket(53);
        byte[] ethPayload2 = _EthernetUdpPacket(5353);
        eth0.Steps.Enqueue(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_001, 100, (uint)ethPayload1
            .Length), ethPayload1,
            StatsAfter: new NativePcapStats(11, 10u, 5u))); // 32-bit wrap: +16 drops -> 4_294_967_306
        eth0.Steps.Enqueue(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_003, 300, (uint)ethPayload2
            .Length), ethPayload2));
        eth0.Steps.Enqueue(new FakePacketStep(-2));

        FakeDeviceBehavior lo0 = native.ConfigureDevice("lo0");
        lo0.DataLinkValue = 0; // DLT_NULL -> LinkType.Null
        byte[] loPayload = _LoopbackUdpPacket(8053);
        lo0.Steps.Enqueue(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_002, 200, (uint)loPayload.Length),
            loPayload,
            StatsAfter: new NativePcapStats(5, 7u, 3u)));
        // lo0 disconnects mid-capture with PCAP_ERROR (-1) carrying control characters; Tolerant mode must keep eth0
        // running.
        lo0.Steps.Enqueue(new FakePacketStep(-1, ErrorMessage: "adapter\r\n\u001bremoved"));

        FakeDeviceBehavior usb0 = native.ConfigureDevice("usb0");
        usb0.ActivateResult = -1;
        usb0.ActivateError = "driver\r\n\u001bfailed";

        LiveSourceOptions options = new()
        {
            CaptureFilter = "udp",
            ErrorTolerance = ErrorToleranceMode.Tolerant,
        };
        bool opened = LiveSource.TryOpenCore("any", native, EmptyOsNetworkInterfaceProvider.Instance,
            out LiveSource? source, out LiveCaptureError? err, options);
        await Assert.That(opened).IsTrue().Because(err?.Message ?? string.Empty);
        await Assert.That(err).IsNull();

        // Down eth1 was never created; failing usb0 was created once and closed immediately (zero handle leak).
        await Assert.That(native.ConfigureDevice("eth1").CreatedCount).IsEqualTo(0);
        await Assert.That(usb0.CreatedCount).IsEqualTo(1);
        await Assert.That(usb0.ClosedCount).IsEqualTo(1);

        List<FrameReadErrorEventArgs> skippedEvents = [];
        List<Frame> captured = [];
        using MemoryStream pcapngStream = new();
        using (LiveSource live = source!)
        {
            // Startup diagnostics sanitize control characters from usb0's driver failure.
            await Assert.That(live.StartupWarnings.Count).IsEqualTo(1);
            await Assert.That(live.StartupWarnings[0]).Contains("usb0");
            await Assert.That(live.StartupWarnings[0]).DoesNotContain("\r");
            await Assert.That(live.StartupWarnings[0]).DoesNotContain("\n");
            await Assert.That(live.StartupWarnings[0]).DoesNotContain("\u001b");

            live.FrameSkipped += (_, e) => skippedEvents.Add(e);
            FrameInterfaceRegistry registry = new();
            live.Start(registry.RegisterSource(live), registry);

            using PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(pcapngStream).Build();
            while (live.NextFrame() is { } frame)
            {
                captured.Add(frame);
                _ = exporter.OnFrame(frame);
            }

            exporter.OnFinish();

            // lo0 delivered immediately despite eth0's initial timeout, and eth0 delivered its 2nd frame after lo0
            // disconnected!
            await Assert.That(captured.Count).IsEqualTo(3);
            await Assert.That(captured[0].LinkType).IsEqualTo(LinkType.Null);
            await Assert.That(captured[1].LinkType).IsEqualTo(LinkType.Ethernet);
            await Assert.That(captured[2].LinkType).IsEqualTo(LinkType.Ethernet);
            await Assert.That(captured[0].InterfaceId).IsNotEqualTo(captured[1].InterfaceId);

            // Single FrameSkipped raised for lo0 disconnect, with control characters sanitized.
            await Assert.That(skippedEvents.Count).IsEqualTo(1);
            await Assert.That(skippedEvents[0].Message).DoesNotContain("\u001b");

            // Drop counters summed monotonically across eth0 (4_294_967_306 kernel, 5 if) + lo0 (7 kernel, 3 if).
            await Assert.That(live.KernelDroppedFrameCount).IsEqualTo(4_294_967_313L);
            await Assert.That(live.InterfaceDroppedFrameCount).IsEqualTo(8L);
        }

        // All opened handles closed on Dispose.
        await Assert.That(eth0.ClosedCount).IsEqualTo(1);
        await Assert.That(lo0.ClosedCount).IsEqualTo(1);

        // Verify PCAPNG round-trip preserves both distinct Interface Description Blocks and their link types + filter
        // metadata.
        using (PcapngSource reader = PcapngSource.FromData(pcapngStream.ToArray()))
        {
            FrameInterfaceRegistry verifyReg = new();
            reader.Start(verifyReg.RegisterSource(reader), verifyReg);
            List<Frame> roundTripped = [];
            while (reader.NextFrame() is { } f)
            {
                roundTripped.Add(f);
            }

            await Assert.That(roundTripped.Count).IsEqualTo(3);
            await Assert.That(roundTripped[0].LinkType).IsEqualTo(LinkType.Null);
            await Assert.That(roundTripped[1].LinkType).IsEqualTo(LinkType.Ethernet);
            await Assert.That(verifyReg.TryGet(roundTripped[0].InterfaceId, out FrameInterfaceInfo? loInfo)).IsTrue();
            await Assert.That(verifyReg.TryGet(roundTripped[1].InterfaceId, out FrameInterfaceInfo? ethInfo)).IsTrue();
            await Assert.That(loInfo!.Properties[PcapInterfacePropertyKeys.Filter]).IsEqualTo("udp");
            await Assert.That(ethInfo!.Properties[PcapInterfacePropertyKeys.Filter]).IsEqualTo("udp");
        }

        // Also verify Linux native "any" device preference (when pcap_findalldevs exposes "any" directly, opens that
        // single handle).
        using FakePcapNative linuxNative = new();
        linuxNative.Devices.Add(new NativePcapDevice("any", "Pseudo-device that captures on all interfaces", InterfaceDiscovery.PcapIfUp, []));
        linuxNative.Devices.Add(new NativePcapDevice("eth0", "Ethernet", InterfaceDiscovery.PcapIfUp, []));
        FakeDeviceBehavior nativeAny = linuxNative.ConfigureDevice("any");
        nativeAny.DataLinkValue = 276; // DLT_LINUX_SLL2
        nativeAny.Steps.Enqueue(new FakePacketStep(-2));

        bool linuxOpened = LiveSource.TryOpenCore("ANY", linuxNative, EmptyOsNetworkInterfaceProvider.Instance,
            out LiveSource? linuxSource, out _);
        using (linuxSource)
        {
            await Assert.That(linuxOpened).IsTrue();
            await Assert.That(nativeAny.CreatedCount).IsEqualTo(1);
            await Assert.That(linuxNative.ConfigureDevice("eth0").CreatedCount).IsEqualTo(0);
        }
    }

    #endregion

    #region Zero-interface error precedence

    [Test, Property("Card", "TEST-LIVE-ANY-FAIL")]
    public async Task AnySelectorFailsClosedWithDeterministicErrorPrecedenceAndZeroLeakedHandles()
    {
        // 1. DriverNotInstalled when runtime is unavailable.
        using (FakePcapNative unavailable = new() { IsAvailable = false, UnavailableReason = "Npcap missing" })
        {
            bool ok = LiveSource.TryOpenCore("any", unavailable, EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? src, out LiveCaptureError? err);
            await Assert.That(ok).IsFalse();
            await Assert.That(src).IsNull();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.DriverNotInstalled);
        }

        // 2. InvalidFilter when every candidate adapter fails BPF compilation.
        using (FakePcapNative badFilter = new())
        {
            badFilter.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            badFilter.Devices.Add(new NativePcapDevice("lo0", null, InterfaceDiscovery.PcapIfLoopback, []));
            badFilter.ConfigureDevice("eth0").FilterError = "syntax error";
            badFilter.ConfigureDevice("lo0").FilterError = "syntax error";

            bool ok = LiveSource.TryOpenCore("any", badFilter, EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? src, out LiveCaptureError? err,
                new LiveSourceOptions { CaptureFilter = "not valid bpf" });
            await Assert.That(ok).IsFalse();
            await Assert.That(src).IsNull();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InvalidFilter);
            await Assert.That(badFilter.CloseCount).IsEqualTo(2);
        }

        // 3. PermissionDenied when permission denied blocked capture (even if another adapter failed generically).
        using (FakePcapNative noPerm = new())
        {
            noPerm.Devices.Add(new NativePcapDevice("usb0", null, InterfaceDiscovery.PcapIfUp, []));
            noPerm.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            noPerm.ConfigureDevice("usb0").ActivateResult = -1;
            noPerm.ConfigureDevice("eth0").ActivateResult = -8; // PCAP_ERROR_PERM_DENIED

            bool ok = LiveSource.TryOpenCore("any", noPerm, EmptyOsNetworkInterfaceProvider.Instance, out LiveSource? src,
                out LiveCaptureError? err);
            await Assert.That(ok).IsFalse();
            await Assert.That(src).IsNull();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.PermissionDenied);
            await Assert.That(noPerm.CloseCount).IsEqualTo(2);
        }

        // 4. InterfaceNotFound when 0 interfaces exist or all interfaces are down and non-loopback.
        using (FakePcapNative allDown = new())
        {
            allDown.Devices.Add(new NativePcapDevice("eth0", null, 0u, []));
            bool ok = LiveSource.TryOpenCore("any", allDown, EmptyOsNetworkInterfaceProvider.Instance, out LiveSource? src,
                out LiveCaptureError? err);
            await Assert.That(ok).IsFalse();
            await Assert.That(src).IsNull();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InterfaceNotFound);
            await Assert.That(allDown.CloseCount).IsEqualTo(0);
        }

        // 5. ActivationFailed when usable adapters fail activation for non-permission reasons.
        using (FakePcapNative actFail = new())
        {
            actFail.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            actFail.ConfigureDevice("eth0").ActivateResult = -1;
            actFail.ConfigureDevice("eth0").ActivateError = "adapter busy";

            bool ok = LiveSource.TryOpenCore("any", actFail, EmptyOsNetworkInterfaceProvider.Instance, out LiveSource? src,
                out LiveCaptureError? err);
            await Assert.That(ok).IsFalse();
            await Assert.That(src).IsNull();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.ActivationFailed);
            await Assert.That(actFail.CloseCount).IsEqualTo(1);
        }
    }

    #endregion

    #region Kernel buffer tapering and on-demand slabs

    [Test, Property("Card", "TEST-LIVE-ANY-BUFFER")]
    public async Task AnySelectorTapersPerHandleKernelBufferIn64BitRefusesBelowOneMiBAndAllocatesZeroIdleSlabs()
    {
        // 1. Default 64 MiB across N in {1, 2, 3, 15, 31}.
        (int Count, int ExpectedBytes)[] cases =
        [
            (1, 67_108_864),
            (2, 44_739_242),
            (3, 33_554_432),
            (15, 8_388_608),
            (31, 4_194_304),
        ];

        foreach ((int count, int expected) in cases)
        {
            using FakePcapNative native = new();
            for (int i = 0; i < count; i++)
            {
                string name = Invariant($"eth{i}");
                native.Devices.Add(new NativePcapDevice(name, null, InterfaceDiscovery.PcapIfUp, []));
                native.ConfigureDevice(name).Steps.Enqueue(new FakePacketStep(-2));
            }

            bool ok = LiveSource.TryOpenCore("any", native, EmptyOsNetworkInterfaceProvider.Instance, out LiveSource? src,
                out LiveCaptureError? err);
            using (src)
            {
                await Assert.That(ok).IsTrue().Because(err?.Message ?? string.Empty);
                long aggregate = 0;
                for (int i = 0; i < count; i++)
                {
                    int actual = native.ConfigureDevice(Invariant($"eth{i}")).RecordedBufferSize;
                    await Assert.That(actual).IsEqualTo(expected);
                    aggregate += actual;
                }

                await Assert.That(aggregate).IsLessThan(128L * 1024 * 1024);
            }
        }

        // 2. 64-bit arithmetic without 32-bit signed overflow: B = 1536 MiB across N = 2 ->
        // 1 GiB (1_073_741_824 B) per handle.
        using (FakePcapNative highBuf = new())
        {
            highBuf.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            highBuf.Devices.Add(new NativePcapDevice("eth1", null, InterfaceDiscovery.PcapIfUp, []));
            LiveSourceOptions highOpts = new()
            {
                KernelBufferSize = LimitValue.Of(1536L * 1024 * 1024),
            };
            bool highOk = LiveSource.TryOpenCore("any", highBuf, EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? highSrc, out _, highOpts);
            using (highSrc)
            {
                await Assert.That(highOk).IsTrue();
                await Assert.That(highBuf.ConfigureDevice("eth0").RecordedBufferSize).IsEqualTo(1_073_741_824);
                await Assert.That(highBuf.ConfigureDevice("eth1").RecordedBufferSize).IsEqualTo(1_073_741_824);
            }
        }

        // 3. B = 1 MiB across N = 4 -> floor(2 MiB / 5) = 419,430 B < 1 MiB ->
        // LimitExceeded naming live.kernelBufferSize.
        using (FakePcapNative tooSmall = new())
        {
            for (int i = 0; i < 4; i++)
            {
                tooSmall.Devices.Add(new NativePcapDevice(Invariant($"eth{i}"), null, InterfaceDiscovery.PcapIfUp, []));
            }

            LiveSourceOptions smallOpts = new()
            {
                KernelBufferSize = LimitValue.Of(1024L * 1024),
            };
            bool smallOk = LiveSource.TryOpenCore(
                "any",
                tooSmall,
                EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? smallSrc,
                out LiveCaptureError? smallErr,
                smallOpts);
            await Assert.That(smallOk).IsFalse();
            await Assert.That(smallSrc).IsNull();
            await Assert.That(smallErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.LimitExceeded);
            await Assert.That(smallErr.Value.Message).Contains("live.kernelBufferSize");
            await Assert.That(tooSmall.CloseCount).IsEqualTo(0);
        }

        // 4. live.kernelBufferSize = off tapers floor(2 * int.MaxValue / (N + 1)) across N > 1 handles in any mode.
        using (FakePcapNative offBuf = new())
        {
            offBuf.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            offBuf.Devices.Add(new NativePcapDevice("eth1", null, InterfaceDiscovery.PcapIfUp, []));
            LiveSourceOptions offOpts = new()
            {
                KernelBufferSize = LimitValue.Off,
            };
            bool offOk = LiveSource.TryOpenCore("any", offBuf, EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? offSrc, out _, offOpts);
            int expectedOffTaper = (int)((2L * int.MaxValue) / 3L);
            using (offSrc)
            {
                await Assert.That(offOk).IsTrue();
                await Assert.That(offBuf.ConfigureDevice("eth0").RecordedBufferSize).IsEqualTo(expectedOffTaper);
                await Assert.That(offBuf.ConfigureDevice("eth1").RecordedBufferSize).IsEqualTo(expectedOffTaper);
            }
        }

        // 5. 15 silent adapters + 1 active adapter delivering 10 small frames allocate at most one shared 64 KiB frame
        // slab (0 idle slab bytes).
        using (FakePcapNative sparse = new())
        {
            byte[] smallPayload = _EthernetUdpPacket(53);
            byte[] pinnedHdr = FakePcapNative.LinuxHeader(1_700_000_010, 0, (uint)smallPayload.Length);
            for (int i = 0; i < 15; i++)
            {
                string silent = Invariant($"idle{i}");
                sparse.Devices.Add(new NativePcapDevice(silent, null, InterfaceDiscovery.PcapIfUp, []));
                sparse.ConfigureDevice(silent).TimeoutWhenEmpty = true;
            }

            sparse.Devices.Add(new NativePcapDevice("active0", null, InterfaceDiscovery.PcapIfUp, []));
            FakeDeviceBehavior active = sparse.ConfigureDevice("active0");
            for (int f = 0; f < 10; f++)
            {
                active.Steps.Enqueue(new FakePacketStep(1, pinnedHdr, smallPayload));
            }

            LiveSourceOptions slabOpts = new()
            {
                MaxFrames = 10,
                FrameSlabSize = 65_536,
            };
            bool sparseOk = LiveSource.TryOpenCore("any", sparse, EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? sparseSrc, out _, slabOpts);
            await Assert.That(sparseOk).IsTrue();

            long beforeOpenRead = GC.GetAllocatedBytesForCurrentThread();
            using (LiveSource live = sparseSrc!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                int read = 0;
                while (live.NextFrame() is not null)
                {
                    read++;
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeOpenRead;
                await Assert.That(read).IsEqualTo(10);
                // 16 adapters * 64 KiB would be > 1 MiB; on-demand single shared slab stays well below 256 KiB.
                await Assert.That(allocated).IsLessThan(256L * 1024);
            }
        }
    }

    /// <summary>
    /// Exercises parameter guards, exact 1 MiB / <see cref="int.MaxValue"/> buffer boundaries, filter-length limit,
    /// missing <c>pcap_setnonblock</c> fallback, <c>Create</c> failure warnings,
    /// <see cref="ErrorToleranceMode.Strict"/>
    /// multi-slot stop, and idle multi-handle cancellation / concurrent disposal.
    /// </summary>
    [Test]
    public async Task AnyCaptureCoversBufferGuardsStrictModeNonBlockFallbackFilterLimitAndConcurrentMultiHandleStop()
    {
        // 1. TryComputePerHandleBufferSize parameter guard, exact 1 MiB floor, 1 byte below floor, and int.MaxValue
        // overflow safety.
        await Assert.That(() => LiveSource.TryComputePerHandleBufferSize(LiveLimits.KernelBufferSize.DefaultValue, 0,
            out _, out _))
            .Throws<ArgumentOutOfRangeException>();

        bool atFloor = LiveSource.TryComputePerHandleBufferSize(LimitValue.Of(1_572_864L), 2, out int floorBytes,
            out LiveCaptureError? floorErr);
        await Assert.That(atFloor).IsTrue();
        await Assert.That(floorBytes).IsEqualTo(1_048_576);
        await Assert.That(floorErr).IsNull();

        bool belowFloor = LiveSource.TryComputePerHandleBufferSize(LimitValue.Of(1_572_863L), 2, out int belowBytes,
            out LiveCaptureError? belowErr);
        await Assert.That(belowFloor).IsFalse();
        await Assert.That(belowBytes).IsEqualTo(0);
        await Assert.That(belowErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.LimitExceeded);

        bool maxCeiling = LiveSource.TryComputePerHandleBufferSize(LimitValue.Of(int.MaxValue), 2, out int maxBytes,
            out _);
        await Assert.That(maxCeiling).IsTrue();
        await Assert.That(maxBytes).IsEqualTo((int)((2L * int.MaxValue) / 3L));

        // 2. live.maxFilterLength exceeded on "any" fails closed before creating any handle.
        using (FakePcapNative filterLimitNative = new())
        {
            filterLimitNative.Devices.Add(new NativePcapDevice("eth0", "NIC", InterfaceDiscovery.PcapIfUp, []));
            LiveSourceOptions filterOpts = new()
            {
                CaptureFilter = new string('a', 100),
                MaxFilterLength = LimitValue.Of(64),
            };
            bool filterOk = LiveSource.TryOpenCore(
                "any",
                filterLimitNative,
                EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? filterSrc,
                out LiveCaptureError? filterErr,
                filterOpts);
            await Assert.That(filterOk).IsFalse();
            await Assert.That(filterSrc).IsNull();
            await Assert.That(filterErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.LimitExceeded);
            await Assert.That(filterLimitNative.CloseCount).IsEqualTo(0);
        }

        // 3. Create failure warning + SupportsNonBlock = false fallback + explicit UiName + Strict mode stopping on
        // first slot fault.
        using (FakePcapNative strictNative = new() { SupportsNonBlock = false })
        {
            strictNative.Devices.Add(new NativePcapDevice("bad0", "Broken", InterfaceDiscovery.PcapIfUp, []));
            strictNative.Devices.Add(new NativePcapDevice("eth0", "NIC 0", InterfaceDiscovery.PcapIfUp, []));
            strictNative.Devices.Add(new NativePcapDevice("eth1", "NIC 1", InterfaceDiscovery.PcapIfUp, []));
            strictNative.ConfigureDevice("bad0").CreateError = "create\u001bfailed";
            strictNative.ConfigureDevice("eth0").Steps.Enqueue(new FakePacketStep(-1, ErrorMessage: "slot0 failed"));
            byte[] payload = _EthernetUdpPacket(53);
            strictNative.ConfigureDevice("eth1").Steps.Enqueue(
                new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 0, (uint)payload.Length), payload));

            LiveSourceOptions strictOpts = new()
            {
                UiName = "All Local Adapters",
                ErrorTolerance = ErrorToleranceMode.Strict,
            };
            bool opened = LiveSource.TryOpenCore(
                "any",
                strictNative,
                EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? strictSrc,
                out _,
                strictOpts);
            await Assert.That(opened).IsTrue();
            using (LiveSource live = strictSrc!)
            {
                await Assert.That(live.UiName).IsEqualTo("All Local Adapters");
                await Assert.That(live.Description).IsNull();
                await Assert.That(live.StartupWarnings.Count).IsEqualTo(1);
                await Assert.That(live.StartupWarnings[0]).DoesNotContain("\u001b");

                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                Frame? frame = live.NextFrame();
                await Assert.That(frame).IsNull();
                await Assert.That(live.ErrorCount).IsEqualTo(1);
            }
        }

        // 4. Multi-handle idle sweep wakes promptly on CancellationToken and closes all handles without overlapping
        // active calls.
        using (FakePcapNative idleNative = new())
        {
            idleNative.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            idleNative.Devices.Add(new NativePcapDevice("eth1", null, InterfaceDiscovery.PcapIfUp, []));
            idleNative.ConfigureDevice("eth0").TimeoutWhenEmpty = true;
            idleNative.ConfigureDevice("eth1").TimeoutWhenEmpty = true;

            bool opened = LiveSource.TryOpenCore("any", idleNative, EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? idleSrc, out _);
            await Assert.That(opened).IsTrue();
            using (LiveSource live = idleSrc!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(5));
                await Assert.That(() => live.NextFrame(cts.Token)).Throws<OperationCanceledException>();
                live.Stop();
                await Assert.That(live.NextFrame()).IsNull();
            }

            await Assert.That(idleNative.CloseOverlappedActiveCall).IsFalse();
            await Assert.That(idleNative.CloseCount).IsEqualTo(2);
        }
    }

    /// <summary>Verifies single surviving <c>any</c> handle stays blocking, BPF failure precedence ignores unactivated
    /// handles, idle multi-handle stats stay amortized, and <see cref="LiveSource.Stop"/> wakes idle sweeps.</summary>
    [Test]
    public async Task SingleSurvivingAnyHandleStaysBlockingAndMultiHandleIdleStatsStayAmortized()
    {
        // 1. 2 candidates where 1 fails activation -> single surviving handle must NOT be put into non-blocking mode.
        using (FakePcapNative singleSurvivor = new())
        {
            singleSurvivor.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            singleSurvivor.Devices.Add(new NativePcapDevice("eth1", null, InterfaceDiscovery.PcapIfUp, []));
            singleSurvivor.ConfigureDevice("eth1").ActivateResult = -1;
            singleSurvivor.ConfigureDevice("eth0").Steps.Enqueue(new FakePacketStep(-2));

            bool ok = LiveSource.TryOpenCore(
                "any",
                singleSurvivor,
                EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? src,
                out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                await Assert.That(singleSurvivor.ConfigureDevice("eth0").RecordedNonBlock).IsFalse();
                await Assert.That(live.StartupWarnings is List<string>).IsFalse();
            }
        }

        // 2. 1 Create-failing + 1 activated BPF-failing candidate -> InvalidFilter wins over ActivationFailed.
        using (FakePcapNative mixedBpf = new())
        {
            mixedBpf.Devices.Add(new NativePcapDevice("bad0", null, InterfaceDiscovery.PcapIfUp, []));
            mixedBpf.Devices.Add(new NativePcapDevice("eth0", null, InterfaceDiscovery.PcapIfUp, []));
            mixedBpf.ConfigureDevice("bad0").CreateError = "device gone";
            mixedBpf.ConfigureDevice("eth0").FilterError = "syntax error";

            bool ok = LiveSource.TryOpenCore(
                "any",
                mixedBpf,
                EmptyOsNetworkInterfaceProvider.Instance,
                out _,
                out LiveCaptureError? err,
                new LiveSourceOptions { CaptureFilter = "bad filter" });
            await Assert.That(ok).IsFalse();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InvalidFilter);
        }

        // 3. 15 idle + 1 active adapter delivering 100 frames does NOT call pcap_stats on every idle slot.
        using (FakePcapNative multi = new())
        {
            byte[] payload = _EthernetUdpPacket(53);
            byte[] hdr = FakePcapNative.LinuxHeader(1_700_000_000, 0, (uint)payload.Length);
            for (int i = 0; i < 15; i++)
            {
                string name = Invariant($"idle{i}");
                multi.Devices.Add(new NativePcapDevice(name, null, InterfaceDiscovery.PcapIfUp, []));
                multi.ConfigureDevice(name).TimeoutWhenEmpty = true;
            }

            multi.Devices.Add(new NativePcapDevice("active0", null, InterfaceDiscovery.PcapIfUp, []));
            FakeDeviceBehavior active = multi.ConfigureDevice("active0");
            for (int f = 0; f < 100; f++)
            {
                active.Steps.Enqueue(new FakePacketStep(1, hdr, payload));
            }

            bool ok = LiveSource.TryOpenCore(
                "any",
                multi,
                EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? src,
                out _,
                new LiveSourceOptions { MaxFrames = 100 });
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                int read = 0;
                while (live.NextFrame() is not null)
                {
                    read++;
                }

                await Assert.That(read).IsEqualTo(100);
                // Start() polls 16 slots + end-of-bound polls 16 slots = 32; old code fired > 1,500 calls.
                await Assert.That(multi.GetStatsCallCount).IsLessThanOrEqualTo(48);
            }
        }
    }

    #endregion
}
