// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Compiled, executable tests paired via <c>Sync:</c> comments with every C# quickstart and guide snippet in
/// <c>NetworkInspector.Sources.Live/README.md</c> and <c>docs/guides/live-capture.md</c>. Runs 100% in-memory against
/// deterministic <see cref="FakePcapNative"/> doubles so zero host capture interfaces or packets are ever accessed.
/// </summary>
public sealed class LiveReadmeAndGuideSnippetTests
{
    #region Helpers

    /// <summary>Deterministic empty OS adapter provider.</summary>
    private sealed class EmptyOsProvider : IOsNetworkInterfaceProvider
    {
        /// <inheritdoc/>
        public IReadOnlyList<OsAdapterSnapshot> GetAdapters() => [];
    }

    /// <summary>Minimal <see cref="ISessionListener"/> counting delivered packets for the Session snippet.</summary>
    private sealed class CountingListener(ManualResetEventSlim done) : ISessionListener
    {
        private int _Count;

        /// <summary>Number of packets received so far.</summary>
        public int Count => Volatile.Read(ref _Count);

        /// <inheritdoc/>
        public string UiName => "Live Snippet Counter";

        /// <inheritdoc/>
        public void OnNewPackets(ISessionReader session, int fromIndex, int toIndexExclusive) =>
            Interlocked.Add(ref _Count, toIndexExclusive - fromIndex);

        /// <inheritdoc/>
        public void OnAllSourcesCompleted(ISessionReader session) => done.Set();

        /// <inheritdoc/>
        public void OnStackChanged(ISessionReader session) => Volatile.Write(ref _Count, 0);
    }

    /// <summary>Builds a 24-byte Linux LP64 packet header.</summary>
    private static byte[] _LinuxHeader(long sec, long usec, uint length)
    {
        byte[] hdr = new byte[24];
        BinaryPrimitives.WriteInt64LittleEndian(hdr.AsSpan(0, 8), sec);
        BinaryPrimitives.WriteInt64LittleEndian(hdr.AsSpan(8, 8), usec);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(16, 4), length);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr.AsSpan(20, 4), length);
        return hdr;
    }

    /// <summary>Builds a valid synthetic Ethernet/IPv4/UDP packet (RFC 5737 addresses).</summary>
    private static byte[] _SyntheticPacket()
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
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(36, 2), 5000);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(38, 2), 12);
        return frame;
    }

    /// <summary>Creates a deterministic fake native backend seeded with <c>eth0</c> and <paramref name="packetCount"/>
    /// packets.</summary>
    private static FakePcapNative _CreateSeededNative(int packetCount)
    {
        FakePcapNative native = new()
        {
            HeaderLayout = PcapHeaderLayout.LinuxLp64,
            DataLinkValue = 1,
            SupportsNanoPrecision = false,
        };
        native.Devices.Add(new NativePcapDevice(
            "eth0",
            "Virtual Ethernet",
            InterfaceDiscovery.PcapIfUp,
            [new NativePcapAddress("192.0.2.10", [0x00, 0x11, 0x22, 0x33, 0x44, 0x55])]));

        byte[] payload = _SyntheticPacket();
        for (int i = 0; i < packetCount; i++)
        {
            native.EnqueueStep(new FakePacketStep(1, _LinuxHeader(1_700_000_000 + i, 1000, (uint)payload.Length),
                payload));
        }

        native.EnqueueStep(new FakePacketStep(-2));
        return native;
    }

    #endregion

    #region README & Guide C# snippet tests

    // Sync: NetworkInspector.Sources.Live/README.md § Quick Start #1
    [Test, Property("Card", "TEST-LIVE-DOCS")]
    public async Task CheckAvailabilityAndListInterfacesSnippet()
    {
        using FakePcapNative native = _CreateSeededNative(0);
        EmptyOsProvider os = new();

        bool available = LiveSource.IsAvailableCore(native, out string? unavailableReason);
        await Assert.That(available).IsTrue();
        await Assert.That(unavailableReason).IsNull();

        bool listed = LiveSource.TryListInterfacesCore(native, os, out IReadOnlyList<LiveInterfaceInfo>? interfaces,
            out LiveCaptureError? error);
        await Assert.That(listed).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(interfaces!.Count).IsEqualTo(1);
        await Assert.That(interfaces[0].Selector).IsEqualTo("eth0");
        await Assert.That(interfaces[0].IsUp).IsTrue();
    }

    // Sync: NetworkInspector.Sources.Live/README.md § Quick Start #2
    [Test, Property("Card", "TEST-LIVE-DOCS")]
    public async Task CaptureRawFramesWithOptionsAndDropCountersSnippet()
    {
        using FakePcapNative native = _CreateSeededNative(3);
        EmptyOsProvider os = new();

        LiveSourceOptions options = new()
        {
            CaptureFilter = "udp and port 5000",
            MaxDuration = TimeSpan.FromSeconds(5),
        };
        bool opened = LiveSource.TryOpenCore("eth0", native, os, out LiveSource? source, out LiveCaptureError? error,
            options);
        await Assert.That(opened).IsTrue();
        await Assert.That(error).IsNull();

        using (LiveSource live = source!)
        {
            FrameInterfaceRegistry registry = new();
            live.Start(registry.RegisterSource(live), registry);

            int seen = 0;
            while (live.NextFrame() is { } frame)
            {
                await Assert.That(frame.Length).IsEqualTo(46);
                seen++;
            }

            await Assert.That(seen).IsEqualTo(3);
            await Assert.That(live.ReadFrameCount).IsEqualTo(3);
            await Assert.That(live.KernelDroppedFrameCount).IsEqualTo(0L);
            await Assert.That(live.InterfaceDroppedFrameCount).IsEqualTo(0L);
        }
    }

    // Sync: NetworkInspector.Sources.Live/README.md § Quick Start #3
    [Test, Property("Card", "TEST-LIVE-DOCS")]
    public async Task CaptureAndParseWithStackSnippet()
    {
        using FakePcapNative native = _CreateSeededNative(3);
        EmptyOsProvider os = new();

        FrameInterfaceRegistry registry = new();
        StackBuilder builder = new(new SettingsManager(), registry);
        builder.RegisterStandardProtocols();
        using Stack stack = builder.Build();

        bool opened = LiveSource.TryOpenCore("eth0", native, os, out LiveSource? source, out LiveCaptureError? error,
            new LiveSourceOptions { MaxFrames = 100 });
        await Assert.That(opened).IsTrue();
        await Assert.That(error).IsNull();

        using (LiveSource live = source!)
        {
            live.Start(registry.RegisterSource(live), registry);
            ParseOptions parseOptions = new();
            int nextId = 0;

            while (live.NextFrame() is { } frame)
            {
                if (Packet.TryParse(new PacketId(nextId), stack, frame, in parseOptions, out Packet? packet, out _)
                    && packet is not null)
                {
                    await Assert.That(packet.ErrorCount).IsEqualTo(0);
                    nextId++;
                }
            }

            await Assert.That(nextId).IsEqualTo(3);
        }
    }

    // Sync: NetworkInspector.Sources.Live/README.md § Quick Start #4 & docs/guides/live-capture.md § Step 6
    [Test, Property("Card", "TEST-LIVE-DOCS")]
    public async Task CaptureInSessionWithCachedFrameSourceSnippet()
    {
        using FakePcapNative native = _CreateSeededNative(3);
        EmptyOsProvider os = new();

        FrameInterfaceRegistry registry = new();
        StackBuilder builder = new(new SettingsManager(), registry);
        builder.RegisterStandardProtocols();
        using Stack stack = builder.Build();
        using Session session = new(stack);

        bool opened = LiveSource.TryOpenCore("eth0", native, os, out LiveSource? liveSource, out LiveCaptureError? error);
        await Assert.That(opened).IsTrue();
        await Assert.That(error).IsNull();

        DirectoryInfo spillDir = TestRunTemp.CreateFolder("live-snippet-spill-");
        try
        {
            CachedFrameSource cached = new(liveSource!, new CachedFrameSourceOptions
            {
                EnableDiskSpill = true,
                SpillDirectory = spillDir.FullName,
            });

            using ManualResetEventSlim done = new(false);
            CountingListener listener = new(done);
            bool added = session.TryAddFrameSource(cached, out _, out SessionFailure? failure);
            if (!added)
            {
                cached.Dispose();
            }

            await Assert.That(added).IsTrue().Because(failure?.Message ?? string.Empty);
            await Assert.That(session.TryAddListener(listener, out _, out _)).IsTrue();
            await Assert.That(session.TryStart(out _)).IsTrue();

            session.WaitForCompletion();
            await Assert.That(done.Wait(TimeSpan.FromSeconds(5))).IsTrue();
            session.Shutdown();
            await Assert.That(listener.Count).IsEqualTo(3);
        }
        finally
        {
            if (Directory.Exists(spillDir.FullName))
            {
                Directory.Delete(spillDir.FullName, recursive: true);
            }
        }
    }

    // Sync: docs/guides/live-capture.md § Step 6 (PcapngExporter pipeline)
    [Test, Property("Card", "TEST-LIVE-DOCS")]
    public async Task ExportLiveFramesToPcapngSnippet()
    {
        using FakePcapNative native = _CreateSeededNative(3);
        EmptyOsProvider os = new();

        bool opened = LiveSource.TryOpenCore("eth0", native, os, out LiveSource? liveSource, out LiveCaptureError? error);
        await Assert.That(opened).IsTrue();
        await Assert.That(error).IsNull();

        using MemoryStream output = new();
        using (LiveSource live = liveSource!)
        {
            FrameInterfaceRegistry registry = new();
            live.Start(registry.RegisterSource(live), registry);

            using PcapngExporter exporter = PcapngExporter.CreateBuilder().ToStream(output).Build();
            while (live.NextFrame() is { } frame)
            {
                exporter.OnFrame(frame);
            }

            exporter.OnFinish();
        }

        await Assert.That(output.Length).IsGreaterThan(0L);
    }

    // Sync: NetworkInspector.Sources.Live/README.md § Quick Start (any) & docs/guides/live-capture.md § Step 2 (any)
    [Test, Property("Card", "TEST-CLI-LIVE-DOCS")]
    public async Task CaptureAcrossAnyInterfacesSnippet()
    {
        using FakePcapNative native = new()
        {
            HeaderLayout = PcapHeaderLayout.LinuxLp64,
            SupportsNanoPrecision = true,
        };
        native.Devices.Add(new NativePcapDevice("eth0", "Virtual Ethernet", InterfaceDiscovery.PcapIfUp, []));
        native.Devices.Add(new NativePcapDevice("lo0", "Loopback", InterfaceDiscovery.PcapIfLoopback, []));

        byte[] payload = _SyntheticPacket();
        FakeDeviceBehavior eth0 = native.ConfigureDevice("eth0");
        eth0.DataLinkValue = 1;
        eth0.Steps.Enqueue(new FakePacketStep(1, _LinuxHeader(1_700_000_000, 100, (uint)payload.Length), payload));
        eth0.Steps.Enqueue(new FakePacketStep(-2));

        FakeDeviceBehavior lo0 = native.ConfigureDevice("lo0");
        lo0.DataLinkValue = 1;
        lo0.Steps.Enqueue(new FakePacketStep(1, _LinuxHeader(1_700_000_001, 200, (uint)payload.Length), payload));
        lo0.Steps.Enqueue(new FakePacketStep(-2));

        EmptyOsProvider os = new();
        bool opened = LiveSource.TryOpenCore("any", native, os, out LiveSource? source, out LiveCaptureError? error,
            new LiveSourceOptions { MaxFrames = 2 });
        await Assert.That(opened).IsTrue();
        await Assert.That(error).IsNull();

        using (LiveSource live = source!)
        {
            FrameInterfaceRegistry registry = new();
            live.Start(registry.RegisterSource(live), registry);

            int seen = 0;
            while (live.NextFrame() is { } frame)
            {
                await Assert.That(frame.Length).IsEqualTo(46);
                seen++;
            }

            await Assert.That(seen).IsEqualTo(2);
        }
    }

    #endregion
}
