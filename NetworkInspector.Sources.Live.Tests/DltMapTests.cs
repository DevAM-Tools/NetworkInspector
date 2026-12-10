// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>Unit tests for <see cref="DltMap"/> translation of OS <c>DLT_*</c> codes into
/// <see cref="LinkType"/>.</summary>
internal sealed class DltMapTests
{
    /// <summary>Verifies native <c>pcap_dlt_to_linktype</c> precedence, <c>DLT_RAW</c> normalization, pass-through, and
    /// negative fallback.</summary>
    [Test]
    public async Task TranslatesStandardDivergentCustomAndNegativeDltCodes()
    {
        // Authoritative native mapping wins when non-negative.
        await Assert.That(DltMap.ToLinkType(12, nativeMappedLinkType: 101)).IsEqualTo(LinkType.Raw);
        await Assert.That(DltMap.ToLinkType(1, nativeMappedLinkType: 1)).IsEqualTo(LinkType.Ethernet);

        // Managed fallback handles OS-divergent DLT_RAW (12 everywhere; 14 on non-macOS only, macOS preserves 14).
        await Assert.That(DltMap.ToLinkType(12, nativeMappedLinkType: -1, isMacOs: false)).IsEqualTo(LinkType.Raw);
        await Assert.That(DltMap.ToLinkType(14, nativeMappedLinkType: -1, isMacOs: false)).IsEqualTo(LinkType.Raw);
        await Assert.That(DltMap.ToLinkType(14, nativeMappedLinkType: -1, isMacOs: true)).IsEqualTo((LinkType)14);
        await Assert.That(DltMap.ToLinkType(1, nativeMappedLinkType: -1)).IsEqualTo(LinkType.Ethernet);
        await Assert.That(DltMap.ToLinkType(276, nativeMappedLinkType: -1)).IsEqualTo(LinkType.LinuxSll2);
        await Assert.That(DltMap.ToLinkType(227, nativeMappedLinkType: -1)).IsEqualTo(LinkType.CanSocketcan);

        // Unmapped custom positive DLT passes through numerically; negative falls back to LinkType.Null.
        await Assert.That(DltMap.ToLinkType(200, nativeMappedLinkType: -1)).IsEqualTo((LinkType)200);
        await Assert.That(DltMap.ToLinkType(-1, nativeMappedLinkType: -1)).IsEqualTo(LinkType.Null);
    }
}
