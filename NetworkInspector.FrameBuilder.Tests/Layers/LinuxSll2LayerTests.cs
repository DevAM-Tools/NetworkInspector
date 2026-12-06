// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="LinuxSll2Layer"/> — verifies that the 20-byte SLL2 header is written
/// correctly for all address-length variants (0, 6, 8; &gt;8 is rejected), that an explicit hardware
/// address length is written verbatim within its one-byte range, that the interface index is
/// serialized at the correct offset, and that EtherType patching respects the auto vs. explicit flag.
/// </summary>
internal sealed class LinuxSll2LayerTests
{
    #region HeaderSize

    /// <summary>A default SLL2 layer reports the fixed 20-byte header size.</summary>
    [Test]
    public async Task HeaderSizeIsAlways20()
    {
        LinuxSll2Layer layer = new();

        await Assert.That(layer.HeaderSize).IsEqualTo(20);
    }

    #endregion

    #region srcAddress length range and zero-padding

    /// <summary>An empty source address writes HaLen 0 at byte 11 and eight zero address bytes at 12–19.</summary>
    [Test]
    public async Task WriteHeaderEmptyAddressHaLenIsZeroAndAddressBytesAreAllZero()
    {
        // A zero-length address span must produce HaLen=0 at byte 11 and zero all 8 address bytes.
        LinuxSll2Layer layer = new(srcAddress: ReadOnlySpan<byte>.Empty);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[11]).IsEqualTo((byte)0).Because("HaLen (byte 11) must be 0");
        await Assert.That(buf.Skip(12).Take(8).All(static b => b == 0)).IsTrue()
            .Because("all address slots must be zero-padded when srcAddress is empty");
    }

    /// <summary>A 6-byte MAC writes HaLen 6, the address at bytes 12–17 and zero padding at 18–19.</summary>
    [Test]
    public async Task WriteHeaderSixByteAddressHaLenIsSixAndFirstSixBytesMatch()
    {
        // Standard Ethernet MAC (6 bytes) — HaLen=6, bytes 12–17 carry the address,
        // bytes 18–19 must remain zero.
        byte[] addr = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66];
        LinuxSll2Layer layer = new(srcAddress: addr);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[11]).IsEqualTo((byte)6);
        await Assert.That(buf[12]).IsEqualTo(addr[0]);
        await Assert.That(buf[13]).IsEqualTo(addr[1]);
        await Assert.That(buf[14]).IsEqualTo(addr[2]);
        await Assert.That(buf[15]).IsEqualTo(addr[3]);
        await Assert.That(buf[16]).IsEqualTo(addr[4]);
        await Assert.That(buf[17]).IsEqualTo(addr[5]);
        await Assert.That(buf[18]).IsEqualTo((byte)0).Because("unused address slot must be zero");
        await Assert.That(buf[19]).IsEqualTo((byte)0).Because("unused address slot must be zero");
    }

    /// <summary>An 8-byte address writes HaLen 8 and fills all eight address bytes verbatim.</summary>
    [Test]
    public async Task WriteHeaderEightByteAddressAllEightBytesWritten()
    {
        // An 8-byte address fills all available address slots; HaLen=8.
        byte[] addr = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];
        LinuxSll2Layer layer = new(srcAddress: addr);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[11]).IsEqualTo((byte)8);
        await Assert.That(buf.Skip(12).Take(8).SequenceEqual(addr)).IsTrue()
            .Because("all 8 address bytes must be copied verbatim");
    }

    /// <summary>A 9-byte address throws <see cref="ArgumentOutOfRangeException"/> naming <c>srcAddress</c> instead of
    /// truncating.</summary>
    [Test]
    public async Task ConstructorNineByteAddressThrowsNamingSrcAddress()
    {
        // sll2_addr holds 8 bytes; a longer address is rejected instead of truncated.
        byte[] addr = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09];

        ArgumentOutOfRangeException? error = await Assert.That(() => new LinuxSll2Layer(srcAddress: addr))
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
        // IP over InfiniBand: halen 20, sll2_addr carries the first 8 of the 20 address bytes.
        byte[] addr = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];
        LinuxSll2Layer layer = new(srcAddress: addr, hardwareAddressLength: 20);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[11]).IsEqualTo((byte)20);
        await Assert.That(buf.Skip(12).Take(8).SequenceEqual(addr)).IsTrue();
    }

    /// <summary>A hardware address length of 255, the one-byte maximum, is written as HaLen 255.</summary>
    [Test]
    public async Task WriteHeaderHardwareAddressLength255IsTheLargestAccepted()
    {
        // sll2_halen is one byte: 255 is written, 256 is rejected.
        LinuxSll2Layer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, hardwareAddressLength: 255);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[11]).IsEqualTo((byte)255);
    }

    /// <summary>A hardware address length of 256 throws <see cref="ArgumentOutOfRangeException"/> naming
    /// <c>hardwareAddressLength</c>.</summary>
    [Test]
    public async Task ConstructorHardwareAddressLength256ThrowsNamingHardwareAddressLength()
    {
        ArgumentOutOfRangeException? error = await Assert.That(
            () => new LinuxSll2Layer(srcAddress: ReadOnlySpan<byte>.Empty, hardwareAddressLength: 256))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("hardwareAddressLength");
    }

    #endregion

    #region Interface index serialization

    /// <summary>Interface index 42 is written big-endian into bytes 4–7.</summary>
    [Test]
    public async Task WriteHeaderIfIndexWrittenBigEndianAtOffset4()
    {
        // Interface index occupies bytes 4–7 in big-endian order.
        LinuxSll2Layer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, ifIndex: 42);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        uint ifIndex = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(4, 4));
        await Assert.That(ifIndex).IsEqualTo(42u);
    }

    /// <summary>Interface index <see cref="uint.MaxValue"/> reads back unchanged from bytes 4–7.</summary>
    [Test]
    public async Task WriteHeaderIfIndexMaxValueSerializedCorrectly()
    {
        // Verify big-endian encoding at the boundary of uint.MaxValue.
        LinuxSll2Layer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, ifIndex: uint.MaxValue);
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        uint ifIndex = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(4, 4));
        await Assert.That(ifIndex).IsEqualTo(uint.MaxValue);
    }

    #endregion

    #region EtherType — explicit vs auto

    /// <summary>A pinned EtherType 0x0800 is written into bytes 0–1 by <c>WriteHeader</c>.</summary>
    [Test]
    public async Task WriteHeaderExplicitEtherTypeWrittenAtOffset0()
    {
        // SLL2 places EtherType at bytes 0–1; an explicit value must appear there after WriteHeader.
        LinuxSll2Layer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, etherType: FB.Auto.Explicit((ushort)0x0800));
        byte[] buf = new byte[20];

        layer.WriteHeader(buf.AsSpan());

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(0, 2));
        await Assert.That(etherType).IsEqualTo((ushort)0x0800);
    }

    /// <summary>With an auto EtherType, <c>PatchNextProtocol</c> writes the inner value 0x86DD into bytes
    /// 0–1.</summary>
    [Test]
    public async Task PatchNextProtocolAutoEtherTypeWritesValueAtOffset0()
    {
        // When EtherType is auto, PatchNextProtocol must write the supplied value at frame[myOffset+0].
        LinuxSll2Layer layer = new(); // default: auto EtherType
        byte[] frame = new byte[32];

        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x86DD);

        ushort patched = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(0, 2));
        await Assert.That(patched).IsEqualTo((ushort)0x86DD);
    }

    /// <summary>With a pinned EtherType 0x0800, <c>PatchNextProtocol</c> leaves bytes 0–1 unchanged.</summary>
    [Test]
    public async Task PatchNextProtocolExplicitEtherTypeDoesNotOverwrite()
    {
        // An explicit EtherType must not be overwritten by PatchNextProtocol.
        LinuxSll2Layer layer = new(srcAddress: ReadOnlySpan<byte>.Empty, etherType: FB.Auto.Explicit((ushort)0x0800));
        byte[] frame = new byte[32];

        layer.WriteHeader(frame.AsSpan());
        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x86DD);

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(0, 2));
        await Assert.That(etherType).IsEqualTo((ushort)0x0800)
            .Because("explicit EtherType must never be patched over");
    }

    #endregion
}
