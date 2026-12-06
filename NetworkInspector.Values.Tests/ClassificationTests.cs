// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// The classification of addresses and identifiers: the I/G and U/L bits of MAC addresses and EUI-64s, the IPv4 ranges,
/// and the IPv6 prefixes and groups. Each case sits on or next to a range edge.
/// </summary>
internal sealed class ClassificationTests
{
    #region MAC address and EUI-64

    [Test, Property("Card", "TEST-VALUES-MAC-CLASS")]
    [Arguments("FF:FF:FF:FF:FF:FF", true, true, true)]
    [Arguments("01:00:5E:00:00:01", false, true, false)]
    [Arguments("02:00:00:00:00:01", false, false, true)]
    [Arguments("00:1A:2B:3C:4D:5E", false, false, false)]
    public async Task TheMacBitsOfTheFirstByteTellBroadcastGroupAndLocal(string text, bool broadcast, bool group,
        bool local)
    {
        bool parsed = MacAddress.TryParse(text, out MacAddress mac);

        await Assert.That(parsed).IsTrue();
        await Assert.That(mac.IsBroadcast).IsEqualTo(broadcast);
        await Assert.That(mac.IsMulticast).IsEqualTo(group);
        await Assert.That(mac.IsUnicast).IsEqualTo(!group);
        await Assert.That(mac.IsLocal).IsEqualTo(local);
        await Assert.That(mac.IsGlobal).IsEqualTo(!local);
    }

    [Test, Property("Card", "TEST-VALUES-EUI64-CLASS")]
    [Arguments("01:00:00:00:00:00:00:00", true, false)]
    [Arguments("02:00:00:00:00:00:00:01", false, true)]
    public async Task TheEui64BitsOfTheFirstByteTellGroupAndLocal(string text, bool group, bool local)
    {
        bool parsed = Eui64.TryParse(text, out Eui64 eui);

        await Assert.That(parsed).IsTrue();
        await Assert.That(eui.IsMulticast).IsEqualTo(group);
        await Assert.That(eui.IsUnicast).IsEqualTo(!group);
        await Assert.That(eui.IsLocal).IsEqualTo(local);
        await Assert.That(eui.IsGlobal).IsEqualTo(!local);
    }

    #endregion

    #region IPv4

    [Test, Property("Card", "TEST-VALUES-IPV4-CLASS")]
    [Arguments("172.31.255.255", "private")]
    [Arguments("10.255.255.255", "private")]
    [Arguments("192.168.0.0", "private")]
    [Arguments("172.32.0.0", "none")]
    [Arguments("127.255.255.255", "loopback")]
    [Arguments("239.255.255.255", "multicast")]
    [Arguments("240.0.0.0", "none")]
    [Arguments("169.254.0.0", "link-local")]
    [Arguments("255.255.255.255", "broadcast")]
    public async Task EachIpv4RangeEdgeFallsIntoItsClass(string text, string expected)
    {
        bool parsed = IPv4Address.TryParse(text, out IPv4Address address);

        await Assert.That(parsed).IsTrue();
        await Assert.That(address.IsPrivate).IsEqualTo(expected == "private");
        await Assert.That(address.IsLoopback).IsEqualTo(expected == "loopback");
        await Assert.That(address.IsMulticast).IsEqualTo(expected == "multicast");
        await Assert.That(address.IsLinkLocal).IsEqualTo(expected == "link-local");
        await Assert.That(address.IsBroadcast).IsEqualTo(expected == "broadcast");
    }

    #endregion

    #region IPv6

    [Test, Property("Card", "TEST-VALUES-IPV6-CLASS")]
    [Arguments("::1", "loopback")]
    [Arguments("::", "unspecified")]
    [Arguments("ff02::1", "multicast")]
    [Arguments("fe80::1", "link-local")]
    [Arguments("febf::1", "link-local")]
    [Arguments("fec0::1", "none")]
    [Arguments("fd00::1", "unique-local")]
    [Arguments("fc00::1", "unique-local")]
    [Arguments("::ffff:c000:201", "mapped")]
    public async Task EachIpv6PrefixEdgeFallsIntoItsClass(string text, string expected)
    {
        bool parsed = IPv6Address.TryParse(text, out IPv6Address address);

        await Assert.That(parsed).IsTrue();
        await Assert.That(address.IsLoopback).IsEqualTo(expected == "loopback");
        await Assert.That(address.IsUnspecified).IsEqualTo(expected == "unspecified");
        await Assert.That(address.IsMulticast).IsEqualTo(expected == "multicast");
        await Assert.That(address.IsLinkLocal).IsEqualTo(expected == "link-local");
        await Assert.That(address.IsUniqueLocal).IsEqualTo(expected == "unique-local");
        await Assert.That(address.IsIPv4Mapped).IsEqualTo(expected == "mapped");
    }

    [Test, Property("Card", "TEST-VALUES-IPV6-CLASS")]
    public async Task TheGroupsOfAnIpv6AddressAreItsEightSixteenBitWords()
    {
        bool parsed = IPv6Address.TryParse("2001:db8::1", out IPv6Address address);
        ushort[] groups = new ushort[8];

        address.GetGroups(groups);

        await Assert.That(parsed).IsTrue();
        await Assert.That(groups.AsSpan().SequenceEqual(new ushort[] { 0x2001, 0x0DB8, 0, 0, 0, 0, 0, 1 })).IsTrue();
    }

    #endregion
}
