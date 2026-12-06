// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// The text forms of the six value types: the exact text per type, the letter case of hex digits, the refusal of format
/// specifiers without effect, the caller-buffer contract, and the independence from culture.
/// </summary>
internal sealed class TextFormTests
{
    #region Fields

    private static readonly MacAddress _Mac = new(0xABCDEF012345UL);
    private static readonly Eui64 _Eui = new(0xABCDEF0123456789UL);
    private static readonly IPv4Address _Ipv4 = new(0xC0A8010Au);
    private static readonly IPv6Address _Ipv6 = new(new UInt128(0x20010DB8_00000000UL, 1UL));
    private static readonly Uuid _Uuid = new(0xABCDEF0123456789UL, 0xABCDEF0123456789UL);
    private static readonly Timestamp _Time = Timestamp.FromSecsAndNanos(1_700_000_000L, 123_456_789);

    #endregion

    #region Exact text per type

    [Test, Property("Card", "TEST-VALUES-MAC-TEXT")]
    public async Task AMacAddressIsSixColonSeparatedPairs()
    {
        string text = new MacAddress(0x001A2B3C4D5EUL).Format();

        await Assert.That(text).IsEqualTo("00:1A:2B:3C:4D:5E");
        await Assert.That(text.Length).IsEqualTo(17);
        await Assert.That(default(MacAddress).Format()).IsEqualTo("00:00:00:00:00:00");
    }

    [Test, Property("Card", "TEST-VALUES-EUI64-TEXT")]
    public async Task AnEui64IsEightColonSeparatedPairs()
    {
        string text = new Eui64(0x0011223344556677UL).Format();

        await Assert.That(text).IsEqualTo("00:11:22:33:44:55:66:77");
        await Assert.That(text.Length).IsEqualTo(23);
    }

    [Test, Property("Card", "TEST-VALUES-IPV4-TEXT")]
    [Arguments(0xC0A8010Au, "192.168.1.10")]
    [Arguments(0u, "0.0.0.0")]
    [Arguments(0xFFFFFFFFu, "255.255.255.255")]
    public async Task AnIpv4AddressIsDottedDecimalWithoutLeadingZeros(uint value, string expected) =>
        await Assert.That(new IPv4Address(value).Format()).IsEqualTo(expected);

    [Test, Property("Card", "TEST-VALUES-IPV6-TEXT")]
    [Arguments("2001:0db8:0:0:0:0:0:1", "2001:DB8::1")]
    [Arguments("1:0:0:2:0:0:0:3", "1:0:0:2::3")]
    [Arguments("1:0:0:2:0:0:3:4", "1::2:0:0:3:4")]
    [Arguments("1:0:2:3:4:5:6:7", "1:0:2:3:4:5:6:7")]
    [Arguments("0:0:0:0:0:ffff:c000:201", "::FFFF:C000:201")]
    public async Task AnIpv6AddressCompressesTheLongestFirstZeroRun(string input, string expected)
    {
        bool parsed = IPv6Address.TryParse(input, out IPv6Address address);

        await Assert.That(parsed).IsTrue();
        await Assert.That(address.Format()).IsEqualTo(expected);
    }

    [Test, Property("Card", "TEST-VALUES-UUID-TEXT")]
    public async Task AUuidIsEightFourFourFourTwelveInByteOrder()
    {
        byte[] bytes = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10];

        string text = Uuid.FromBytes(bytes).Format();

        await Assert.That(text).IsEqualTo("01020304-0506-0708-090A-0B0C0D0E0F10");
        await Assert.That(text.Length).IsEqualTo(36);
    }

    [Test, Property("Card", "TEST-VALUES-TIME-TEXT")]
    [Arguments(1_700_000_000_000_000_000L, "2023-11-14T22:13:20.000000000Z")]
    [Arguments(-1L, "1969-12-31T23:59:59.999999999Z")]
    [Arguments(long.MaxValue, "2262-04-11T23:47:16.854775807Z")]
    public async Task ATimestampIsTheUtcInstantWithNineFractionDigits(long nanos, string expected)
    {
        string text = new Timestamp(nanos).Format();

        await Assert.That(text).IsEqualTo(expected);
        await Assert.That(text.Length).IsEqualTo(30);
    }

    #endregion

    #region Letter case and specifiers

    [Test, Property("Card", "TEST-VALUES-HEX-CASE")]
    public async Task HexDigitsAreUpperCaseUnlessTheCallerAsksForLowerCase()
    {
        await Assert.That(_Mac.Format()).IsEqualTo("AB:CD:EF:01:23:45");
        await Assert.That(_Mac.ToString("X", CultureInfo.InvariantCulture)).IsEqualTo("AB:CD:EF:01:23:45");
        await Assert.That(_Mac.ToString(string.Empty, CultureInfo.InvariantCulture)).IsEqualTo("AB:CD:EF:01:23:45");
        await Assert.That(_Mac.Format(HexCase.Lower)).IsEqualTo("ab:cd:ef:01:23:45");
        await Assert.That(_Mac.ToString("x", CultureInfo.InvariantCulture)).IsEqualTo("ab:cd:ef:01:23:45");
        await Assert.That(Invariant($"{_Ipv6:x}")).IsEqualTo("2001:db8::1");
        await Assert.That(_Eui.ToString("x", CultureInfo.InvariantCulture)).IsEqualTo("ab:cd:ef:01:23:45:67:89");
        await Assert.That(_Uuid.ToString("x", CultureInfo.InvariantCulture)).IsEqualTo("abcdef01-2345-6789-abcd-ef0123456789");
    }

    [Test, Property("Card", "TEST-VALUES-SPECIFIER-REFUSE")]
    public async Task ASpecifierWithoutEffectRaisesAFormatError()
    {
        char[] oneCharacter = new char[1];

        await Assert.That(() => _Mac.ToString("D", CultureInfo.InvariantCulture)).Throws<FormatException>();
        await Assert.That(() => _Uuid.ToString("N", CultureInfo.InvariantCulture)).Throws<FormatException>();
        await Assert.That(() => _Ipv4.ToString("x", CultureInfo.InvariantCulture)).Throws<FormatException>();
        await Assert.That(() => _Time.TryFormat(oneCharacter, out _, "D", null)).Throws<FormatException>();
    }

    #endregion

    #region Caller buffer

    [Test, Property("Card", "TEST-VALUES-FORMAT-BUFFER")]
    public async Task TheTextFitsItsExactSizeAndAShorterBufferStaysUnchanged()
    {
        char[] exact = new char[11];
        char[] tooShort = new char[10];
        Array.Fill(tooShort, '#');
        byte[] utf8Exact = new byte[11];
        byte[] utf8TooShort = new byte[10];
        Array.Fill(utf8TooShort, (byte)'#');

        bool sized = _Ipv6.TryGetStringSize(default, null, out int size);
        bool fits = _Ipv6.TryFormat(exact, out int written, default, null);
        bool shortFits = _Ipv6.TryFormat(tooShort, out int shortWritten, default, null);
        bool utf8Fits = _Ipv6.TryFormat(utf8Exact, out int utf8Written, default, null);
        bool utf8ShortFits = _Ipv6.TryFormat(utf8TooShort, out int utf8ShortWritten, default, null);

        await Assert.That(sized).IsTrue();
        await Assert.That(size).IsEqualTo(11);
        await Assert.That(fits).IsTrue();
        await Assert.That(new string(exact, 0, written)).IsEqualTo("2001:DB8::1");
        await Assert.That(shortFits).IsFalse();
        await Assert.That(shortWritten).IsEqualTo(0);
        await Assert.That(new string(tooShort)).IsEqualTo("##########");
        await Assert.That(utf8Fits).IsTrue();
        await Assert.That(System.Text.Encoding.ASCII.GetString(utf8Exact, 0, utf8Written)).IsEqualTo("2001:DB8::1");
        await Assert.That(utf8ShortFits).IsFalse();
        await Assert.That(utf8ShortWritten).IsEqualTo(0);
        await Assert.That(System.Text.Encoding.ASCII.GetString(utf8TooShort)).IsEqualTo("##########");
    }

    #endregion

    #region Culture

    [Test, Property("Card", "TEST-VALUES-CULTURE")]
    [Arguments("de-DE")]
    [Arguments("ar-SA")]
    public async Task TextsAndParsingDoNotDependOnTheThreadCultureOrTheProvider(string cultureName)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(cultureName);
        string invariantTexts = _Texts(CultureInfo.InvariantCulture);

        (string threadTexts, bool threadParses) = _UnderThreadCulture(culture);
        string providerTexts = _Texts(culture);
        bool providerParses = _AllParseBack(culture);

        await Assert.That(threadTexts).IsEqualTo(invariantTexts);
        await Assert.That(threadParses).IsTrue();
        await Assert.That(providerTexts).IsEqualTo(invariantTexts);
        await Assert.That(providerParses).IsTrue();
    }

    /// <summary>
    /// Writes and parses the six values with <paramref name="culture"/> as the culture of the current thread, and
    /// restores
    /// the previous culture before it returns. Nothing awaits in between, so no other test runs under the changed
    /// culture.
    /// </summary>
    /// <param name="culture">The culture to set for the duration of the call.</param>
    /// <returns>The joined texts and whether every text parsed back.</returns>
    private static (string Texts, bool Parses) _UnderThreadCulture(CultureInfo culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return (_Texts(null), _AllParseBack(null));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Joins the texts of the six values, each written as characters and as UTF-8 bytes.</summary>
    /// <param name="provider">The format provider; <see langword="null"/> means the culture of the current
    /// thread.</param>
    /// <returns>The texts, separated by <c>|</c>.</returns>
    private static string _Texts(IFormatProvider? provider) =>
        string.Join(
            '|',
            _Text(_Mac, provider), _Utf8Text(_Mac, provider),
            _Text(_Eui, provider), _Utf8Text(_Eui, provider),
            _Text(_Ipv4, provider), _Utf8Text(_Ipv4, provider),
            _Text(_Ipv6, provider), _Utf8Text(_Ipv6, provider),
            _Text(_Uuid, provider), _Utf8Text(_Uuid, provider),
            _Text(_Time, provider), _Utf8Text(_Time, provider));

    /// <summary>
    /// Writes <paramref name="value"/> as characters with <paramref name="provider"/>. The provider path is the one
    /// under
    /// test, so the text goes through <c>TryFormat</c> instead of an invariant <c>ToString</c>.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value to write.</param>
    /// <param name="provider">The format provider; <see langword="null"/> means the culture of the current
    /// thread.</param>
    /// <returns>The text, or <c>&lt;failed&gt;</c> when the write failed, which the comparison then reports.</returns>
    private static string _Text<T>(T value, IFormatProvider? provider)
        where T : ISpanFormattable
    {
        Span<char> buffer = stackalloc char[64];
        return value.TryFormat(buffer, out int written, default, provider)
            ? new string(buffer[..written])
            : "<failed>";
    }

    /// <summary>Writes <paramref name="value"/> as UTF-8 bytes with <paramref name="provider"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value to write.</param>
    /// <param name="provider">The format provider; <see langword="null"/> means the culture of the current
    /// thread.</param>
    /// <returns>The decoded text, or <c>&lt;failed&gt;</c> when the write failed.</returns>
    private static string _Utf8Text<T>(T value, IFormatProvider? provider)
        where T : IUtf8SpanFormattable
    {
        Span<byte> buffer = stackalloc byte[64];
        return value.TryFormat(buffer, out int written, default, provider)
            ? System.Text.Encoding.UTF8.GetString(buffer[..written])
            : "<failed>";
    }

    /// <summary>Whether each of the six values parses back from its text through the standard parse
    /// interface.</summary>
    /// <param name="provider">The format provider; <see langword="null"/> means the culture of the current
    /// thread.</param>
    /// <returns><see langword="true"/> when all six parse back to the same value.</returns>
    private static bool _AllParseBack(IFormatProvider? provider) =>
        _ParsesBack(_Mac, provider)
        && _ParsesBack(_Eui, provider)
        && _ParsesBack(_Ipv4, provider)
        && _ParsesBack(_Ipv6, provider)
        && _ParsesBack(_Uuid, provider)
        && _ParsesBack(_Time, provider);

    /// <summary>Whether <paramref name="value"/> parses back from its text with the same provider.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value to write and read.</param>
    /// <param name="provider">The format provider for both directions.</param>
    /// <returns><see langword="true"/> when the parse succeeds with the same value.</returns>
    private static bool _ParsesBack<T>(T value, IFormatProvider? provider)
        where T : IParsable<T>, ISpanFormattable, IEquatable<T> =>
        T.TryParse(_Text(value, provider), provider, out T? back) && value.Equals(back);

    #endregion
}
