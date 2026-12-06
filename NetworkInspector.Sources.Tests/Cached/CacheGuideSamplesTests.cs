// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Cached;

/// <summary>
/// Compiles and executes the worked C# samples from <c>NetworkInspector.Sources/README.md</c> and
/// <c>docs/guides/spilling-frame-cache.md</c> without reading Markdown files at test time.
/// Thread-safety: stateless test fixture; each sample uses its own <see cref="TestRunTemp"/> folder.
/// </summary>
internal sealed class CacheGuideSamplesTests
{
    #region Helpers

    /// <summary>Builds a small in-memory PCAPNG stream with 80 synthetic Ethernet frames for documentation
    /// samples.</summary>
    private static MemoryStream _BuildSamplePcapngStream(int frameCount = 80)
    {
        byte[] payload = new byte[128];
        for (int i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i ^ 0x5A);
        }

        using PcapngCaptureBuilder builder = new();
        uint interfaceId = builder.AddInterface(LinkType.Ethernet);
        for (int i = 0; i < frameCount; i++)
        {
            builder.WriteFrame(interfaceId, 1_700_000_000_000_000_000L + (i * 1_000L), payload);
        }

        return new MemoryStream(builder.Build(), writable: false);
    }

    #endregion

    #region Synced documentation samples

    /// <summary>
    /// Compiles and runs the standalone disk-spill sample from <c>docs/guides/spilling-frame-cache.md</c> § 1.
    /// Sync: docs/guides/spilling-frame-cache.md (Steps § 1).
    /// </summary>
    [Test]
    [Property("Card", "TEST-CACHE-DOCS")]
    public async Task WrapStreamSourceWithDiskSpillAndReadRanges()
    {
        string spillDir = TestRunTemp.CreateFolder("guide-sample-standalone").FullName;
        using MemoryStream captureStream = _BuildSamplePcapngStream(80);

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = spillDir,
            MemoryBudget = LimitValue.Of(256L << 20),
            MaxSpillSize = LimitValue.Of(64L << 30),
        };

        using PcapngStreamSource inner = PcapngStreamSource.FromStream(captureStream);
        using CachedFrameSource source = new(inner, options);
        FrameInterfaceRegistry registry = new();
        source.Start(registry.RegisterSource(source), registry);

        int ingested = 0;
        while (source.NextFrame() is not null)
        {
            ingested++;
        }

        Frame?[] batch = new Frame?[64];
        int read = source.FramesById(0, batch);

        await Assert.That(ingested).IsEqualTo(80);
        await Assert.That(read).IsEqualTo(64);
        await Assert.That(source.IsSpillingToDisk).IsFalse();
        await Assert.That(source.SpilledBytes).IsEqualTo(0L);
        await Assert.That(source.ResidentPayloadBytes).IsGreaterThan(0L);
        await Assert.That(Directory.GetFileSystemEntries(spillDir)).IsEmpty();
    }

    /// <summary>
    /// Compiles and runs the README disk-spill quickstart sample from <c>NetworkInspector.Sources/README.md</c>.
    /// Sync: NetworkInspector.Sources/README.md (Spill Stream Or Live Captures To Disk).
    /// </summary>
    [Test]
    public async Task ReadmeSpillQuickstartSample()
    {
        string spillDir = TestRunTemp.CreateFolder("readme-sample-spill").FullName;
        using MemoryStream stream = _BuildSamplePcapngStream(64);

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = spillDir,
            MemoryBudget = LimitValue.Of(256L << 20),
            MaxSpillSize = LimitValue.Of(64L << 30),
        };

        using PcapngStreamSource inner = PcapngStreamSource.FromStream(stream);
        using CachedFrameSource cached = new(inner, options);
        FrameInterfaceRegistry registry = new();
        cached.Start(registry.RegisterSource(cached), registry);

        while (cached.NextFrame() is not null)
        {
        }

        Frame?[] batch = new Frame?[64];
        int count = cached.FramesById(0, batch);

        await Assert.That(count).IsEqualTo(64);
        await Assert.That(cached.FrameById(0)).IsNotNull();
        await Assert.That(cached.FrameById(63)).IsNotNull();
    }

    #endregion
}
