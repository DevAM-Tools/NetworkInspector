// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>Tests cross-platform interface discovery, correlation, sanitization, and <c>live.maxInterfaces</c>
/// enforcement.</summary>
public sealed class InterfaceDiscoveryTests
{
    #region Helpers

    /// <summary>Deterministic in-memory <see cref="IOsNetworkInterfaceProvider"/> test double.</summary>
    private sealed class FakeOsProvider(IReadOnlyList<OsAdapterSnapshot> adapters) : IOsNetworkInterfaceProvider
    {
        /// <inheritdoc/>
        public IReadOnlyList<OsAdapterSnapshot> GetAdapters() => adapters;
    }

    #endregion

    #region Discovery and correlation

    [Test, Property("Card", "TEST-LIVE-DISCOVER")]
    public async Task TryListHandlesZeroOneAndMultipleCorrelatedInterfacesAndSanitizesControlChars()
    {
        // 0 interfaces: returns true with empty list.
        using FakePcapNative emptyNative = new();
        FakeOsProvider emptyOs = new([]);
        bool emptyOk = InterfaceDiscovery.TryList(
            emptyNative, emptyOs, new(), out IReadOnlyList<LiveInterfaceInfo>? emptyList,
                out LiveCaptureError? emptyErr);
        await Assert.That(emptyOk).IsTrue();
        await Assert.That(emptyErr).IsNull();
        await Assert.That(emptyList!.Count).IsEqualTo(0);

        // 1 interface (loopback).
        using FakePcapNative singleNative = new();
        singleNative.Devices.Add(new NativePcapDevice(
            "lo",
            "Loopback",
            InterfaceDiscovery.PcapIfLoopback | InterfaceDiscovery.PcapIfUp,
            [new NativePcapAddress("127.0.0.1", null)]));
        bool singleOk = InterfaceDiscovery.TryList(
            singleNative, emptyOs, new(), out IReadOnlyList<LiveInterfaceInfo>? singleList,
                out LiveCaptureError? singleErr);
        await Assert.That(singleOk).IsTrue();
        await Assert.That(singleErr).IsNull();
        await Assert.That(singleList!.Count).IsEqualTo(1);
        await Assert.That(singleList[0].IsLoopback).IsTrue();
        await Assert.That(singleList[0].IsUp).IsTrue();
        await Assert.That(singleList[0].Selector).IsEqualTo("lo");

        // 2 interfaces: Windows NPF GUID correlated with OS friendly name containing CRLF + Linux eth0 without OS
        // match.
        MacAddress expectedMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);
        using FakePcapNative multiNative = new();
        multiNative.Devices.Add(new NativePcapDevice(
            @"\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}",
            "Raw\tDesc\u001b[31m",
            InterfaceDiscovery.PcapIfUp,
            [new NativePcapAddress("192.168.1.10", null)]));
        multiNative.Devices.Add(new NativePcapDevice(
            "eth0",
            null,
            InterfaceDiscovery.PcapIfUp,
            [new NativePcapAddress("10.0.0.5", [0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF])]));

        FakeOsProvider osProvider = new([
            new OsAdapterSnapshot(
                "{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}",
                "Wi-Fi\r\nAdapter",
                "Intel\r\nWi-Fi 6",
                expectedMac,
                ["192.168.1.10", "fe80::1"],
                false,
                true,
                1_000_000_000),
        ]);

        bool multiOk = InterfaceDiscovery.TryList(
            multiNative, osProvider, new(), out IReadOnlyList<LiveInterfaceInfo>? multiList,
                out LiveCaptureError? multiErr);
        await Assert.That(multiOk).IsTrue();
        await Assert.That(multiErr).IsNull();
        await Assert.That(multiList!.Count).IsEqualTo(2);

        LiveInterfaceInfo win = multiList[0];
        await Assert.That(win.DeviceName).IsEqualTo(@"\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}");
        await Assert.That(win.Selector).IsEqualTo("4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F");
        await Assert.That(win.Selector.Contains('{') || win.Selector.Contains('}')).IsFalse();
        await Assert.That(win.UiName).IsEqualTo("Wi-Fi  Adapter");
        await Assert.That(win.Description).IsEqualTo("Intel  Wi-Fi 6");
        await Assert.That(win.MacAddress).IsEqualTo(expectedMac);
        await Assert.That(win.Addresses.Count).IsEqualTo(2);
        await Assert.That(win.Addresses[0]).IsEqualTo("192.168.1.10");
        await Assert.That(win.Addresses[1]).IsEqualTo("fe80::1");
        await Assert.That(win.IsUp).IsTrue();
        await Assert.That(win.IsLoopback).IsFalse();
        await Assert.That(win.SpeedBitsPerSecond).IsEqualTo(1_000_000_000UL);

        LiveInterfaceInfo linux = multiList[1];
        await Assert.That(linux.DeviceName).IsEqualTo("eth0");
        await Assert.That(linux.Selector).IsEqualTo("eth0");
        await Assert.That(linux.UiName).IsEqualTo("eth0");
        await Assert.That(linux.MacAddress).IsEqualTo(MacAddress.FromBytes([0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]));
    }

    [Test]
    public async Task TryListCorrelatesByIpAndFallsBackOnControlOnlyNames()
    {
        using FakePcapNative native = new();
        native.Devices.Add(new NativePcapDevice("\u0007\r\n", "\u001b[31m", 0, []));
        native.Devices.Add(new NativePcapDevice(
            "custom0",
            null,
            InterfaceDiscovery.PcapIfUp,
            [new NativePcapAddress("198.51.100.4", null)]));

        FakeOsProvider osProvider = new([
            new OsAdapterSnapshot("id-1", "Lab Uplink", "10G NIC", null, ["198.51.100.4"], false, true, null),
        ]);

        bool ok = InterfaceDiscovery.TryList(
            native, osProvider, new(), out IReadOnlyList<LiveInterfaceInfo>? list, out LiveCaptureError? err);
        await Assert.That(ok).IsTrue();
        await Assert.That(err).IsNull();
        await Assert.That(list!.Count).IsEqualTo(2);
        await Assert.That(list[0].UiName).IsEqualTo("Interface 0");
        await Assert.That(list[1].UiName).IsEqualTo("Lab Uplink");
    }

    #endregion

    #region MaxInterfaces limit enforcement

    [Test, Property("Card", "TEST-LIVE-LIMITS")]
    public async Task TryListEnforcesMaxInterfacesAtLimitAboveLimitAndOff()
    {
        using FakePcapNative native = new();
        for (int i = 0; i < 5; i++)
        {
            native.Devices.Add(new NativePcapDevice(Invariant($"eth{i}"), null, InterfaceDiscovery.PcapIfUp, []));
        }

        FakeOsProvider osProvider = new([]);

        // At limit (5): succeeds.
        LiveSourceOptions atLimit = new() { MaxInterfaces = LimitValue.Of(5) };
        bool atOk = InterfaceDiscovery.TryList(
            native, osProvider, atLimit, out IReadOnlyList<LiveInterfaceInfo>? atList, out LiveCaptureError? atErr);
        await Assert.That(atOk).IsTrue();
        await Assert.That(atErr).IsNull();
        await Assert.That(atList!.Count).IsEqualTo(5);

        // Limit + 1 (limit = 4, 5 devices): refuses cleanly with HitMessage naming live.maxInterfaces.
        LiveSourceOptions below = new() { MaxInterfaces = LimitValue.Of(4) };
        bool overOk = InterfaceDiscovery.TryList(
            native, osProvider, below, out IReadOnlyList<LiveInterfaceInfo>? overList, out LiveCaptureError? overErr);
        await Assert.That(overOk).IsFalse();
        await Assert.That(overList).IsNull();
        await Assert.That(overErr).IsNotNull();
        await Assert.That(overErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.LimitExceeded);
        await Assert.That(overErr.Value.Message).Contains("live.maxInterfaces");
        await Assert.That(overErr.Value.Message).Contains("ni settings set");

        // LimitValue.Off disables cap even past default 4,096 adapters.
        using FakePcapNative hugeNative = new();
        for (int i = 0; i < 4_100; i++)
        {
            hugeNative.Devices.Add(new NativePcapDevice(Invariant($"veth{i}"), null, 0, []));
        }

        LiveSourceOptions offOpts = new() { MaxInterfaces = LimitValue.Off };
        bool offOk = InterfaceDiscovery.TryList(
            hugeNative, osProvider, offOpts, out IReadOnlyList<LiveInterfaceInfo>? offList,
                out LiveCaptureError? offErr);
        await Assert.That(offOk).IsTrue();
        await Assert.That(offErr).IsNull();
        await Assert.That(offList!.Count).IsEqualTo(4_100);
    }

    /// <summary>Verifies bounded BSD/macOS <c>sockaddr_dl</c> MAC extraction accepts valid layouts and rejects
    /// truncated <c>sdl_len</c> buffers.</summary>
    [Test]
    public async Task TryExtractMacOsLinkMacValidatesSockaddrDlLengthBounds()
    {
        // Valid macOS sockaddr_dl for "en0" (sdl_nlen = 3, sdl_alen = 6, required = 8 + 3 + 6 = 17 bytes).
        byte[] valid = new byte[20];
        valid[0] = 17;
        valid[1] = 18;
        valid[5] = 3;
        valid[6] = 6;
        valid[8] = (byte)'e';
        valid[9] = (byte)'n';
        valid[10] = (byte)'0';
        valid[11] = 0xAA;
        valid[12] = 0xBB;
        valid[13] = 0xCC;
        valid[14] = 0xDD;
        valid[15] = 0xEE;
        valid[16] = 0xFF;

        bool validOk = LibPcapNative.TryExtractMacOsLinkMac(valid, out byte[]? validMac);
        await Assert.That(validOk).IsTrue();
        await Assert.That(validMac).IsNotNull();
        await Assert.That(validMac!.AsSpan().SequenceEqual(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF })).IsTrue();

        // Truncated sdl_len (16 < 17) must fail closed rather than reading past the struct.
        byte[] truncatedLen = (byte[])valid.Clone();
        truncatedLen[0] = 16;
        await Assert.That(LibPcapNative.TryExtractMacOsLinkMac(truncatedLen, out byte[]? truncMac)).IsFalse();
        await Assert.That(truncMac).IsNull();

        // Buffer shorter than sdl_len (16 bytes slice while sdl_len = 17) fails closed.
        await Assert.That(LibPcapNative.TryExtractMacOsLinkMac(valid.AsSpan(0, 16), out _)).IsFalse();

        // Non-6-byte hardware address (sdl_alen = 4) and sub-header spans (< 8 bytes) fail closed.
        byte[] nonEthernet = (byte[])valid.Clone();
        nonEthernet[6] = 4;
        await Assert.That(LibPcapNative.TryExtractMacOsLinkMac(nonEthernet, out _)).IsFalse();
        await Assert.That(LibPcapNative.TryExtractMacOsLinkMac(valid.AsSpan(0, 7), out _)).IsFalse();
    }

    #endregion
}
