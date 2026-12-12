// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Pcapng;

/// <summary>
/// Tests for <see cref="PcapngWriter"/> timestamp conversion helpers.
/// </summary>
internal sealed class PcapngWriterTests
{
    [Test]
    public async Task ConvertTimestampNanosecondsPassesThrough()
    {
        Timestamp timestamp = new(1_234_567_890L);

        ulong converted = PcapngWriter.ConvertTimestamp(timestamp, PcapngWriter.TsResolNanoseconds);

        await Assert.That(converted).IsEqualTo(1_234_567_890UL);
    }

    [Test]
    [Arguments((byte)10)]
    [Arguments((byte)19)]
    [Arguments((byte)28)]
    public async Task ConvertTimestampAboveNanosecondsThrowsOutOfRange(byte resolution)
    {
        Timestamp timestamp = new(1_234_567_890L);

        await Assert.That(() => PcapngWriter.ConvertTimestamp(timestamp, resolution))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ConvertTimestampCoarserResolutionsDivideExactly()
    {
        Timestamp timestamp = new(1_234_567_890L);

        await Assert.That(PcapngWriter.ConvertTimestamp(timestamp, 6)).IsEqualTo(1_234_567UL);
        await Assert.That(PcapngWriter.ConvertTimestamp(timestamp, 3)).IsEqualTo(1_234UL);
        await Assert.That(PcapngWriter.ConvertTimestamp(timestamp, 0)).IsEqualTo(1UL);
    }

    [Test]
    public async Task TryBlockLengthNearIntMaxReturnsFalse()
    {
        bool ok = PcapngWriter.TryBlockLength(int.MaxValue - 1, out uint blockLength);

        await Assert.That(ok).IsFalse();
        await Assert.That(blockLength).IsEqualTo(0u);
    }

    [Test]
    public async Task TryBlockLengthFourBytePayloadIs36()
    {
        bool ok = PcapngWriter.TryBlockLength(4, out uint blockLength);

        await Assert.That(ok).IsTrue();
        await Assert.That(blockLength).IsEqualTo(36u);
    }
}
