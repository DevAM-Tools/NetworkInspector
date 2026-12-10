// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Unit tests for <see cref="PcapPacketHeaderDecoder"/> across Windows LLP64, Linux LP64, and macOS Darwin LP64 layouts
/// in both microsecond and nanosecond timestamp precision modes.
/// Thread-safety: stateless test fixture.
/// </summary>
internal sealed class PcapPacketHeaderDecoderTests
{
    /// <summary>Proves exact 3-OS binary decoding (including macOS 4-byte padding ignore) and invalid-header
    /// rejection.</summary>
    [Test]
    [Property("Card", "TEST-LIVE-HEADER-ABI")]
    public async Task DecodesWindowsLinuxAndMacOsHeadersInMicroAndNanoPrecisionAndRejectsCorruptValues()
    {
        // 1. Windows LLP64 (16 bytes), microseconds & nanoseconds
        byte[] winMicro = Helpers.FakePcapNative.BuildHeader(
            PcapHeaderLayout.WindowsLlp64,
            1_700_000_000L,
            123_456L,
            64u,
            128u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(
            winMicro,
            PcapHeaderLayout.WindowsLlp64,
            nanoPrecision: false,
            out Timestamp winTs,
            out int winCap,
            out int winOrig)).IsTrue();
        await Assert.That(winTs.AsNanos).IsEqualTo((1_700_000_000L * 1_000_000_000L) + 123_456_000L);
        await Assert.That(winCap).IsEqualTo(64);
        await Assert.That(winOrig).IsEqualTo(128);

        byte[] winNano = Helpers.FakePcapNative.BuildHeader(
            PcapHeaderLayout.WindowsLlp64,
            1_700_000_000L,
            999_999_999L,
            1_514u,
            1_514u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(
            winNano,
            PcapHeaderLayout.WindowsLlp64,
            nanoPrecision: true,
            out Timestamp winNanoTs,
            out _,
            out _)).IsTrue();
        await Assert.That(winNanoTs.AsNanos).IsEqualTo((1_700_000_000L * 1_000_000_000L) + 999_999_999L);

        // 2. Linux LP64 (24 bytes) with 64-bit tv_sec above int.MaxValue (year 2038+)
        const long post2038 = (long)int.MaxValue + 50_000L;
        byte[] linuxNano = Helpers.FakePcapNative.BuildHeader(
            PcapHeaderLayout.LinuxLp64,
            post2038,
            987_654_321L,
            1_024u,
            2_048u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(
            linuxNano,
            PcapHeaderLayout.LinuxLp64,
            nanoPrecision: true,
            out Timestamp linuxTs,
            out int linuxCap,
            out int linuxOrig)).IsTrue();
        await Assert.That(linuxTs.AsNanos).IsEqualTo((post2038 * 1_000_000_000L) + 987_654_321L);
        await Assert.That(linuxCap).IsEqualTo(1_024);
        await Assert.That(linuxOrig).IsEqualTo(2_048);

        // 3. macOS Darwin LP64 (24 bytes) with non-zero 0xDEADBEEF garbage in padding bytes 12..15
        byte[] macMicro = Helpers.FakePcapNative.BuildHeader(
            PcapHeaderLayout.MacOsDarwinLp64,
            1_700_000_000L,
            123_456L,
            256u,
            512u,
            macOsPadWord: 0xDEAD_BEEFu);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(
            macMicro,
            PcapHeaderLayout.MacOsDarwinLp64,
            nanoPrecision: false,
            out Timestamp macTs,
            out int macCap,
            out int macOrig)).IsTrue();
        await Assert.That(macTs.AsNanos).IsEqualTo((1_700_000_000L * 1_000_000_000L) + 123_456_000L);
        await Assert.That(macCap).IsEqualTo(256);
        await Assert.That(macOrig).IsEqualTo(512);

        // 4. Reject truncated buffers, negative timestamps, out-of-range subseconds, > int.MaxValue lengths, and
        // overflow.
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(winMicro.AsSpan(0, 15), PcapHeaderLayout.WindowsLlp64,
            false, out _, out _, out _)).IsFalse();
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(linuxNano.AsSpan(0, 23), PcapHeaderLayout.LinuxLp64, true,
            out _, out _, out _)).IsFalse();

        byte[] negSec = Helpers.FakePcapNative.BuildHeader(PcapHeaderLayout.LinuxLp64, -1L, 0L, 64u, 64u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(negSec, PcapHeaderLayout.LinuxLp64, false, out _, out _,
            out _)).IsFalse();

        byte[] badMicro = Helpers.FakePcapNative.BuildHeader(PcapHeaderLayout.LinuxLp64, 1_700_000_000L, 1_000_000L,
            64u, 64u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(badMicro, PcapHeaderLayout.LinuxLp64, false, out _, out _,
            out _)).IsFalse();

        byte[] badNano = Helpers.FakePcapNative.BuildHeader(PcapHeaderLayout.LinuxLp64, 1_700_000_000L, 1_000_000_000L,
            64u, 64u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(badNano, PcapHeaderLayout.LinuxLp64, true, out _, out _,
            out _)).IsFalse();

        byte[] overflowSec = Helpers.FakePcapNative.BuildHeader(PcapHeaderLayout.LinuxLp64, (long.MaxValue
            / 1_000_000_000L) + 1L, 0L, 64u, 64u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(overflowSec, PcapHeaderLayout.LinuxLp64, true, out _, out _,
            out _)).IsFalse();

        byte[] hugeCap = Helpers.FakePcapNative.BuildHeader(PcapHeaderLayout.WindowsLlp64, 100L, 0L, (uint)int.MaxValue
            + 1u, 64u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(hugeCap, PcapHeaderLayout.WindowsLlp64, false, out _, out _,
            out _)).IsFalse();

        byte[] capExceedsOrig = Helpers.FakePcapNative.BuildHeader(PcapHeaderLayout.LinuxLp64, 100L, 0L, 128u, 64u);
        await Assert.That(PcapPacketHeaderDecoder.TryDecode(capExceedsOrig, PcapHeaderLayout.LinuxLp64, false, out _,
            out _, out _)).IsFalse();
    }
}
