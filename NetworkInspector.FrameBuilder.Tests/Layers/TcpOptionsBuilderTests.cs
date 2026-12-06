// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="TcpOptionsBuilder"/>: every single-option method writes exactly the bytes of its RFC encoding,
/// and
/// the bundled SYN option set is the same bytes as its parts.
/// </summary>
internal sealed class TcpOptionsBuilderTests
{
    #region Single options

    /// <summary>Two NOPs and an EOL write one byte each (01 01 00), padded with 00 to four bytes.</summary>
    [Test]
    public async Task NopAndEolWriteOneByteEach()
    {
        TcpOptionsBuilder builder = new();
        builder.Nop();
        builder.Nop();
        builder.Eol();

        // Three bytes, padded to the next 4-byte boundary with the End-Of-Options value.
        await Assert.That(builder.Build().Data.ToArray()).IsEquivalentTo(new byte[] { 0x01, 0x01, 0x00, 0x00 });
    }

    /// <summary>SACK-Permitted writes kind 4 and length 2 with no value bytes.</summary>
    [Test]
    public async Task SackPermittedWritesKindAndLength()
    {
        TcpOptionsBuilder builder = new();
        builder.SackPermitted();
        builder.Nop();
        builder.Nop();

        await Assert.That(builder.Build().Data.ToArray()).IsEquivalentTo(new byte[] { 0x04, 0x02, 0x01, 0x01 });
    }

    /// <summary>Window Scale 14 writes kind 3, length 3 and the shift count 0x0E.</summary>
    [Test]
    public async Task WindowScaleWritesTheShiftCount()
    {
        TcpOptionsBuilder builder = new();
        builder.Nop();
        builder.WindowScale(14);

        await Assert.That(builder.Build().Data.ToArray()).IsEquivalentTo(new byte[] { 0x01, 0x03, 0x03, 0x0E });
    }

    /// <summary>A Window Scale shift of 15, above the RFC 7323 maximum of 14, throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task WindowScaleAboveFourteenThrows()
    {
        // RFC 7323 section 2.3: a larger shift must not be sent, so the builder refuses to encode it.
        await Assert.That(static () =>
        {
            TcpOptionsBuilder builder = new();
            builder.WindowScale(15);
        }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Timestamps write kind 8, length 10, then TSval and TSecr as big-endian 32-bit values.</summary>
    [Test]
    public async Task TimestampsWriteBothValuesBigEndian()
    {
        TcpOptionsBuilder builder = new();
        builder.Nop();
        builder.Nop();
        builder.Timestamps(0x01020304, 0x0A0B0C0D);

        byte[] expected = [0x01, 0x01, 0x08, 0x0A, 0x01, 0x02, 0x03, 0x04, 0x0A, 0x0B, 0x0C, 0x0D];
        await Assert.That(builder.Build().Data.ToArray()).IsEquivalentTo(expected);
    }

    /// <summary>SACK with two ranges writes kind 5, length 18 and each left/right edge big-endian.</summary>
    [Test]
    public async Task SackWritesOneEightByteBlockPerRange()
    {
        TcpOptionsBuilder builder = new();
        builder.Nop();
        builder.Nop();
        builder.Sack((100u, 200u), (300u, 400u));

        byte[] data = builder.Build().Data.ToArray();

        // kind 5, length 2 + 2 * 8 = 18, then left/right edges big endian.
        await Assert.That(data[2]).IsEqualTo((byte)0x05);
        await Assert.That(data[3]).IsEqualTo((byte)18);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4))).IsEqualTo(100u);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8))).IsEqualTo(200u);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(12))).IsEqualTo(300u);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(16))).IsEqualTo(400u);
    }

    /// <summary>SACK without any block throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task SackWithoutBlocksThrows()
    {
        await Assert.That(static () =>
        {
            TcpOptionsBuilder builder = new();
            builder.Sack();
        }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>SACK with five blocks, more than the 40-byte option area holds, throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task SackWithFiveBlocksThrows()
    {
        // Four blocks is the most the 40-byte option area can hold once the two header bytes are counted.
        await Assert.That(static () =>
        {
            TcpOptionsBuilder builder = new();
            builder.Sack((1u, 2u), (3u, 4u), (5u, 6u), (7u, 8u), (9u, 10u));
        }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>An unknown option with a 2-byte value writes its kind, length 4 (kind + length + value) and the
    /// value.</summary>
    [Test]
    public async Task UnknownOptionDerivesTheLengthFromThePayload()
    {
        TcpOptionsBuilder builder = new();
        builder.Unknown(0xFE, [0xAA, 0xBB]);

        await Assert.That(builder.Build().Data.ToArray()).IsEquivalentTo(new byte[] { 0xFE, 0x04, 0xAA, 0xBB });
    }

    #endregion

    #region Bundled SYN options

    /// <summary>
    /// The SYN bundle equals MSS 1460, SACK-Permitted, NOP, NOP, Timestamps(0, 0), NOP and Window Scale 7 written one
    /// by
    /// one: 22 bytes padded to 24.
    /// </summary>
    [Test]
    public async Task SynOptionsEqualTheirBuildingBlocks()
    {
        TcpOptionsBuilder bundle = new();
        bundle.SynOptions();

        TcpOptionsBuilder parts = new();
        parts.Mss(1460);
        parts.SackPermitted();
        parts.Nop();
        parts.Nop();
        parts.Timestamps(0, 0);
        parts.Nop();
        parts.WindowScale(7);

        byte[] bundled = bundle.Build().Data.ToArray();

        // 22 bytes of options, padded to 24.
        await Assert.That(bundled.Length).IsEqualTo(24);
        await Assert.That(bundled).IsEquivalentTo(parts.Build().Data.ToArray());
    }

    /// <summary>
    /// The bundle needs 22 bytes: with exactly 22 left it fills the area to 40 bytes; with 20 left it throws before
    /// writing anything, so the builder keeps its previous 20 bytes and length.
    /// </summary>
    [Test]
    public async Task SynOptionsFitsAtTheBoundAndLeavesTheBuilderUnchangedWhenItDoesNot()
    {
        TcpOptionsBuilder fits = new();
        for (int i = 0; i < 18; i++)
        {
            fits.Nop();
        }

        TcpOptionsBuilder full = new();
        for (int i = 0; i < 5; i++)
        {
            full.Mss(1460);
        }

        byte[] before = full.Build().Data.ToArray();

        fits.SynOptions();
        InvalidOperationException? error =
            await Assert.That(() => full.SynOptions()).Throws<InvalidOperationException>();

        await Assert.That(fits.PaddedLength).IsEqualTo(40);
        await Assert.That(error?.Message).Contains("current 20, adding 22");
        await Assert.That(full.PaddedLength).IsEqualTo(20);
        await Assert.That(full.Build().Data.ToArray()).IsEquivalentTo(before);
    }

    #endregion

    #region Value semantics

    /// <summary>
    /// Two copies of a builder branched after a common MSS option are independent: each keeps its own bytes, and the
    /// common prefix is unchanged.
    /// </summary>
    [Test]
    public async Task CopiesBranchedFromACommonPrefixAreIndependent()
    {
        TcpOptionsBuilder prefix = new();
        prefix.Mss(1460);
        TcpOptionsBuilder withScale = prefix;
        TcpOptionsBuilder withSack = prefix;

        withScale.Nop();
        withScale.WindowScale(7);
        withSack.SackPermitted();

        await Assert.That(prefix.Build().Data.ToArray()).IsEquivalentTo(new byte[] { 0x02, 0x04, 0x05, 0xB4 });
        await Assert.That(withScale.Build().Data.ToArray())
            .IsEquivalentTo(new byte[] { 0x02, 0x04, 0x05, 0xB4, 0x01, 0x03, 0x03, 0x07 });
        await Assert.That(withSack.Build().Data.ToArray())
            .IsEquivalentTo(new byte[] { 0x02, 0x04, 0x05, 0xB4, 0x04, 0x02, 0x00, 0x00 });
    }

    #endregion

    #region Copy into a caller buffer

    /// <summary>
    /// <see cref="TcpOptionsBuilder.CopyPaddedTo"/> writes the bytes and the zero padding up to the 4-byte boundary,
    /// returns that length and leaves the rest of a larger buffer untouched;
    /// <see cref="TcpOptionsBuilder.PaddedLength"/>
    /// rounds 0, 1, 4 and 5 bytes to 0, 4, 4 and 8.
    /// </summary>
    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 4)]
    [Arguments(4, 4)]
    [Arguments(5, 8)]
    public async Task CopyPaddedToWritesBytesAndPadding(int nops, int padded)
    {
        TcpOptionsBuilder builder = new();
        for (int i = 0; i < nops; i++)
        {
            builder.Nop();
        }

        byte[] destination = new byte[12];
        destination.AsSpan().Fill(0xEE);

        int written = builder.CopyPaddedTo(destination);

        byte[] expected = new byte[12];
        expected.AsSpan().Fill(0xEE);
        expected.AsSpan(0, padded).Clear();
        expected.AsSpan(0, nops).Fill(0x01);
        await Assert.That(written).IsEqualTo(padded);
        await Assert.That(builder.PaddedLength).IsEqualTo(padded);
        await Assert.That(destination).IsEquivalentTo(expected);
    }

    /// <summary>A destination shorter than the padded length is rejected and left unchanged.</summary>
    [Test]
    public async Task CopyPaddedToShortDestinationThrowsAndWritesNothing()
    {
        TcpOptionsBuilder builder = new();
        builder.Mss(1460);
        builder.Nop();
        byte[] destination = [0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE];

        ArgumentException? error =
            await Assert.That(() => builder.CopyPaddedTo(destination)).Throws<ArgumentException>();

        await Assert.That(error?.ParamName).IsEqualTo("destination");
        await Assert.That(destination).IsEquivalentTo(new byte[] { 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE, 0xEE });
    }

    #endregion
}
