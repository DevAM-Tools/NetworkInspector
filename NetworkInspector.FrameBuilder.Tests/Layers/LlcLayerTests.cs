// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="LlcLayer"/> — covers both plain 3-byte LLC and the 8-byte SNAP
/// extension; verifies DSAP/SSAP/Control values, OUI byte layout, and EtherType patching.
/// </summary>
internal sealed class LlcLayerTests
{
    #region HeaderSize

    /// <summary>A plain LLC layer reports a 3-byte header (DSAP, SSAP, Control).</summary>
    [Test]
    public async Task HeaderSizePlainLlcIs3()
    {
        LlcLayer layer = new(dsap: 0x00, ssap: 0x00);

        await Assert.That(layer.HeaderSize).IsEqualTo(3);
    }

    /// <summary>A SNAP layer from <see cref="LlcLayer.CreateSnap"/> reports an 8-byte header (LLC + OUI +
    /// EtherType).</summary>
    [Test]
    public async Task HeaderSizeSnapLlcIs8()
    {
        LlcLayer layer = LlcLayer.CreateSnap();

        await Assert.That(layer.HeaderSize).IsEqualTo(8);
    }

    #endregion

    #region Plain LLC header layout

    /// <summary>DSAP, SSAP and Control are written into bytes 0, 1 and 2.</summary>
    [Test]
    public async Task WriteHeaderPlainLlcDsapSsapControlWrittenAtCorrectOffsets()
    {
        // Verify that the three LLC bytes are placed at the correct offsets.
        LlcLayer layer = new(dsap: 0xFE, ssap: 0xFE, control: 0x03);
        byte[] buf = new byte[3];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[0]).IsEqualTo((byte)0xFE).Because("byte 0 is DSAP");
        await Assert.That(buf[1]).IsEqualTo((byte)0xFE).Because("byte 1 is SSAP");
        await Assert.That(buf[2]).IsEqualTo((byte)0x03).Because("byte 2 is Control");
    }

    /// <summary>A control byte of 0xFF is written verbatim, not forced to 0x03.</summary>
    [Test]
    public async Task WriteHeaderPlainLlcCustomControlStoredVerbatim()
    {
        // The control byte must be stored verbatim, not forced to 0x03.
        LlcLayer layer = new(dsap: 0x00, ssap: 0x00, control: 0xFF);
        byte[] buf = new byte[3];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[2]).IsEqualTo((byte)0xFF);
    }

    #endregion

    #region SNAP LLC header layout

    /// <summary>A SNAP header writes <see cref="LlcLayer.SnapSap"/> as DSAP and SSAP and
    /// <see cref="LlcLayer.SnapControl"/> as Control.</summary>
    [Test]
    public async Task WriteHeaderSnapLlcDsapAndSsapAreSnapSap()
    {
        // SNAP frames always set DSAP=0xAA and SSAP=0xAA per IEEE 802.2.
        LlcLayer layer = LlcLayer.CreateSnap();
        byte[] buf = new byte[8];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[0]).IsEqualTo(LlcLayer.SnapSap).Because("DSAP must be SnapSap (0xAA)");
        await Assert.That(buf[1]).IsEqualTo(LlcLayer.SnapSap).Because("SSAP must be SnapSap (0xAA)");
        await Assert.That(buf[2]).IsEqualTo(LlcLayer.SnapControl).Because("Control must be SnapControl (0x03)");
    }

    /// <summary>OUI 0x00602C is written big-endian into bytes 3–5.</summary>
    [Test]
    public async Task WriteHeaderSnapLlcOuiWrittenBigEndianAtOffset3()
    {
        // OUI occupies bytes 3–5 in big-endian order.
        const uint oui = 0x00_60_2C; // example Cisco OUI
        LlcLayer layer = LlcLayer.CreateSnap(oui: oui);
        byte[] buf = new byte[8];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[3]).IsEqualTo((byte)0x00).Because("OUI byte 0 at offset 3");
        await Assert.That(buf[4]).IsEqualTo((byte)0x60).Because("OUI byte 1 at offset 4");
        await Assert.That(buf[5]).IsEqualTo((byte)0x2C).Because("OUI byte 2 at offset 5");
    }

    /// <summary>An OUI with a bit above bit 23 throws <see cref="ArgumentOutOfRangeException"/> naming <c>oui</c>
    /// instead of masking it.</summary>
    [Test]
    public async Task CreateSnapOuiAbove24BitsThrowsNamingOui()
    {
        // The OUI field is 3 bytes; a wider value is rejected instead of masked.
        const uint oui = 0x01_00_00_00; // smallest value with a bit above bit 23

        ArgumentOutOfRangeException? error = await Assert.That(() => LlcLayer.CreateSnap(oui: oui))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("oui");
    }

    /// <summary>The largest 24-bit OUI 0xFFFFFF is written as three 0xFF bytes at offsets 3–5.</summary>
    [Test]
    public async Task WriteHeaderSnapLlcMaximumOuiWrittenVerbatim()
    {
        // 0xFFFFFF is the largest OUI the 3-byte field holds.
        LlcLayer layer = LlcLayer.CreateSnap(oui: 0xFF_FF_FF);
        byte[] buf = new byte[8];

        layer.WriteHeader(buf.AsSpan());

        await Assert.That(buf[3]).IsEqualTo((byte)0xFF);
        await Assert.That(buf[4]).IsEqualTo((byte)0xFF);
        await Assert.That(buf[5]).IsEqualTo((byte)0xFF);
    }

    /// <summary>A pinned EtherType 0x0800 is written into bytes 6–7 of the SNAP header by <c>WriteHeader</c>.</summary>
    [Test]
    public async Task WriteHeaderSnapLlcExplicitEtherTypeWrittenAtOffset6()
    {
        // An explicit EtherType must appear in bytes 6–7 after WriteHeader.
        LlcLayer layer = LlcLayer.CreateSnap(etherType: FB.Auto.Explicit((ushort)0x0800));
        byte[] buf = new byte[8];

        layer.WriteHeader(buf.AsSpan());

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(6, 2));
        await Assert.That(etherType).IsEqualTo((ushort)0x0800);
    }

    #endregion

    #region EtherType patching

    /// <summary>With an auto EtherType, <c>PatchNextProtocol</c> on a SNAP layer writes the inner value into bytes
    /// 6–7.</summary>
    [Test]
    public async Task PatchNextProtocolSnapAutoEtherTypePatchesOffset6InFrame()
    {
        // Auto EtherType in SNAP mode — PatchNextProtocol must write the inner-layer EtherType
        // at frame[myOffset + 6].
        LlcLayer layer = LlcLayer.CreateSnap(); // auto EtherType
        byte[] frame = new byte[32];

        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x0800);

        ushort patched = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(6, 2));
        await Assert.That(patched).IsEqualTo((ushort)0x0800);
    }

    /// <summary>With a pinned EtherType 0x0800, <c>PatchNextProtocol</c> leaves bytes 6–7 unchanged.</summary>
    [Test]
    public async Task PatchNextProtocolSnapExplicitEtherTypeDoesNotOverwrite()
    {
        // An explicit EtherType must not be patched over.
        LlcLayer layer = LlcLayer.CreateSnap(etherType: FB.Auto.Explicit((ushort)0x0800));
        byte[] frame = new byte[32];

        layer.WriteHeader(frame.AsSpan());
        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x86DD);

        ushort etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(6, 2));
        await Assert.That(etherType).IsEqualTo((ushort)0x0800)
            .Because("explicit EtherType must never be patched over");
    }

    /// <summary>A plain LLC layer has no EtherType field: <c>PatchNextProtocol</c> leaves the whole frame
    /// zero.</summary>
    [Test]
    public async Task PatchNextProtocolPlainLlcNeverPatches()
    {
        // Plain LLC has no EtherType field; PatchNextProtocol must be a no-op.
        LlcLayer layer = new(dsap: 0x00, ssap: 0x00);
        byte[] frame = new byte[32]; // all zeros initially

        layer.PatchNextProtocol(frame.AsSpan(), myOffset: 0, nextProtocol: 0x0800);

        // Frame should remain all zeros — no bytes written
        await Assert.That(frame.All(static b => b == 0)).IsTrue()
            .Because("plain LLC has no EtherType; PatchNextProtocol must not modify the frame");
    }

    #endregion
}
