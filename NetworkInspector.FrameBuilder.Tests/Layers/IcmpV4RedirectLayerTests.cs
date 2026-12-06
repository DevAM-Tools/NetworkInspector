// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Tests for <see cref="IcmpV4RedirectLayer"/> — verifies Type=5, code values, and that the
/// Gateway Internet Address is serialized correctly in bytes 4–7 of the ICMP header.
/// </summary>
internal sealed class IcmpV4RedirectLayerTests
{
    #region Header fixture

    /// <summary>Gateway address 192.168.1.1 that most tests pass to the layer.</summary>
    private static readonly IPv4Address _Gateway = new(0xC0A80101); // 192.168.1.1

    /// <summary>Writes the header of <paramref name="layer"/> into a new buffer of exactly its header size.</summary>
    /// <param name="layer">Layer under test.</param>
    /// <returns>The 8 header bytes; the checksum stays zero because no post-fix runs.</returns>
    private static byte[] _WriteHeader(IcmpV4RedirectLayer layer)
    {
        byte[] buf = new byte[layer.HeaderSize];
        layer.WriteHeader(buf.AsSpan());
        return buf;
    }

    #endregion

    #region Header layout

    /// <summary>A redirect layer writes ICMP type 5 (Redirect) into byte 0.</summary>
    [Test]
    public async Task WriteHeaderTypeByteIsAlways5()
    {
        // RFC 792: Redirect is ICMP type 5.
        IcmpV4RedirectLayer layer = new(_Gateway);
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[0]).IsEqualTo((byte)5);
    }

    /// <summary>A layer built without a code writes <see cref="IcmpV4RedirectLayer.CodeRedirectForHost"/> into byte
    /// 1.</summary>
    [Test]
    public async Task WriteHeaderDefaultCodeIsRedirectForHost()
    {
        // The default code is CodeRedirectForHost (1).
        IcmpV4RedirectLayer layer = new(_Gateway);
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[1]).IsEqualTo(IcmpV4RedirectLayer.CodeRedirectForHost);
    }

    /// <summary>Each named code constant has its RFC 792 value and is written verbatim into byte 1.</summary>
    /// <param name="code">Code constant passed to the constructor.</param>
    /// <param name="expectedValue">RFC 792 numeric value of that code.</param>
    [Test]
    [Arguments(IcmpV4RedirectLayer.CodeRedirectForNetwork, 0)]
    [Arguments(IcmpV4RedirectLayer.CodeRedirectForHost, 1)]
    [Arguments(IcmpV4RedirectLayer.CodeRedirectForTosNetwork, 2)]
    [Arguments(IcmpV4RedirectLayer.CodeRedirectForTosHost, 3)]
    public async Task WriteHeaderAllCodesStoredInByteOne(byte code, int expectedValue)
    {
        // Each named code constant must equal its documented numeric value and be written to byte 1.
        IcmpV4RedirectLayer layer = new(_Gateway, code);
        byte[] buf = _WriteHeader(layer);

        await Assert.That((int)buf[1]).IsEqualTo(expectedValue)
            .Because(Invariant($"code byte must be {expectedValue} for constant value {code}"));
    }

    #endregion

    #region Gateway Internet Address in bytes 4–7

    /// <summary>Bytes 4–7 read as a big-endian word equal the raw value of the gateway address.</summary>
    [Test]
    public async Task WriteHeaderGatewayAddressWrittenBigEndianAtBytes4To7()
    {
        // The gateway address occupies bytes 4–7 in big-endian (network) byte order,
        // identical to IPv4Address.RawValue which is already stored as big-endian uint.
        IcmpV4RedirectLayer layer = new(_Gateway);
        byte[] buf = _WriteHeader(layer);

        uint rawValue = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(4, 4));
        await Assert.That(rawValue).IsEqualTo(_Gateway.RawValue)
            .Because("gateway address must be the raw IPv4 value written big-endian to bytes 4–7");
    }

    /// <summary>Gateway 192.168.1.1 appears as the octets C0 A8 01 01 in bytes 4–7.</summary>
    [Test]
    public async Task WriteHeaderGatewayAddressOctetsMatchExpectedBytes()
    {
        // Cross-check byte-by-byte: 192.168.1.1 = 0xC0 0xA8 0x01 0x01.
        IcmpV4RedirectLayer layer = new(new IPv4Address(0xC0A80101));
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[4]).IsEqualTo((byte)0xC0);
        await Assert.That(buf[5]).IsEqualTo((byte)0xA8);
        await Assert.That(buf[6]).IsEqualTo((byte)0x01);
        await Assert.That(buf[7]).IsEqualTo((byte)0x01);
    }

    /// <summary>Gateway 0.0.0.0 writes four zero bytes into bytes 4–7.</summary>
    [Test]
    public async Task WriteHeaderGatewayAddressZeroAllGatewayBytesAreZero()
    {
        // A zero gateway address (0.0.0.0) must produce all-zero bytes 4–7.
        IcmpV4RedirectLayer layer = new(new IPv4Address(0));
        byte[] buf = _WriteHeader(layer);

        await Assert.That(buf[4]).IsEqualTo((byte)0);
        await Assert.That(buf[5]).IsEqualTo((byte)0);
        await Assert.That(buf[6]).IsEqualTo((byte)0);
        await Assert.That(buf[7]).IsEqualTo((byte)0);
    }

    #endregion

    #region HeaderSize

    /// <summary>The layer reports the fixed 8-byte ICMPv4 header size.</summary>
    [Test]
    public async Task HeaderSizeIs8()
    {
        IcmpV4RedirectLayer layer = new(_Gateway);

        await Assert.That(layer.HeaderSize).IsEqualTo(8);
    }

    #endregion
}
