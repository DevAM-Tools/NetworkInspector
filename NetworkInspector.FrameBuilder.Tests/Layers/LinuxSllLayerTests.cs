// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="LinuxSllLayer"/> — verifies that the 16-byte SLL header is written
/// correctly for all address-length variants (0, 6, 8; &gt;8 is rejected), that an explicit
/// hardware address length is written verbatim, and that EtherType patching respects the auto vs.
/// explicit flag.
/// </summary>
internal sealed class LinuxSllLayerTests
{
    #region HeaderSize

    /// <summary>A default SLL layer reports the fixed 16-byte header size.</summary>
    [Test]
    public async Task HeaderSizeIsAlways16()
    {
        LinuxSllLayer layer = new();

        await Assert.That(layer.HeaderSize).IsEqualTo(16);
    }

    #endregion

    #region srcAddress length range and zero-padding

    /// <summary>An empty source address writes HaLen 0 at bytes 4–5 and eight zero address bytes at 6–13.</summary>
    [Test]
    public async Task WriteHeaderEmptyAddressHaLenIsZeroAndAddressBytesAreAllZero()
    {
        // A zero-length address span must produce HaLen=0 and all 8 address bytes zeroed.
        LinuxSllLayer layer = new(srcAddress: ReadOnlySpan<byte>.Empty);
        byte[] buf = new byte[16];

        layer.WriteHeader(buf.AsSpan());

        ushort haLen = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(4, 2));
        await Assert.That(haLen).IsEqualTo((ushort)0);
        await Assert.That(buf.Skip(6).Take(8).All(static b => b == 0)).IsTrue()
            .Because("all address slots must be zero-padded when srcAddress is empty");
    }

    /// <summary>A 6-byte MAC writes HaLen 6, the address at bytes 6–11 and zero padding at 12–13.</summary>
    [Test]
    public async Task WriteHeaderSixByteAddressHaLenIsSixAndFirstSixBytesMatch()
    {
        // Standard Ethernet MAC (6 bytes) — HaLen=6, bytes 6–11 carry the address,
        // bytes 12–13 must remain zero.
        byte[] addr = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66];
        LinuxSllLayer layer = new(srcAddress: addr);
        byte[] buf = new byte[16];

        layer.WriteHeader(buf.AsSpan());

        ushort haLen = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(4, 2));
        await Assert.That(haLen).IsEqualTo((ushort)6);
        await Assert.That(buf[6]).IsEqualTo(addr[0]);
        await Assert.That(buf[7]).IsEqualTo(addr[1]);
        await Assert.That(buf[8]).IsEqualTo(addr[2]);
        await Assert.That(buf[9]).IsEqualTo(addr[3]);
        await Assert.That(buf[10]).IsEqualTo(addr[4]);
        await Assert.That(buf[11]).IsEqualTo(addr[5]);
        await Assert.That(buf[12]).IsEqualTo((byte)0).Because("unused address slot must be zero");
        await Assert.That(buf[13]).IsEqualTo((byte)0).Because("unused address slot must be zero");
    }

    /// <summary>An 8-byte address writes HaLen 8 and fills all eight address bytes verbatim.</summary>
    [Test]
    public async Task WriteHeaderEightByteAddressAllEightBytesWritten()
    {
        // An 8-byte address fills all available address slots; HaLen=8.
        byte[] addr = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];
        LinuxSllLayer layer = new(srcAddress: addr);
        byte[] buf = new byte[16];

        layer.WriteHeader(buf.AsSpan());

        ushort haLen = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(4, 2));
        await Assert.That(haLen).IsEqualTo((ushort)8);
        await Assert.That(buf.Skip(6).Take(8).SequenceEqual(addr)).IsTrue()
            .Because("all 8 address bytes must be copied verbatim");
    }

    /// <summary>A 9-byte address throws <see cref="ArgumentOutOfRangeException"/> naming <c>srcAddress</c> instead of
    /// truncating.</summary>
    [Test]
    public async Task ConstructorNineByteAddressThrowsNamingSrcAddress()
    {
        // sll_addr holds 8 bytes; a longer address is rejected instead of truncated.
        byte[] addr = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09];

        ArgumentOutOfRangeException? error = await Assert.That(() => new LinuxSllLayer(srcAddress: addr))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("srcAddress");
    }

    #endregion

    #region Hardware address length override

    /// <summary>A hardware address length of 20 (IP over InfiniBand) is written as HaLen while the 8 stored bytes stay
    /// verbatim.</summary>
    [Test]
    public async Task WriteHeaderHardwareAddressLengthWritesHaLenVerbatimWithEightStoredBytes()
    {
        // IP over InfiniBand: halen 20, sll_addr carries the first 8 of the 20 address bytes.
        byte[] addr = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];
        LinuxSllLayer layer = new(srcAddress: addr, hardwareAddressLength: 20);
        byte[] buf = new byte[16];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(4, 2))).IsEqualTo((ushort)20);
        await Assert.That(buf.Skip(6).Take(8).SequenceEqual(addr)).IsTrue();
    }

    /// <summary>A hardware address length of <see cref="ushort.MaxValue"/> is written verbatim into the 16-bit HaLen
    /// field.</summary>
    [Test]
    public async Task WriteHeaderHardwareAddressLengthMaximumWritesUInt16MaxValue()
    {
        // sll_halen is a 16-bit field, so every ushort value is representable.
        LinuxSllLayer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, hardwareAddressLength: ushort.MaxValue);
        byte[] buf = new byte[16];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(4, 2))).IsEqualTo(ushort.MaxValue);
    }

    #endregion

    #region EtherType — explicit vs auto

    /// <summary>A pinned EtherType 0x0800 is written into bytes 14–15 by <c>WriteHeader</c>.</summary>
    [Test]
    public async Task WriteHeaderExplicitEtherTypeWrittenAtOffset14()
    {
        // An explicit EtherType must appear in bytes 14–15 immediately after WriteHeader.
        LinuxSllLayer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, etherType: FB.Auto.Explicit((ushort)0x0800));
        byte[] buf = new byte[16];

        layer.WriteHeader(buf.AsSpan());

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(14, 2));
        await Assert.That(etherType).IsEqualTo((ushort)0x0800);
    }

    /// <summary>With an auto EtherType, <c>PatchNextProtocol</c> writes the inner value 0x86DD into bytes
    /// 14–15.</summary>
    [Test]
    public async Task PatchNextProtocolAutoEtherTypeWritesValueAtOffset14()
    {
        // When EtherType is auto, PatchNextProtocol must write the supplied value at frame[myOffset+14].
        LinuxSllLayer layer = new(); // default: auto EtherType
        byte[] frame = new byte[32];

        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x86DD); // IPv6

        ushort patched = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14, 2));
        await Assert.That(patched).IsEqualTo((ushort)0x86DD);
    }

    /// <summary>With a pinned EtherType 0x0800, <c>PatchNextProtocol</c> leaves bytes 14–15 unchanged.</summary>
    [Test]
    public async Task PatchNextProtocolExplicitEtherTypeDoesNotOverwrite()
    {
        // An explicit EtherType must not be overwritten by PatchNextProtocol; the outer layer
        // may call this unconditionally and the SLL layer is responsible for ignoring the patch.
        LinuxSllLayer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, etherType: FB.Auto.Explicit((ushort)0x0800));
        byte[] frame = new byte[32];

        layer.WriteHeader(frame.AsSpan());
        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x86DD);

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14, 2));
        await Assert.That(etherType).IsEqualTo((ushort)0x0800)
            .Because("explicit EtherType must never be patched over");
    }

    #endregion
}
