// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// Tests for <see cref="InputQuote"/> and for the failure messages of the <c>Parse</c> members of the six value types,
/// which
/// quote refused input through it: length cap, ellipsis, and control characters replaced.
/// </summary>
internal sealed class InputQuoteTests
{
    #region Quote rule

    [Test]
    public async Task OfKeepsShortPrintableTextAsGiven()
    {
        string quoted = InputQuote.Of("10.0.0.300");

        await Assert.That(quoted).IsEqualTo("10.0.0.300");
    }

    [Test]
    public async Task OfReturnsEmptyForEmptyInput()
    {
        string quoted = InputQuote.Of(ReadOnlySpan<char>.Empty);

        await Assert.That(quoted).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task OfKeepsThirtyTwoCharactersWithoutEllipsis()
    {
        string input = new('a', 32);

        string quoted = InputQuote.Of(input);

        await Assert.That(quoted).IsEqualTo(input);
    }

    [Test]
    public async Task OfCutsThirtyThreeCharactersAndAddsEllipsis()
    {
        string input = new string('a', 32) + "b";

        string quoted = InputQuote.Of(input);

        await Assert.That(quoted).IsEqualTo(new string('a', 32) + "…");
    }

    [Test]
    [Arguments("a\nb", "a\uFFFDb")]
    [Arguments("\u001b[2J", "\uFFFD[2J")]
    [Arguments("x\u007Fy", "x\uFFFDy")]
    [Arguments("x\u0085y", "x\uFFFDy")]
    [Arguments("a\u2028b\u2029c", "a\uFFFDb\uFFFDc")]
    [Arguments("a\u202Ab\u202Ec", "a\uFFFDb\uFFFDc")]
    [Arguments("a\u2066b\u2069c", "a\uFFFDb\uFFFDc")]
    [Arguments("a\uD800b", "a\uFFFDb")]
    public async Task OfReplacesEveryControlCharacter(string input, string expected)
    {
        string quoted = InputQuote.Of(input);

        await Assert.That(quoted).IsEqualTo(expected);
    }

    [Test]
    public async Task OfCountsRunesWithoutSplittingSurrogatePairs()
    {
        string exactlyThirtyTwo = new string('a', 31) + "\U0001F600";
        string thirtyThree = exactlyThirtyTwo + "z";
        string emojiAfterThirtyTwo = new string('a', 32) + "\U0001F600";

        await Assert.That(InputQuote.Of(exactlyThirtyTwo)).IsEqualTo(exactlyThirtyTwo);
        await Assert.That(InputQuote.Of(thirtyThree)).IsEqualTo(exactlyThirtyTwo + "…");
        await Assert.That(InputQuote.Of(emojiAfterThirtyTwo)).IsEqualTo(new string('a', 32) + "…");
    }

    #endregion

    #region Parse failure messages

    /// <summary>One <c>Parse</c> member per row: the six types, each through the string and the span
    /// interface.</summary>
    /// <returns>A name for the row and the call that parses the given text.</returns>
    public static System.Collections.Generic.IEnumerable<Func<(string Name, Action<string> Parse)>> ParseMembers()
    {
        yield return static () => ("MacAddress string", static s => _ParseString<MacAddress>(s));
        yield return static () => ("MacAddress span", static s => _ParseSpan<MacAddress>(s));
        yield return static () => ("Eui64 string", static s => _ParseString<Eui64>(s));
        yield return static () => ("Eui64 span", static s => _ParseSpan<Eui64>(s));
        yield return static () => ("IPv4Address string", static s => _ParseString<IPv4Address>(s));
        yield return static () => ("IPv4Address span", static s => _ParseSpan<IPv4Address>(s));
        yield return static () => ("IPv6Address string", static s => _ParseString<IPv6Address>(s));
        yield return static () => ("IPv6Address span", static s => _ParseSpan<IPv6Address>(s));
        yield return static () => ("Uuid string", static s => _ParseString<Uuid>(s));
        yield return static () => ("Uuid span", static s => _ParseSpan<Uuid>(s));
        yield return static () => ("Timestamp string", static s => _ParseString<Timestamp>(s));
        yield return static () => ("Timestamp span", static s => _ParseSpan<Timestamp>(s));
    }

    [Test, Property("Card", "TEST-VALUES-PARSE-QUOTE")]
    [MethodDataSource(nameof(ParseMembers))]
    public async Task ParseFailureQuotesAtMostThirtyTwoCharactersWithoutControlCharacters((string Name,
        Action<string> Parse) member)
    {
        string input = "x\u001b[2J" + new string('y', 100);

        FormatException? error = Assert.Throws<FormatException>(() => member.Parse(input));

        // Assert.Throws returns the caught exception; it fails the test before this line when nothing is thrown.
        await Assert.That(_HasControlCharacter(error!.Message)).IsFalse();
        await Assert.That(error.Message).Contains("'x\uFFFD[2J" + new string('y', 27) + "…'");
    }

    /// <summary>Tells whether <paramref name="text"/> holds a character that <see cref="char.IsControl(char)"/> calls
    /// control.</summary>
    private static bool _HasControlCharacter(string text)
    {
        foreach (char c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Calls the explicit <see cref="IParsable{TSelf}.Parse(string, IFormatProvider?)"/> of
    /// <typeparamref name="T"/>.</summary>
    private static void _ParseString<T>(string s)
        where T : IParsable<T> => T.Parse(s, null);

    /// <summary>Calls the explicit <see cref="ISpanParsable{TSelf}.Parse(ReadOnlySpan{char}, IFormatProvider?)"/> of
    /// <typeparamref name="T"/>.</summary>
    private static void _ParseSpan<T>(string s)
        where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);

    #endregion
}
