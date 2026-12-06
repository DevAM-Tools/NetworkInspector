// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions.Tests;

/// <summary>
/// Session wrap of frame sources, RA cache opt-in, and reparse packet access.
/// </summary>
internal sealed class SessionFrameCacheTests
{
    #region Tests

    [Test]
    public async Task RandomAccessSource_WithoutCacheOption_TryGetPacketSucceeds()
    {
        const int frameCount = 3;
        using Stack stack = TestHarness.CreateStack();
        using TestFrameSource source = TestFrameSource.WithUdpFrames(frameCount);

        using Session session = new(stack);
        session.TryAddFrameSource(source, out _, out _);
        session.TryStart(out _);
        session.WaitForCompletion();

        for (int i = 0; i < frameCount; i++)
        {
            bool got = session.TryGetPacket(i, out Packet? packet, out _);
            await Assert.That(got).IsTrue();
            await Assert.That(packet!.HasFieldTree).IsTrue();
        }

        session.Shutdown();
    }

    [Test]
    public async Task RandomAccess_CacheRandomAccess_TryGetFramePayloadMatches()
    {
        const int frameCount = 3;
        using Stack stack = TestHarness.CreateStack();
        using TestFrameSource source = TestFrameSource.WithUdpFrames(frameCount);

        using Session session = new(stack);
        bool added = session.TryAddFrameSource(
            source,
            new FrameSourceAddOptions { CacheRandomAccess = true },
            out _,
            out _);
        await Assert.That(added).IsTrue();

        session.TryStart(out _);
        session.WaitForCompletion();

        for (int i = 0; i < frameCount; i++)
        {
            Frame? inner = source.FrameById(i);
            await Assert.That(inner.HasValue).IsTrue();

            bool got = session.TryGetFrame(i, out Frame cached, out _);
            await Assert.That(got).IsTrue();
            await Assert.That(cached.Id).IsEqualTo(inner!.Value.Id);
            await Assert.That(cached.Timestamp).IsEqualTo(inner.Value.Timestamp);
            await Assert.That(cached.LinkType).IsEqualTo(inner.Value.LinkType);
            await Assert.That(cached.InterfaceId).IsEqualTo(inner.Value.InterfaceId);
            await Assert.That(cached.Data.ToArray()).IsEquivalentTo(inner.Value.Data.ToArray());
        }

        session.Shutdown();
    }

    [Test]
    public async Task TryAddFrameSource_WhenNotIdle_ReturnsFalse()
    {
        using Stack stack = TestHarness.CreateStack();
        using TestFrameSource first = TestFrameSource.WithUdpFrames(1);
        using TestFrameSource second = TestFrameSource.WithUdpFrames(1);

        using Session session = new(stack);
        session.TryAddFrameSource(first, out _, out _);
        session.TryStart(out _);

        bool added = session.TryAddFrameSource(second, out FrameSourceInfo? info, out _);
        await Assert.That(added).IsFalse();
        await Assert.That(info).IsNull();

        session.Shutdown();
    }

    [Test]
    public async Task TryGetPacket_InvalidId_ReturnsFalse()
    {
        using Stack stack = TestHarness.CreateStack();
        using TestFrameSource source = TestFrameSource.WithUdpFrames(1);
        using Session session = new(stack);
        session.TryAddFrameSource(source, out _, out _);
        session.TryStart(out _);
        session.WaitForCompletion();

        bool found = session.TryGetPacket(PacketId.Invalid, out Packet? packet, out _);
        await Assert.That(found).IsFalse();
        await Assert.That(packet).IsNull();

        session.Shutdown();
    }

    /// <summary>
    /// Proves end-to-end spilling <see cref="CachedFrameSource"/> integration inside <see cref="Session"/>:
    /// forward-only source ingesting 4+ MiB under a 1 MiB RAM budget, listener &amp; value cache,
    /// <see cref="ISessionReader.TryGetPacket"/> / <see cref="ISessionReader.ReadPackets"/>,
    /// <see cref="ISession.TryRestart"/>
    /// across spilled frames, and clean spill-file removal on <see cref="ISession.Shutdown()"/>.
    /// </summary>
    [Test]
    [Property("Card", "TEST-CACHE-SESSION")]
    public async Task ForwardOnlySourceWithDiskSpillSupportsReadsValueCacheRestartAndCleanup()
    {
        const int frameCount = 3_200;
        const int frameSize = 1_400; // ~4.48 MiB total > 1 MiB MemoryBudget
        string spillDir = TestRunTemp.CreateFolder("session-spill").FullName;

        using Stack stack = TestHarness.CreateStack();
        SessionOptions sessionOptions = new()
        {
            ValueCache = new ValueCacheRequest { FieldNames = ["ip.ttl"] },
        };
        CountingSessionListener listener = new();

        using TestFrameSource rawFrames = TestFrameSource.WithUdpFrames(frameCount, frameSize);
        using ForwardOnlyUdpSource streamSource = new(rawFrames);

        using (Session session = new(stack, sessionOptions))
        {
            FrameSourceAddOptions addOptions = new()
            {
                EnableDiskSpill = true,
                SpillDirectory = spillDir,
                CacheOptions = new CachedFrameSourceOptions
                {
                    EnableDiskSpill = true,
                    MemoryBudget = LimitValue.Of(1L << 20),
                },
            };

            bool added = session.TryAddFrameSource(streamSource, addOptions, out FrameSourceInfo? srcInfo,
                out SessionFailure? addFailure);
            await Assert.That(added).IsTrue();
            await Assert.That(srcInfo).IsNotNull();
            await Assert.That(addFailure).IsNull();

            bool listenerAdded = session.TryAddListener(listener, out _, out _);
            await Assert.That(listenerAdded).IsTrue();

            await Assert.That(session.TryStart(out _)).IsTrue();
            session.WaitForCompletion();
            WaitHelper.WaitUntil(() => listener.SeenPackets >= frameCount);

            await Assert.That(session.PacketCount).IsEqualTo(frameCount);
            await Assert.That(session.IngestValueCache.HasValue).IsTrue();
            int rowsGen0 = session.IngestValueCache!.Value.GetSeries<ulong>(session.Stack.GetFieldId("ip.ttl")!.Value).Count;
            await Assert.That(rowsGen0).IsEqualTo(frameCount);

            // Verify spill file was actually created while the session is live.
            await Assert.That(Directory.GetFileSystemEntries(spillDir)).IsNotEmpty();

            // Verify TryGetPacket on both early spilled packets and tail packets.
            await Assert.That(session.TryGetPacket(0, out Packet? firstPacket, out _)).IsTrue();
            await Assert.That(firstPacket!.HasFieldTree).IsTrue();
            await Assert.That(session.TryGetPacket(frameCount - 1, out Packet? lastPacket, out _)).IsTrue();
            await Assert.That(lastPacket!.HasFieldTree).IsTrue();

            // Verify ReadPackets batch read across spilled range.
            Packet?[] batch = new Packet?[32];
            int read = session.ReadPackets(0, batch);
            await Assert.That(read).IsEqualTo(32);

            // Restart with a fresh Stack generation: re-parses all spilled frames from disk.
            bool restarted = session.TryRestart(
                registry => TestHarness.CreateStack(registry),
                RestartOptions.Default,
                out RestartReport? report,
                out SessionFailure? restartFailure);
            await Assert.That(restarted).IsTrue();
            await Assert.That(restartFailure).IsNull();
            await Assert.That(report).IsNotNull();
            await Assert.That(session.Generation).IsEqualTo(1);
            await Assert.That(session.PacketCount).IsEqualTo(frameCount);
            int rowsGen1 = session.IngestValueCache!.Value.GetSeries<ulong>(session.Stack.GetFieldId("ip.ttl")!.Value).Count;
            await Assert.That(rowsGen1).IsEqualTo(frameCount);

            await Assert.That(session.TryGetPacket(0, out Packet? reparsedFirst, out _)).IsTrue();
            await Assert.That(reparsedFirst!.HasFieldTree).IsTrue();

            session.Shutdown();
        }

        await Assert.That(Directory.GetFileSystemEntries(spillDir)).IsEmpty();
    }

    /// <summary>Verifies <see cref="Session"/> binds profile <c>cache.memoryBudget</c> from the stack's settings
    /// manager.</summary>
    [Test]
    public async Task SessionBindsLiveCacheLimitsFromStackSettings()
    {
        const int frameCount = 1_200;
        const int frameSize = 1_400; // ~1.68 MiB > 1 MiB profile setting
        string spillDir = TestRunTemp.CreateFolder("session-live-limit").FullName;

        using SettingsManager manager = new();
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterLimit(CachedFrameSource.MemoryBudgetLimit);
        registrar.RegisterLimit(CachedFrameSource.MaxSpillSizeLimit);

        Setting memorySetting = manager.GetSetting("cache.memoryBudget")!;
        _ = SettingValueText.TryParse(memorySetting, "1 MiB", out SettingValue oneMiB, out _);
        memorySetting.SetPendingValue(oneMiB);
        _ = manager.ApplyChanges();

        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        builder.RegisterStandardProtocols();
        using Stack stack = builder.Build();

        using TestFrameSource rawFrames = TestFrameSource.WithUdpFrames(frameCount, frameSize);
        using ForwardOnlyUdpSource streamSource = new(rawFrames);

        using (Session session = new(stack))
        {
            bool added = session.TryAddFrameSource(
                streamSource,
                new FrameSourceAddOptions { EnableDiskSpill = true, SpillDirectory = spillDir },
                out _,
                out _);
            await Assert.That(added).IsTrue();
            await Assert.That(session.TryStart(out _)).IsTrue();
            session.WaitForCompletion();

            // Because stack settings lowered cache.memoryBudget to 1 MiB, 1.68 MiB spilled to disk.
            await Assert.That(Directory.GetFileSystemEntries(spillDir)).IsNotEmpty();
            await Assert.That(session.TryGetPacket(0, out Packet? first, out _)).IsTrue();
            await Assert.That(first).IsNotNull();

            session.Shutdown();
        }

        await Assert.That(Directory.GetFileSystemEntries(spillDir)).IsEmpty();
    }

    /// <summary>
    /// Compiles and runs the <see cref="Session"/> disk-spill sample from <c>docs/guides/spilling-frame-cache.md</c> §
    /// 2.
    /// Sync: docs/guides/spilling-frame-cache.md (Steps § 2).
    /// </summary>
    [Test]
    public async Task GuideSampleSessionWithSpillingSource()
    {
        const int frameCount = 64;
        string spillDirectory = TestRunTemp.CreateFolder("guide-sample-session").FullName;
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        CountingSessionListener listener = new();

        using TestFrameSource rawFrames = TestFrameSource.WithUdpFrames(frameCount, 128);
        using ForwardOnlyUdpSource forwardOnlySource = new(rawFrames);

        FrameSourceAddOptions addOptions = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = spillDirectory,
            CacheOptions = new CachedFrameSourceOptions
            {
                EnableDiskSpill = true,
                MemoryBudget = LimitValue.Of(256L << 20),
            },
        };

        bool added = session.TryAddFrameSource(forwardOnlySource, addOptions, out FrameSourceInfo? info,
            out SessionFailure? failure);
        _ = session.TryAddListener(listener, out _, out _);
        _ = session.TryStart(out _);
        session.WaitForCompletion();
        WaitHelper.WaitUntil(() => listener.SeenPackets >= frameCount);
        session.Shutdown();

        await Assert.That(added).IsTrue();
        await Assert.That(info).IsNotNull();
        await Assert.That(failure).IsNull();
        await Assert.That(listener.SeenPackets).IsEqualTo(frameCount);
        await Assert.That(Directory.GetFileSystemEntries(spillDirectory)).IsEmpty();
    }

    #endregion

    #region Helpers

    /// <summary>Forward-only <see cref="IFrameSource"/> facade over <see cref="TestFrameSource"/>.</summary>
    private sealed class ForwardOnlyUdpSource(TestFrameSource inner) : IFrameSource
    {
        public string UiName => inner.UiName;

        public string? Description => inner.Description;

        public int? EstimatedFrameCount => inner.EstimatedFrameCount;

        public bool IsRunning => inner.IsRunning;

        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry) => inner.Start(sourceId, registry);

        public Frame? NextFrame(CancellationToken cancellationToken = default) => inner.NextFrame(cancellationToken);

        public void Dispose() => inner.Dispose();
    }

    /// <summary>Minimal listener counting announced packet ranges for spill session tests.</summary>
    private sealed class CountingSessionListener : ISessionListener
    {
        private int _SeenPackets;

        public string UiName => "SpillCountingListener";

        public int SeenPackets => Volatile.Read(ref _SeenPackets);

        public void OnNewPackets(ISessionReader session, int fromIndex, int toIndexExclusive)
        {
            if (toIndexExclusive > Volatile.Read(ref _SeenPackets))
            {
                Volatile.Write(ref _SeenPackets, toIndexExclusive);
            }
        }
    }

    #endregion
}
