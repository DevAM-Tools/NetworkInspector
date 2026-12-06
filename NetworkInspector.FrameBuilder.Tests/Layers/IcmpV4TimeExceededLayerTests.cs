// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="IcmpV4TimeExceededLayer"/> — verifies Type=11, both code values,
/// and both checksum paths (auto-computed and explicit).
/// </summary>
internal sealed class IcmpV4TimeExceededLayerTests
{
    #region Header fixture

    /// <summary>Writes the header of <paramref name="layer"/> into a new buffer of exactly its header size.</summary>
    /// <param name="layer">Layer under test.</param>
    /// <returns>The 8 header bytes; the checksum stays zero because no post-fix runs.</returns>
    private static byte[] _WriteHeader(IcmpV4TimeExceededLayer layer)
    {
        byte[] buf = new byte[layer.HeaderSize];
        layer.WriteHeader(buf.AsSpan());
        return buf;
    }

    #endregion

    #region Header layout

    /// <summary>A default layer writes ICMP type 11 (Time Exceeded) into byte 0.</summary>
    [Test]
    public async Task WriteHeaderTypeByteIsAlways11()
    {
        // RFC 792: Time Exceeded is ICMP type 11.
        IcmpV4TimeExceededLayer layer = new();
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[0]).IsEqualTo((byte)11);
    }

    /// <summary>A layer built without a code writes <see cref="IcmpV4TimeExceededLayer.CodeTtlExceeded"/> into byte
    /// 1.</summary>
    [Test]
    public async Task WriteHeaderDefaultCodeIsTtlExceeded()
    {
        // The default code is CodeTtlExceeded (0).
        IcmpV4TimeExceededLayer layer = new();
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[1]).IsEqualTo(IcmpV4TimeExceededLayer.CodeTtlExceeded);
    }

    /// <summary>Code <see cref="IcmpV4TimeExceededLayer.CodeReassemblyTimeout"/> is written as 1 into byte 1.</summary>
    [Test]
    public async Task WriteHeaderCodeReassemblyTimeoutByteOneIsOne()
    {
        // CodeReassemblyTimeout = 1; must be serialized to byte 1.
        IcmpV4TimeExceededLayer layer = new(IcmpV4TimeExceededLayer.CodeReassemblyTimeout);
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[1]).IsEqualTo(IcmpV4TimeExceededLayer.CodeReassemblyTimeout);
    }

    /// <summary>The unused field in bytes 4–7 is written as zero (RFC 792).</summary>
    [Test]
    public async Task WriteHeaderBytes4To7AreAlwaysZero()
    {
        // RFC 792: the unused field (bytes 4–7) must be zero for Time Exceeded.
        IcmpV4TimeExceededLayer layer = new();
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[4]).IsEqualTo((byte)0);
        await Assert.That(buf[5]).IsEqualTo((byte)0);
        await Assert.That(buf[6]).IsEqualTo((byte)0);
        await Assert.That(buf[7]).IsEqualTo((byte)0);
    }

    #endregion

    #region Checksum path

    /// <summary><c>WriteHeader</c> leaves the checksum bytes 2–3 zero; only the post-fix fills them.</summary>
    [Test]
    public async Task WriteHeaderChecksumBytesAreZeroBeforePostFix()
    {
        // WriteHeader always leaves the checksum field at zero; it is patched later
        // by ApplyPostFix so that the computation covers the complete ICMP message.
        IcmpV4TimeExceededLayer layer = new();
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[2]).IsEqualTo((byte)0).Because("checksum high byte must be 0 before PostFix");
        await Assert.That(buf[3]).IsEqualTo((byte)0).Because("checksum low byte must be 0 before PostFix");
    }

    /// <summary>The <see cref="FixPhase.InnerChecksum"/> phase writes the one's-complement checksum 0xF4FF of the
    /// default header.</summary>
    [Test]
    public async Task ApplyPostFixAutoChecksumComputesOnesComplementOverFullMessage()
    {
        // After ApplyPostFix with InnerChecksum phase, the checksum field must contain
        // the one's complement of the full ICMP header.
        // Expected checksum for [0x0B, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]:
        //   Sum = 0x0B00 + 0x0000 + 0x0000 + 0x0000 = 0x0B00
        //   One's complement = ~0x0B00 = 0xF4FF
        IcmpV4TimeExceededLayer layer = new();
        byte[] frame = new byte[8];
        layer.WriteHeader(frame.AsSpan());
        PostFixContext ctx = default;

        layer.ApplyPostFix(FixPhase.InnerChecksum, frame.AsSpan(), myOffset: 0, myLength: 8, ref ctx);

        ushort checksum = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(2, 2));
        await Assert.That(checksum).IsEqualTo((ushort)0xF4FF)
            .Because("one's complement of [0x0B00,0x0000,0x0000,0x0000] = 0xF4FF");
    }

    /// <summary>A pinned checksum 0xDEAD is written verbatim in the checksum phase instead of the computed
    /// value.</summary>
    [Test]
    public async Task ApplyPostFixExplicitChecksumWritesExplicitValueVerbatim()
    {
        // When an explicit checksum is supplied, ApplyPostFix must write it without
        // computing anything — this allows crafting intentionally invalid packets in tests.
        IcmpV4TimeExceededLayer layer = new(checksum: FB.Auto.Explicit((ushort)0xDEAD));
        byte[] frame = new byte[8];
        layer.WriteHeader(frame.AsSpan());
        PostFixContext ctx = default;

        layer.ApplyPostFix(FixPhase.InnerChecksum, frame.AsSpan(), myOffset: 0, myLength: 8, ref ctx);

        ushort checksum = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(2, 2));
        await Assert.That(checksum).IsEqualTo((ushort)0xDEAD)
            .Because("explicit checksum must be written verbatim without recomputation");
    }

    /// <summary>The <see cref="FixPhase.Length"/> phase leaves every frame byte unchanged.</summary>
    [Test]
    public async Task ApplyPostFixNonChecksumPhaseDoesNotModifyFrame()
    {
        // ApplyPostFix must be a no-op for all phases other than InnerChecksum.
        IcmpV4TimeExceededLayer layer = new();
        byte[] frame = new byte[8];
        layer.WriteHeader(frame.AsSpan());
        byte[] snapshot = frame.ToArray();
        PostFixContext ctx = default;

        layer.ApplyPostFix(FixPhase.Length, frame.AsSpan(), myOffset: 0, myLength: 8, ref ctx);

        await Assert.That(frame.SequenceEqual(snapshot)).IsTrue()
            .Because("non-checksum phases must not modify any bytes in the frame");
    }

    #endregion

    #region HeaderSize

    /// <summary>The layer reports the fixed 8-byte ICMPv4 header size.</summary>
    [Test]
    public async Task HeaderSizeIs8()
    {
        IcmpV4TimeExceededLayer layer = new();

        await Assert.That(layer.HeaderSize).IsEqualTo(8);
    }

    #endregion
}
