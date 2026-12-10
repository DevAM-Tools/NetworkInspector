// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Unit and integration tests for <see cref="LiveSource"/> availability reporting, DLT mapping, packet capture,
/// protocol dissection, PCAPNG round-trip, BPF filter lifecycle, error tolerance, and runtime snap/filter limits.
/// </summary>
public sealed class LiveSourceCaptureTests
{
    #region Helpers

    /// <summary>Builds a valid synthetic Ethernet/IPv4/UDP packet (RFC 5737 TEST-NET addresses) for dissection
    /// tests.</summary>
    private static byte[] _SyntheticEthernetIpv4UdpPacket()
    {
        byte[] frame = new byte[14 + 20 + 8 + 4];

        // Ethernet header: dst, src, EtherType 0x0800 (IPv4).
        frame[0] = 0x02;
        frame[5] = 0x01;
        frame[6] = 0x02;
        frame[11] = 0x02;
        frame[12] = 0x08;
        frame[13] = 0x00;

        // IPv4 header (20 bytes): version 4, IHL 5, total length 32, protocol 17 (UDP), 192.0.2.1 -> 192.0.2.2.
        int ip = 14;
        frame[ip + 0] = 0x45;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(ip + 2, 2), 32);
        frame[ip + 8] = 64;
        frame[ip + 9] = 17;
        frame[ip + 12] = 192;
        frame[ip + 13] = 0;
        frame[ip + 14] = 2;
        frame[ip + 15] = 1;
        frame[ip + 16] = 192;
        frame[ip + 17] = 0;
        frame[ip + 18] = 2;
        frame[ip + 19] = 2;

        // UDP header (8 bytes): src port 12345, dst port 5000, length 12, checksum 0.
        int udp = 34;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(udp + 0, 2), 12345);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(udp + 2, 2), 5000);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(udp + 4, 2), 12);

        // 4-byte synthetic payload.
        frame[42] = 0xDE;
        frame[43] = 0xAD;
        frame[44] = 0xBE;
        frame[45] = 0xEF;

        return frame;
    }

    #endregion

    #region Availability and permissions

    [Test, Property("Card", "TEST-LIVE-AVAILABILITY")]
    public async Task UnavailableRuntimeFindAllDevsFailureAndPermissionDeniedReturnStructuredErrors()
    {
        EmptyOsNetworkInterfaceProvider os = EmptyOsNetworkInterfaceProvider.Instance;

        // 1. Native library absent.
        using FakePcapNative missing = new()
        {
            IsAvailable = false,
            UnavailableReason = "Npcap (wpcap.dll) was not found. Install Npcap.",
        };

        bool avail = LiveSource.IsAvailableCore(missing, out string? reason);
        await Assert.That(avail).IsFalse();
        await Assert.That(reason).Contains("Npcap");

        bool listOk = LiveSource.TryListInterfacesCore(missing, os, out IReadOnlyList<LiveInterfaceInfo>? list,
            out LiveCaptureError? listErr);
        await Assert.That(listOk).IsFalse();
        await Assert.That(list).IsNull();
        await Assert.That(listErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.DriverNotInstalled);

        bool openOk = LiveSource.TryOpenCore("eth0", missing, os, out LiveSource? src, out LiveCaptureError? openErr);
        await Assert.That(openOk).IsFalse();
        await Assert.That(src).IsNull();
        await Assert.That(openErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.DriverNotInstalled);

        // 2. findalldevs fails with permission error.
        using FakePcapNative listDenied = new()
        {
            FindAllDevsError = "You don't have permission to capture on that device (/dev/bpf0)",
        };

        bool deniedListOk = LiveSource.TryListInterfacesCore(listDenied, os, out _,
            out LiveCaptureError? deniedListErr);
        await Assert.That(deniedListOk).IsFalse();
        await Assert.That(deniedListErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.PermissionDenied);
        await Assert.That(deniedListErr.Value.Message).Contains("Permission denied");

        // 3. activate returns PCAP_ERROR_PERM_DENIED (-8) and PCAP_ERROR_PROMISC_PERM_DENIED (-11).
        foreach (int status in new[] { -8, -11 })
        {
            using FakePcapNative permNative = new()
            {
                ActivateResult = status,
                ActivateError = "operation not permitted",
            };

            bool permOk = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), permNative, out LiveSource? permSrc,
                out LiveCaptureError? permErr);
            await Assert.That(permOk).IsFalse();
            await Assert.That(permSrc).IsNull();
            await Assert.That(permErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.PermissionDenied);
            await Assert.That(permNative.CloseCount).IsEqualTo(1);

            bool hasOsHint = permErr.Value.Message.Contains("Npcap", StringComparison.OrdinalIgnoreCase)
                || permErr.Value.Message.Contains("cap_net_raw", StringComparison.OrdinalIgnoreCase)
                || permErr.Value.Message.Contains("/dev/bpf", StringComparison.OrdinalIgnoreCase);
            await Assert.That(hasOsHint).IsTrue();
        }
    }

    #endregion

    #region Capture, DLT mapping, dissection, and PCAPNG round-trip

    [Test, Property("Card", "TEST-LIVE-CAPTURE")]
    public async Task CaptureTranslatesDltsHandlesControlCharFallbackParsesPacketsAndRoundTripsPcapng()
    {
        // Verify DLT_EN10MB, BSD/Linux DLT_RAW (12 & 14 -> LinkType.Raw), DLT_LINUX_SLL2 (276), DLT_CAN_SOCKETCAN
        // (227), and custom DLT 200.
        (int RawDlt, LinkType Expected)[] dltCases =
        [
            (1, LinkType.Ethernet),
            (12, LinkType.Raw),
            (14, LinkType.Raw),
            (276, LinkType.LinuxSll2),
            (227, LinkType.CanSocketcan),
            (200, (LinkType)200),
        ];

        foreach ((int rawDlt, LinkType expected) in dltCases)
        {
            using FakePcapNative dltNative = new() { DataLinkValue = rawDlt };
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), dltNative, out LiveSource? dltSource,
                out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = dltSource!)
            {
                await Assert.That(live.LinkType).IsEqualTo(expected);
            }
        }

        // Control-character adapter name falls back cleanly to "Interface 0".
        using (FakePcapNative ctrlNative = new() { DataLinkValue = 1 })
        {
            LiveInterfaceInfo controlNic = new("\u0007", "\u0007", "\u0007", null, null, [], false, true);
            bool ok = LiveSource.TryOpenCore(controlNic, ctrlNative, out LiveSource? ctrlSource, out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = ctrlSource!)
            {
                await Assert.That(live.UiName).IsEqualTo("Interface 0");
                await Assert.That(live.EstimatedFrameCount).IsNull();

                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                await Assert.That(reg.Count).IsEqualTo(1);
                await Assert.That(reg.All[0].UiName).IsEqualTo("Interface 0");
            }
        }

        // Capture 3 synthetic Ethernet/IPv4/UDP frames, dissect with Stack, and round-trip through PcapngExporter ->
        // PcapngSource.
        byte[] packetBytes = _SyntheticEthernetIpv4UdpPacket();
        using FakePcapNative native = new()
        {
            HeaderLayout = PcapHeaderLayout.LinuxLp64,
            DataLinkValue = 1,
            SupportsNanoPrecision = false,
        };
        for (int i = 0; i < 3; i++)
        {
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000 + i, 500_000,
                (uint)packetBytes.Length), packetBytes));
        }

        LiveSourceOptions opts = new()
        {
            MaxFrames = 3,
            CaptureFilter = "udp and port 53",
        };
        LiveInterfaceInfo nic = FakePcapNative.SampleInterface("eth0", "Test Ethernet NIC", 10_000_000_000UL);
        bool opened = LiveSource.TryOpenCore(nic, native, out LiveSource? source, out LiveCaptureError? err, opts);
        await Assert.That(opened).IsTrue();
        await Assert.That(err).IsNull();

        using MemoryStream pcapngStream = new();
        using (LiveSource live = source!)
        {
            await Assert.That(live.EstimatedFrameCount).IsEqualTo(3);

            FrameInterfaceRegistry registry = new();
            StackBuilder builder = new(new SettingsManager(), registry);
            builder.RegisterStandardProtocols();
            using Stack stack = builder.Build();

            FrameSourceId sourceId = registry.RegisterSource(live);
            live.Start(sourceId, registry);

            FrameInterfaceInfo registered = registry.All[0];
            await Assert.That(registered.Properties.ContainsKey(PcapInterfacePropertyKeys.SnapLength)).IsTrue();
            await Assert.That(registered.Properties.ContainsKey(PcapInterfacePropertyKeys.RawLinkType)).IsTrue();
            await Assert.That(registered.Properties.ContainsKey(PcapInterfacePropertyKeys.Os)).IsTrue();
            await Assert.That(registered.Properties[PcapInterfacePropertyKeys.Filter]).IsEqualTo("udp and port 53");

            using PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(pcapngStream).Build();
            ParseOptions parseOptions = new();

            int count = 0;
            while (live.NextFrame() is { } frame)
            {
                await Assert.That(frame.Id.Value).IsEqualTo(count);
                await Assert.That(frame.Length).IsEqualTo(packetBytes.Length);
                await Assert.That(frame.Timestamp).IsEqualTo(new Timestamp(((1_700_000_000L + count) * 1_000_000_000L)
                    + 500_000_000L));

                bool parsed = Packet.TryParse(new PacketId(count), stack, frame, in parseOptions, out Packet? packet,
                    out _);
                await Assert.That(parsed).IsTrue();
                await Assert.That(packet).IsNotNull();
                await Assert.That(packet!.ErrorCount).IsEqualTo(0);
                await Assert.That(packet.Info).Contains("5000");

                exporter.OnFrame(frame);
                count++;
            }

            exporter.OnFinish();
            await Assert.That(count).IsEqualTo(3);
        }

        // Round-trip verification via PcapngSource.
        using PcapngSource roundTrip = PcapngSource.FromData(pcapngStream.ToArray(), "roundtrip.pcapng");
        FrameInterfaceRegistry rtRegistry = new();
        roundTrip.Start(rtRegistry.RegisterSource(roundTrip), rtRegistry);

        int rtFrames = 0;
        while (roundTrip.NextFrame() is { } frame)
        {
            await Assert.That(frame.Length).IsEqualTo(packetBytes.Length);
            rtFrames++;
        }

        await Assert.That(rtFrames).IsEqualTo(3);
        FrameInterfaceInfo rtInterface = rtRegistry.All[0];
        await Assert.That(rtInterface.UiName).IsEqualTo("eth0");
        await Assert.That(rtInterface.Properties[PcapInterfacePropertyKeys.Filter]).IsEqualTo("udp and port 53");
    }

    /// <summary>Verifies <see cref="LiveSourceOptions.UiName"/> sanitizes and overrides both source and registered
    /// interface names.</summary>
    [Test]
    public async Task UiNameOptionOverridesSourceAndRegisteredInterfaceUiNameWithSanitization()
    {
        using FakePcapNative native = new();
        LiveSourceOptions options = new() { UiName = "WAN\tUplink" };

        bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface("eth0"), native, out LiveSource? source, out _,
            options);
        await Assert.That(opened).IsTrue();

        using (LiveSource live = source!)
        {
            FrameInterfaceRegistry registry = new();
            live.Start(registry.RegisterSource(live), registry);

            await Assert.That(live.UiName).IsEqualTo("WAN Uplink");
            await Assert.That(registry.Count).IsEqualTo(1);
            await Assert.That(registry.All[0].UiName).IsEqualTo("WAN Uplink");
        }
    }

    /// <summary>Verifies <see cref="LimitValue.Off"/> passes <see cref="int.MaxValue"/> for kernel buffer size and 16
    /// MiB for snaplen, and reports the effective 16 MiB snaplen rather than <c>off</c> on wire cut.</summary>
    [Test]
    public async Task TryOpenWithOffLimitsPassesMaxIntKernelBufferAndDefaultKernelSnapLen()
    {
        using FakePcapNative native = new();
        native.EnqueuePacket(1_700_000_000, 0, new byte[64], overrideCapLen: 64, overrideOrigLen: 20_000_000);
        LiveSourceOptions options = new()
        {
            KernelBufferSize = LimitValue.Off,
            SnapLength = LimitValue.Off,
            MaxFrames = 1,
        };

        bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? source,
            out LiveCaptureError? error, options);
        await Assert.That(opened).IsTrue();
        await Assert.That(error).IsNull();

        using (source)
        {
            await Assert.That(native.LastBufferSize).IsEqualTo(int.MaxValue);
            await Assert.That(native.LastSnapLen).IsEqualTo(16 * 1024 * 1024);

            List<FrameReadErrorEventArgs> events = [];
            source!.FrameSkipped += (_, e) => events.Add(e);
            FrameInterfaceRegistry reg = new();
            source.Start(reg.RegisterSource(source), reg);
            Frame? frame = source.NextFrame();
            await Assert.That(frame).IsNotNull();
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].Message).Contains("16 MiB");
            await Assert.That(events[0].Message).DoesNotContain("Limit: off");
        }
    }

    /// <summary>Verifies lazy slab allocation, <c>pcap_get_tstamp_precision</c> fallback, embedded NUL rejection,
    /// control/bidi sanitization, IPv6 scope normalization, and cancel <see cref="LiveSource.IsRunning"/>
    /// state.</summary>
    [Test]
    public async Task HardeningChecksLazySlabTimestampPrecisionEmbeddedNulSanitizationIpv6ScopeAndCancelState()
    {
        // 1. Opening + silent capture allocates zero 64 KiB frame slabs.
        using (FakePcapNative silent = new())
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), silent, out LiveSource? src, out _);
            await Assert.That(opened).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                await Assert.That(live.NextFrame()).IsNull();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(allocated).IsLessThan(32_768L);
        }

        // 2. ActiveNanoPrecisionOverride = false (driver microsecond fallback) decodes tv_usec as microseconds.
        using (FakePcapNative microFallback = new()
        {
            SupportsNanoPrecision = true,
            ActiveNanoPrecisionOverride = false,
        })
        {
            microFallback.EnqueuePacket(1_700_000_000, 123_456, new byte[64]);
            bool opened = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                microFallback,
                out LiveSource? src,
                out _,
                new LiveSourceOptions { MaxFrames = 1 });
            await Assert.That(opened).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                Frame? frame = live.NextFrame();
                await Assert.That(frame).IsNotNull();
                await Assert.That(frame!.Value.Timestamp.AsNanos)
                    .IsEqualTo((1_700_000_000L * 1_000_000_000L) + 123_456_000L);
            }
        }

        // 3. Embedded NUL in CaptureFilter and selector/DeviceName is refused.
        using (FakePcapNative nulNative = new())
        {
            bool badFilter = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                nulNative,
                out _,
                out LiveCaptureError? filterErr,
                new LiveSourceOptions { CaptureFilter = "tcp\0and port 80" });
            await Assert.That(badFilter).IsFalse();
            await Assert.That(filterErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InvalidFilter);

            bool badSelector = LiveSource.TryOpenCore(
                "eth0\0evil",
                nulNative,
                EmptyOsNetworkInterfaceProvider.Instance,
                out _,
                out LiveCaptureError? selErr);
            await Assert.That(badSelector).IsFalse();
            await Assert.That(selErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InvalidOption);
        }

        // 4. Control-only device names and bidi characters never leak raw controls; IPv6 %scopeId deduplicates.
        string badDevice = "\u0007\u202E\r\n";
        await Assert.That(InterfaceSanitizer.BuildSelector(badDevice)).IsEqualTo(InterfaceSanitizer.InvalidFallback);
        await Assert.That(InterfaceSanitizer.SanitizeText("eth\u202E0\u2028")).IsEqualTo("eth 0");

        using (FakePcapNative scopeNative = new())
        {
            scopeNative.Devices.Add(new NativePcapDevice(
                "eth0",
                "NIC\u202Edesc",
                InterfaceDiscovery.PcapIfUp,
                [new NativePcapAddress("fe80::1", null), new NativePcapAddress("fe80::1%12", null)]));
            bool listed = LiveSource.TryListInterfacesCore(
                scopeNative,
                EmptyOsNetworkInterfaceProvider.Instance,
                out IReadOnlyList<LiveInterfaceInfo>? list,
                out _);
            await Assert.That(listed).IsTrue();
            await Assert.That(list!.Count).IsEqualTo(1);
            await Assert.That(list[0].Addresses.Count).IsEqualTo(1);
            await Assert.That(list[0].Addresses[0]).IsEqualTo("fe80::1");
            await Assert.That(list[0].Addresses is List<string>).IsFalse();
            await Assert.That(list[0].Description).DoesNotContain("\u202E");
        }

        // 5. Cancellation transitions IsRunning to false.
        using (FakePcapNative cancelNative = new() { TimeoutWhenEmpty = true })
        {
            bool opened = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                cancelNative,
                out LiveSource? src,
                out _);
            await Assert.That(opened).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                using CancellationTokenSource cts = new();
                cts.Cancel();
                await Assert.That(() => live.NextFrame(cts.Token)).Throws<OperationCanceledException>();
                await Assert.That(live.IsRunning).IsFalse();
            }
        }
    }

    #endregion

    #region BPF filter and limits

    [Test, Property("Card", "TEST-LIVE-FILTER")]
    public async Task FilterSkipsCompileWhenNullAppliesValidFilterAndCleansUpHandleOnInvalidSyntax()
    {
        // Null filter: TryApplyFilter is never called.
        using (FakePcapNative native = new())
        {
            bool ok = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                native,
                out LiveSource? src,
                out _,
                new LiveSourceOptions { CaptureFilter = null });
            await Assert.That(ok).IsTrue();
            await Assert.That(native.LastAppliedFilter).IsNull();
            src!.Dispose();
        }

        // Valid filter: compiles, sets filter, and exposes if.filter metadata.
        using (FakePcapNative native = new())
        {
            LiveSourceOptions opts = new() { CaptureFilter = "udp and port 53" };
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _,
                opts);
            await Assert.That(ok).IsTrue();
            await Assert.That(native.LastAppliedFilter).IsEqualTo("udp and port 53");
            src!.Dispose();
        }

        // Invalid filter: returns InvalidFilter containing compiler diagnostic and closes handle immediately.
        using (FakePcapNative native = new() { FilterError = "syntax error in filter expression" })
        {
            LiveSourceOptions opts = new() { CaptureFilter = "not a bpf syntax" };
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src,
                out LiveCaptureError? err, opts);
            await Assert.That(ok).IsFalse();
            await Assert.That(src).IsNull();
            await Assert.That(err!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InvalidFilter);
            await Assert.That(err.Value.Message).Contains("syntax error");
            await Assert.That(native.CloseCount).IsEqualTo(1);
        }
    }

    [Test, Property("Card", "TEST-LIVE-LIMITS")]
    public async Task RuntimeMaxFilterLengthAndSnapLengthProduceLimitHitMessagesAndSupportOff()
    {
        // MaxFilterLength: 64 bytes succeeds; 65 bytes fails with CoreLimitPolicy.HitMessage; off allows 10 KiB.
        using (FakePcapNative native = new())
        {
            string at64 = new('a', 64);
            bool atOk = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                native,
                out LiveSource? atSrc,
                out _,
                new LiveSourceOptions { CaptureFilter = at64, MaxFilterLength = LimitValue.Of(64) });
            await Assert.That(atOk).IsTrue();
            atSrc!.Dispose();

            string over65 = new('a', 65);
            bool overOk = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                native,
                out LiveSource? overSrc,
                out LiveCaptureError? overErr,
                new LiveSourceOptions { CaptureFilter = over65, MaxFilterLength = LimitValue.Of(64) });
            await Assert.That(overOk).IsFalse();
            await Assert.That(overSrc).IsNull();
            await Assert.That(overErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.LimitExceeded);
            await Assert.That(overErr.Value.Message).Contains("live.maxFilterLength");
            await Assert.That(overErr.Value.Message).Contains("ni settings set");

            string hugeFilter = new('a', 10_000);
            bool offOk = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                native,
                out LiveSource? offSrc,
                out _,
                new LiveSourceOptions { CaptureFilter = hugeFilter, MaxFilterLength = LimitValue.Off });
            await Assert.That(offOk).IsTrue();
            offSrc!.Dispose();
        }

        // SnapLength = Off accepts a 200-byte packet without raising FrameSkipped.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            byte[] payload = new byte[200];
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 1, 200), payload));
            native.EnqueueStep(new FakePacketStep(-2));

            bool ok = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                native,
                out LiveSource? src,
                out _,
                new LiveSourceOptions { SnapLength = LimitValue.Off });
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                Frame? frame = live.NextFrame();
                await Assert.That(frame.HasValue).IsTrue();
                await Assert.That(frame!.Value.Length).IsEqualTo(200);
                await Assert.That(live.SkippedFrameCount).IsEqualTo(0);
            }
        }
    }

    #endregion

    #region Error tolerance

    [Test, Property("Card", "TEST-LIVE-TOLERANCE")]
    public async Task OversizedPacketAndDisconnectFollowTolerantAndStrictModes()
    {
        byte[] okPayload = new byte[64];
        byte[] oversizedPayload = new byte[128];

        // 1. Tolerant mode: returns frame 1, skips oversized frame 2 with live.snapLength HitMessage, returns frame 3,
        //    then reports disconnect (PCAP_ERROR = -1) once and stays null on repeat calls.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 1, 64), okPayload));
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 2, 128),
                oversizedPayload));
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 3, 64), okPayload));
            native.EnqueueStep(new FakePacketStep(-1, ErrorMessage: "adapter disconnected"));

            LiveSourceOptions opts = new()
            {
                SnapLength = LimitValue.Of(64),
                ErrorTolerance = ErrorToleranceMode.Tolerant,
            };
            bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _,
                opts);
            await Assert.That(opened).IsTrue();

            using (LiveSource live = src!)
            {
                List<FrameReadErrorEventArgs> errors = [];
                live.FrameSkipped += (_, e) => errors.Add(e);

                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);

                Frame? f1 = live.NextFrame();
                Frame? f2 = live.NextFrame();
                Frame? f3 = live.NextFrame();
                Frame? f4 = live.NextFrame();

                await Assert.That(f1.HasValue).IsTrue();
                await Assert.That(f2.HasValue).IsTrue();
                await Assert.That(f3.HasValue).IsFalse();
                await Assert.That(f4.HasValue).IsFalse();

                await Assert.That(live.ReadFrameCount).IsEqualTo(2);
                await Assert.That(live.SkippedFrameCount).IsEqualTo(2);
                await Assert.That(live.HasErrors).IsTrue();
                await Assert.That(errors.Count).IsEqualTo(2);
                await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
                await Assert.That(errors[0].Message).Contains("live.snapLength");
                await Assert.That(errors[0].Message).Contains("ni settings set");
                await Assert.That(errors[1].Kind).IsEqualTo(FrameReadErrorKind.Other);
                await Assert.That(errors[1].Message).Contains("adapter disconnected");
            }
        }

        // 2. Strict mode: returns frame 1, raises FrameSkipped once on oversized frame 2, returns null without reading
        // frame 3.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 1, 64), okPayload));
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 2, 128),
                oversizedPayload));
            native.EnqueueStep(new FakePacketStep(1, FakePcapNative.LinuxHeader(1_700_000_000, 3, 64), okPayload));

            LiveSourceOptions opts = new()
            {
                SnapLength = LimitValue.Of(64),
                ErrorTolerance = ErrorToleranceMode.Strict,
            };
            bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _,
                opts);
            await Assert.That(opened).IsTrue();

            using (LiveSource live = src!)
            {
                List<FrameReadErrorEventArgs> errors = [];
                live.FrameSkipped += (_, e) => errors.Add(e);

                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);

                Frame? f1 = live.NextFrame();
                Frame? f2 = live.NextFrame();
                Frame? f3 = live.NextFrame();

                await Assert.That(f1.HasValue).IsTrue();
                await Assert.That(f2.HasValue).IsFalse();
                await Assert.That(f3.HasValue).IsFalse();
                await Assert.That(live.ReadFrameCount).IsEqualTo(1);
                await Assert.That(errors.Count).IsEqualTo(1);
                await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.MalformedHeader);
            }
        }
    }

    /// <summary>
    /// Packets the kernel cut at the snapshot length (<c>len</c> above <c>caplen</c>) are delivered with their prefix,
    /// counted in <see cref="LiveSource.TruncatedFrameCount"/>, and reported once with the <c>live.snapLength</c> hit
    /// sentence,
    /// on the single-handle path and on the multi-handle <c>any</c> path.
    /// </summary>
    /// <param name="multiHandle">Whether the source is opened with two handles (round-robin path).</param>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-LIVE-SNAP-CUT")]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CutPacketsAreDeliveredCountedAndReportedOnce(bool multiHandle)
    {
        byte[] prefix = new byte[64];
        FakePacketStep[] script =
        [
            new(1, FakePcapNative.LinuxHeader(1_700_000_000, 1, 64, origLen: 1500), prefix),
            new(1, FakePcapNative.LinuxHeader(1_700_000_000, 2, 64, origLen: 9000), prefix),
            new(1, FakePcapNative.LinuxHeader(1_700_000_000, 3, 64), prefix),
            new(-2),
        ];
        using FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 };
        LiveSourceOptions options = new() { SnapLength = LimitValue.Of(64), ErrorTolerance = ErrorToleranceMode
            .Strict };
        LiveSource? source;
        bool opened;
        if (multiHandle)
        {
            // Two up adapters: eth0 carries the script, eth1 ends at once, so the round-robin path delivers every
            // frame.
            native.Devices.Add(new NativePcapDevice("eth0", "Ethernet NIC", InterfaceDiscovery.PcapIfUp, []));
            native.Devices.Add(new NativePcapDevice("eth1", "Second NIC", InterfaceDiscovery.PcapIfUp, []));
            FakeDeviceBehavior eth0 = native.ConfigureDevice("eth0");
            foreach (FakePacketStep step in script)
            {
                eth0.Steps.Enqueue(step);
            }

            native.ConfigureDevice("eth1").Steps.Enqueue(new FakePacketStep(-2));
            opened = LiveSource.TryOpenCore("any", native, EmptyOsNetworkInterfaceProvider.Instance, out source, out _,
                options);
        }
        else
        {
            foreach (FakePacketStep step in script)
            {
                native.EnqueueStep(step);
            }

            opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out source, out _, options);
        }

        await Assert.That(opened).IsTrue();

        using LiveSource live = source!;
        List<FrameReadErrorEventArgs> errors = [];
        live.FrameSkipped += (_, e) => errors.Add(e);
        FrameInterfaceRegistry registry = new();
        live.Start(registry.RegisterSource(live), registry);

        List<int> lengths = [];
        while (live.NextFrame() is { } frame)
        {
            lengths.Add(frame.Length);
        }

        await Assert.That(lengths).IsEquivalentTo([64, 64, 64]);
        await Assert.That(live.TruncatedFrameCount).IsEqualTo(2L);
        await Assert.That(live.SkippedFrameCount).IsEqualTo(0);
        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(errors[0].Kind).IsEqualTo(FrameReadErrorKind.Other);
        await Assert.That(errors[0].Message).Contains("live.snapLength");
        await Assert.That(errors[0].Message).Contains("1500");
    }

    #endregion
}
