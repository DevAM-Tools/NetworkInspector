// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Shared;

/// <summary>
/// Catalog integrity, aligned ceiling bounds, and uniform <c>explicit &gt; LiveLimits &gt; default</c> precedence
/// checks across all 18 limits declared in <see cref="SourcesLimits"/>.
/// </summary>
internal sealed class SourcesLimitsTests
{
    #region Catalog and precedence

    [Test]
    [Property("Card", "TEST-SOURCES-LIMIT-CATALOG")]
    public async Task AllSourcesLimitCatalogsAreValidUniqueAndFollowExplicitOverLivePrecedence()
    {
        await Assert.That(LimitCatalog.Check(SourcesLimits.Asc)).IsEmpty();
        await Assert.That(LimitCatalog.Check(SourcesLimits.Pcapng)).IsEmpty();
        await Assert.That(LimitCatalog.Check(SourcesLimits.Blf)).IsEmpty();
        await Assert.That(LimitCatalog.Check(SourcesLimits.Cache)).IsEmpty();
        await Assert.That(LimitCatalog.Check(SourcesLimits.All)).IsEmpty();

        await Assert.That(SourcesLimits.Asc.Count).IsEqualTo(4);
        await Assert.That(SourcesLimits.Pcapng.Count).IsEqualTo(6);
        await Assert.That(SourcesLimits.Blf.Count).IsEqualTo(6);
        await Assert.That(SourcesLimits.Cache.Count).IsEqualTo(2);
        await Assert.That(SourcesLimits.All.Count).IsEqualTo(18);

        // Aligned cross-format ceilings
        await Assert.That(PcapngSource.MaxInterfacesLimit.Maximum).IsEqualTo(CoreLimits.MaxInterfaces.Maximum);
        await Assert.That(BlfSource.ContainerCacheSizeLimit.Maximum).IsEqualTo(64L << 30);
        await Assert.That(AscSource.MaxReportedSkipsLimit.Default).IsEqualTo(100_000L);

        // Uniform explicit > LiveLimits > catalog-default precedence across ASC, PCAPNG, BLF, and Cache.
        LimitWriter ascLive = new(AscSource.MaxLineLengthLimit);
        await Assert.That(ascLive.TrySet(LimitValue.Of(16L << 10), out _)).IsTrue();
        AscSourceOptions ascFromLive = new()
        {
            LiveLimits = d => d == ascLive.Limit.Definition ? ascLive.Limit : null,
        };
        AscSourceOptions ascExplicit = new()
        {
            LiveLimits = d => d == ascLive.Limit.Definition ? ascLive.Limit : null,
            LineLengthLimitValue = LimitValue.Of(32L << 10),
        };
        await Assert.That(ascFromLive.LineLengthLimitValue).IsEqualTo(LimitValue.Of(16L << 10));
        await Assert.That(ascExplicit.LineLengthLimitValue).IsEqualTo(LimitValue.Of(32L << 10));

        LimitWriter pcapLive = new(PcapngSource.MaxBlockSizeLimit);
        await Assert.That(pcapLive.TrySet(LimitValue.Of(8L << 10), out _)).IsTrue();
        PcapngSourceOptions pcapFromLive = new()
        {
            LiveLimits = d => d == pcapLive.Limit.Definition ? pcapLive.Limit : null,
        };
        PcapngSourceOptions pcapExplicit = new()
        {
            LiveLimits = d => d == pcapLive.Limit.Definition ? pcapLive.Limit : null,
            MaxBlockSize = LimitValue.Of(16L << 10),
        };
        await Assert.That(pcapFromLive.MaxBlockSize).IsEqualTo(LimitValue.Of(8L << 10));
        await Assert.That(pcapExplicit.MaxBlockSize).IsEqualTo(LimitValue.Of(16L << 10));

        LimitWriter blfLive = new(BlfSource.MaxContainerSizeLimit);
        await Assert.That(blfLive.TrySet(LimitValue.Of(128L << 10), out _)).IsTrue();
        BlfSourceOptions blfFromLive = new()
        {
            LiveLimits = d => d == blfLive.Limit.Definition ? blfLive.Limit : null,
        };
        BlfSourceOptions blfExplicit = new()
        {
            LiveLimits = d => d == blfLive.Limit.Definition ? blfLive.Limit : null,
            MaxContainerSize = LimitValue.Of(256L << 10),
        };
        await Assert.That(blfFromLive.MaxContainerSize).IsEqualTo(LimitValue.Of(128L << 10));
        await Assert.That(blfExplicit.MaxContainerSize).IsEqualTo(LimitValue.Of(256L << 10));

        LimitWriter cacheLive = new(CachedFrameSource.MemoryBudgetLimit);
        await Assert.That(cacheLive.TrySet(LimitValue.Of(2L << 20), out _)).IsTrue();
        CachedFrameSourceOptions cacheFromLive = new()
        {
            LiveLimits = d => d == cacheLive.Limit.Definition ? cacheLive.Limit : null,
        };
        CachedFrameSourceOptions cacheExplicit = new()
        {
            LiveLimits = d => d == cacheLive.Limit.Definition ? cacheLive.Limit : null,
            MemoryBudget = LimitValue.Of(4L << 20),
        };
        await Assert.That(cacheFromLive.MemoryBudget).IsEqualTo(LimitValue.Of(2L << 20));
        await Assert.That(cacheExplicit.MemoryBudget).IsEqualTo(LimitValue.Of(4L << 20));
    }

    [Test]
    [Property("Card", "TEST-SOURCES-ASC-LIMITS")]
    public async Task AscLimitsValidateBoundsAndEnforceCeilingsAcrossFileAndStream()
    {
        ArgumentOutOfRangeException? badLine = await Assert.That(() => new AscSourceOptions
        {
            LineLengthLimitValue = LimitValue.Of(100),
        }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(badLine!.Message).Contains("asc.maxLineLength");

        ArgumentOutOfRangeException? badSkips = await Assert.That(() => new AscSourceOptions
        {
            MaxReportedSkips = LimitValue.Of(0),
        }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(badSkips!.Message).Contains("asc.maxReportedSkips");

        AscSourceOptions offOpts = new()
        {
            MaxPreloadSize = LimitValue.Off,
            LineLengthLimitValue = LimitValue.Off,
            MaxEthernetRecordSize = LimitValue.Off,
            MaxReportedSkips = LimitValue.Off,
        };
        await Assert.That(offOpts.MaxReportedSkips.IsOff).IsTrue();

        // Stream source enforces asc.maxReportedSkips N + 1 summary cap.
        StringBuilder badStream = new();
        badStream.AppendLine("date Sun Nov 24 11:44:00 AM 2019");
        badStream.AppendLine("base hex timestamps absolute");
        for (int i = 0; i < 6; i++)
        {
            badStream.AppendLine(Invariant($"{(i + 1) * 0.1:F6} 1 900 Rx d 1 AA"));
        }

        byte[] bytes = Encoding.UTF8.GetBytes(badStream.ToString());
        using AscStreamSource stream = AscStreamSource.FromStream(
            new MemoryStream(bytes),
            "skips.asc",
            options: new AscSourceOptions { MaxReportedSkips = LimitValue.Of(2) });
        List<FrameReadErrorEventArgs> events = [];
        stream.FrameSkipped += (_, e) => events.Add(e);
        SourceTestFixture.InitializeAndStartSource(stream);
        while (stream.NextFrame() is not null)
        {
        }

        await Assert.That(stream.SkippedFrameCount).IsEqualTo(6);
        await Assert.That(events.Count).IsEqualTo(3);
        await Assert.That(events[2].Message).Contains("asc.maxReportedSkips");
    }

    [Test]
    [Property("Card", "TEST-SOURCES-BLF-LIMITS")]
    public async Task BlfLimitsValidateBoundsAccept64GiBCacheAndRejectOutOfRange()
    {
        ArgumentOutOfRangeException? badContainer = await Assert.That(() => new BlfSourceOptions
        {
            MaxContainerSize = LimitValue.Of(1024),
        }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(badContainer!.Message).Contains("blf.maxContainerSize");

        ArgumentOutOfRangeException? badCache = await Assert.That(() => new BlfSourceOptions
        {
            ContainerCacheSize = LimitValue.Of((64L << 30) + 1),
        }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(badCache!.Message).Contains("blf.containerCacheSize");

        ArgumentOutOfRangeException? badParallel = await Assert.That(() => new BlfSourceOptions
        {
            MaxParallelDecompressions = LimitValue.Of(4097),
        }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(badParallel!.Message).Contains("blf.maxParallelDecompressions");

        ArgumentOutOfRangeException? badChannelName = await Assert.That(() => new BlfSourceOptions
        {
            MaxChannelNameLength = LimitValue.Of(8),
        }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(badChannelName!.Message).Contains("blf.maxChannelNameLength");

        BlfSourceOptions maxAndOff = new()
        {
            MaxPreloadSize = LimitValue.Off,
            MaxContainerSize = LimitValue.Off,
            ContainerCacheSize = LimitValue.Of(64L << 30),
            MaxParallelDecompressions = LimitValue.Of(4096),
            MaxChannelNameLength = LimitValue.Of(65_536),
            MaxReportedSkips = LimitValue.Off,
        };
        await Assert.That(maxAndOff.ContainerCacheSize.Value).IsEqualTo(64L << 30);
        await Assert.That(maxAndOff.MaxReportedSkips.IsOff).IsTrue();
    }

    #endregion
}
