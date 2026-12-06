// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// The parsers of the six value types: round trip of every written text, letter case, the grammar per type, and the
/// failure contract of the try-parse and the throwing parse members.
/// </summary>
internal sealed class ParsingTests
{
    #region Round trip and letter case

    [Test, Property("Card", "TEST-VALUES-PARSE-ROUNDTRIP")]
    public async Task EveryWrittenTextParsesBackToTheSameValue()
    {
        MacAddress mac = new(0xABCDEF012345UL);
        Eui64 eui = new(0xABCDEF0123456789UL);
        IPv6Address ipv6 = new(0xFE80ABCD_00000000UL, 0x0000_00EF_0000_0001UL);
        Uuid uuid = new(0xABCDEF0123456789UL, 0xFEDCBA9876543210UL);

        await _AssertParsesBack(mac, mac.Format(HexCase.Upper));
        await _AssertParsesBack(mac, mac.Format(HexCase.Lower));
        await _AssertParsesBack(eui, eui.Format(HexCase.Upper));
        await _AssertParsesBack(eui, eui.Format(HexCase.Lower));
        await _AssertParsesBack(ipv6, ipv6.Format(HexCase.Upper));
        await _AssertParsesBack(ipv6, ipv6.Format(HexCase.Lower));
        await _AssertParsesBack(uuid, uuid.Format(HexCase.Upper));
        await _AssertParsesBack(uuid, uuid.Format(HexCase.Lower));
        await _AssertParsesBack(new IPv4Address(0xC0A8010Au), new IPv4Address(0xC0A8010Au).Format());
        await _AssertParsesBack(new Timestamp(-1L), new Timestamp(-1L).Format());
        await _AssertParsesBack(new Timestamp(1_700_000_000_123_456_789L), new Timestamp(1_700_000_000_123_456_789L)
            .Format());
    }

    [Test, Property("Card", "TEST-VALUES-PARSE-CASE")]
    public async Task HexDigitsAndTheTimestampLettersParseInEitherCase()
    {
        bool macOk = MacAddress.TryParse("00:1a:2B:3c:4D:5e", out MacAddress mac);
        bool timeOk = Timestamp.TryParse("2023-11-14t22:13:20.000000000z", out Timestamp time);

        await Assert.That(macOk).IsTrue();
        await Assert.That(mac.RawValue).IsEqualTo(0x001A2B3C4D5EUL);
        await Assert.That(timeOk).IsTrue();
        await Assert.That(time).IsEqualTo(Timestamp.FromSecs(1_700_000_000L));
    }

    /// <summary>Asserts that <paramref name="text"/> parses to <paramref name="expected"/> through the span parse
    /// interface.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="expected">The value that wrote the text.</param>
    /// <param name="text">The written text.</param>
    /// <returns>A task that completes when every assertion has run.</returns>
    private static async Task _AssertParsesBack<T>(T expected, string text)
        where T : ISpanParsable<T>, IEquatable<T>
    {
        bool ok = T.TryParse(text.AsSpan(), null, out T? back);

        await Assert.That(ok).IsTrue();
        await Assert.That(expected.Equals(back)).IsTrue();
    }

    #endregion

    #region Grammar per type

    [Test, Property("Card", "TEST-VALUES-IPV4-PARSE")]
    [Arguments("0.0.0.0", 0u)]
    [Arguments("255.255.255.255", 0xFFFFFFFFu)]
    public async Task AnIpv4AddressOfFourOctetsParses(string text, uint expected)
    {
        bool ok = IPv4Address.TryParse(text, out IPv4Address address);

        await Assert.That(ok).IsTrue();
        await Assert.That(address.RawValue).IsEqualTo(expected);
    }

    [Test, Property("Card", "TEST-VALUES-IPV4-PARSE")]
    [Arguments("010.0.0.1")]
    [Arguments("256.0.0.1")]
    [Arguments("-1.0.0.0")]
    [Arguments("+1.0.0.0")]
    [Arguments("1..2.3")]
    [Arguments("1.2.3")]
    [Arguments("1.2.3.4.5")]
    public async Task AnIpv4AddressWithALeadingZeroASignAnEmptyOctetOrAnotherCountIsRefused(string text)
    {
        bool ok = IPv4Address.TryParse(text, out IPv4Address address);

        await Assert.That(ok).IsFalse();
        await Assert.That(address).IsEqualTo(default(IPv4Address));
    }

    [Test, Property("Card", "TEST-VALUES-IPV6-PARSE")]
    public async Task TheFullAndTheCompressedIpv6NotationParse()
    {
        bool fullOk = IPv6Address.TryParse("2001:0db8:0000:0000:0000:0000:0000:0001", out IPv6Address full);
        bool emptyOk = IPv6Address.TryParse("::", out IPv6Address unspecified);

        await Assert.That(fullOk).IsTrue();
        await Assert.That(full.RawValue).IsEqualTo(new UInt128(0x20010DB8_00000000UL, 1UL));
        await Assert.That(emptyOk).IsTrue();
        await Assert.That(unspecified).IsEqualTo(default(IPv6Address));
    }

    [Test, Property("Card", "TEST-VALUES-IPV6-PARSE")]
    [Arguments("2001:db8::1::2")]
    [Arguments("12345::1")]
    [Arguments("1:2:3:4:5:6:7:8:9")]
    [Arguments("::ffff:192.0.2.1")]
    [Arguments("fe80::1%eth0")]
    public async Task AnIpv6TextOutsideTheColonHexNotationIsRefused(string text)
    {
        bool ok = IPv6Address.TryParse(text, out IPv6Address address);

        await Assert.That(ok).IsFalse();
        await Assert.That(address).IsEqualTo(default(IPv6Address));
    }

    [Test, Property("Card", "TEST-VALUES-HEX-PARSE")]
    [Arguments("00:11:22:33:44")]
    [Arguments("0011:22:33:44:55")]
    public async Task AMacTextOfAnotherLengthOrSeparatorPlaceIsRefused(string text) =>
        await Assert.That(MacAddress.TryParse(text, out _)).IsFalse();

    [Test, Property("Card", "TEST-VALUES-HEX-PARSE")]
    public async Task AMacLengthTextIsRefusedAsAnEui64() =>
        await Assert.That(Eui64.TryParse("00:11:22:33:44:55:66", out _)).IsFalse();

    [Test, Property("Card", "TEST-VALUES-HEX-PARSE")]
    [Arguments("0102030405060708090A0B0C0D0E0F10")]
    [Arguments("{01020304-0506-0708-090A-0B0C0D0E0F10}")]
    public async Task AUuidTextWithoutHyphensOrWithBracesIsRefused(string text) =>
        await Assert.That(Uuid.TryParse(text, out _)).IsFalse();

    [Test, Property("Card", "TEST-VALUES-TIME-PARSE")]
    [Arguments("2024-02-29T00:00:00.000000000Z", 1_709_164_800_000_000_000L)]
    [Arguments("2262-04-11T23:47:16.854775807Z", long.MaxValue)]
    public async Task ALeapDayAndTheLastNanosecondParse(string text, long expectedNanos)
    {
        bool ok = Timestamp.TryParse(text, out Timestamp time);

        await Assert.That(ok).IsTrue();
        await Assert.That(time.AsNanos).IsEqualTo(expectedNanos);
    }

    [Test, Property("Card", "TEST-VALUES-TIME-PARSE")]
    [Arguments("2023-02-29T00:00:00.000000000Z")]
    [Arguments("1970-01-01T24:00:00.000000000Z")]
    [Arguments("1970-01-01T00:00:60.000000000Z")]
    [Arguments("0000-01-01T00:00:00.000000000Z")]
    [Arguments("1970-01-01 00:00:00.000000000Z")]
    [Arguments("2262-04-11T23:47:16.854775808Z")]
    public async Task ATimestampOutsideTheCalendarTheFormOrTheRangeIsRefused(string text)
    {
        bool ok = Timestamp.TryParse(text, out Timestamp time);

        await Assert.That(ok).IsFalse();
        await Assert.That(time).IsEqualTo(default(Timestamp));
    }

    #endregion

    #region Failure contract

    [Test, Property("Card", "TEST-VALUES-PARSE-FAIL")]
    public async Task ARefusedOrMissingTextFailsQuietlyAndRaisesOnlyInTheThrowingVariant()
    {
        await _AssertFailureContract<MacAddress>();
        await _AssertFailureContract<Eui64>();
        await _AssertFailureContract<IPv4Address>();
        await _AssertFailureContract<IPv6Address>();
        await _AssertFailureContract<Uuid>();
        await _AssertFailureContract<Timestamp>();
    }

    /// <summary>
    /// Asserts for one type: <c>not an ip</c> and a null text give failure and the default value through the try-parse
    /// interface; the parse interface raises a format error and an argument-null error for them.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>A task that completes when every assertion has run.</returns>
    private static async Task _AssertFailureContract<T>()
        where T : struct, IParsable<T>
    {
        string? missing = null;

        bool textOk = T.TryParse("not an ip", null, out T fromText);
        bool nullOk = T.TryParse(missing, null, out T fromNull);

        await Assert.That(textOk).IsFalse();
        await Assert.That(fromText).IsEqualTo(default(T));
        await Assert.That(nullOk).IsFalse();
        await Assert.That(fromNull).IsEqualTo(default(T));
        await Assert.That(() => T.Parse("not an ip", null)).Throws<FormatException>();
        await Assert.That(() => T.Parse(missing!, null)).Throws<ArgumentNullException>();
    }

    #endregion
}
