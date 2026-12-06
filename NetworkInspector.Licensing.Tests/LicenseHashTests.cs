// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The license hash: the six facts, the set rule, normalization, framing, and the short form.</summary>
internal sealed class LicenseHashTests
{
    #region Helpers

    /// <summary>An entry with the given facts and fixed display facts.</summary>
    private static LicenseEntry _Entry(string name = "Lib", string version = "1.0", string text = "MIT text\nline two",
        LicenseEntryKind kind = LicenseEntryKind.Component, string license = "MIT", string holder = "Copyright (c) Someone",
        string? link = null, string? requiredBy = null) =>
        new(kind, name, version, license, holder, text, link, requiredBy);

    #endregion

    #region Stability

    [Test, Property("Card", "TEST-LICENSE-HASH-STABLE")]
    public async Task TheHashIgnoresOrderLineEndsAndDisplayFactsAndFramesEachFact()
    {
        LicenseEntry first = _Entry("Alpha", text: "Line one\nLine two");
        LicenseEntry second = _Entry("Beta", text: "Second\n\nlicense");
        LicenseEntry third = _Entry("Gamma", kind: LicenseEntryKind.Asset, text: "Font");

        string inOrder = LicenseHash.Compute([first, second, third]);
        string reversed = LicenseHash.Compute([third, second, first]);
        string otherLineEnds = LicenseHash.Compute([
            first with { Text = "Line one  \r\nLine two\t\r\n\r\n" },
            second with { Text = "Second\r\n\r\nlicense\r\n" },
            third with { Text = "Font \n\n\n" },
        ]);
        string framedOne = LicenseHash.Compute([_Entry("ab", "c")]);
        string framedTwo = LicenseHash.Compute([_Entry("a", "bc")]);
        string displayChanged = LicenseHash.Compute([
            first with { Link = "https://example.org/alpha", RequiredBy = "Some.Package" },
            second,
            third with { Link = "https://example.org/gamma" },
        ]);

        await Assert.That(inOrder.Length).IsEqualTo(64);
        await Assert.That(inOrder.All(static character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f'))
            .IsTrue();
        await Assert.That(reversed).IsEqualTo(inOrder);
        await Assert.That(otherLineEnds).IsEqualTo(inOrder);
        await Assert.That(framedOne).IsNotEqualTo(framedTwo);
        await Assert.That(displayChanged).IsEqualTo(inOrder);
    }

    [Test]
    public async Task TheHashOfNoEntriesIsTheHashOfNothing()
    {
        string hash = LicenseHash.Compute([]);

        await Assert.That(hash).IsEqualTo(Convert.ToHexStringLower(SHA256.HashData(ReadOnlySpan<byte>.Empty)));
    }

    [Test]
    public async Task DuplicateEntriesCountOnce()
    {
        LicenseEntry entry = _Entry();

        string once = LicenseHash.Compute([entry]);
        string twice = LicenseHash.Compute([entry, entry with { Link = "https://example.org" }]);

        await Assert.That(twice).IsEqualTo(once);
    }

    [Test]
    public async Task ATextThatDiffersByOneWordChangesTheHash()
    {
        string original = LicenseHash.Compute([_Entry(text: "Permission is granted")]);
        string changed = LicenseHash.Compute([_Entry(text: "Permission is denied")]);

        await Assert.That(changed).IsNotEqualTo(original);
    }

    [Test]
    [Arguments("kind")]
    [Arguments("name")]
    [Arguments("version")]
    [Arguments("license")]
    [Arguments("holder")]
    [Arguments("text")]
    public async Task EachOfTheSixFactsChangesTheHash(string fact)
    {
        LicenseEntry entry = _Entry();
        LicenseEntry changed = fact switch
        {
            "kind" => entry with { Kind = LicenseEntryKind.Plugin },
            "name" => entry with { Name = "Other" },
            "version" => entry with { Version = "2.0" },
            "license" => entry with { License = "Apache-2.0" },
            "holder" => entry with { Holder = "Copyright (c) Other" },
            _ => entry with { Text = "Other text" },
        };

        string before = LicenseHash.Compute([entry]);
        string after = LicenseHash.Compute([changed]);

        await Assert.That(after).IsNotEqualTo(before);
    }

    [Test]
    public async Task ComputeRefusesNullAndANullEntry()
    {
        await Assert.That(() => LicenseHash.Compute(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => LicenseHash.Compute([_Entry(), null!])).Throws<ArgumentNullException>();
    }

    #endregion

    #region Short form

    [Test]
    public async Task ShortShowsTheFirstAndLastFourCharacters()
    {
        string hash = "9c41" + new string('0', 56) + "e07b";

        string text = LicenseHash.Short(hash);

        await Assert.That(text).IsEqualTo("sha256 9c41…e07b");
    }

    [Test]
    [Arguments(63, false)]
    [Arguments(65, false)]
    [Arguments(64, true)]
    public async Task ShortRefusesAWrongLengthUpperCaseOrNull(int length, bool upperCase)
    {
        string hash = upperCase
            ? "ABCD" + new string('0', 60)
            : new string('a', length);

        await Assert.That(() => LicenseHash.Short(hash)).Throws<ArgumentException>()
            .WithMessageContaining("A license hash has 64 lowercase hexadecimal characters.");
        await Assert.That(() => LicenseHash.Short(null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Normalization

    [Test]
    public async Task NormalizeTextKeepsLeadingWhiteSpaceAndInnerEmptyLines()
    {
        string text = LicenseHash.NormalizeText("  Indented \t\r\n\r\n\tTabbed\r\nLast   \r\n\r\n");

        await Assert.That(text).IsEqualTo("  Indented\n\n\tTabbed\nLast");
    }

    [Test]
    public async Task NormalizeTextOfOnlyEmptyLinesIsEmpty()
    {
        await Assert.That(LicenseHash.NormalizeText("\r\n \n\t\r")).IsEqualTo(string.Empty);
        await Assert.That(LicenseHash.NormalizeText(string.Empty)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task NormalizeTextTurnsCrIntoLf()
    {
        string text = LicenseHash.NormalizeText("one\rtwo\r\rthree");

        await Assert.That(text).IsEqualTo("one\ntwo\n\nthree");
        await Assert.That(() => LicenseHash.NormalizeText(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task KindNameRefusesAnUndefinedKind()
    {
        await Assert.That(LicenseHash.KindName(LicenseEntryKind.PluginDependency)).IsEqualTo("pluginDependency");
        await Assert.That(() => LicenseHash.KindName((LicenseEntryKind)99)).Throws<ArgumentOutOfRangeException>();
    }

    #endregion
}
