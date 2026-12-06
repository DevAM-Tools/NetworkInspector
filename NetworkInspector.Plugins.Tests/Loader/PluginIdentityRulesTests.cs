// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The rules of a plugin's name, UI name, and description, the bounded echo of untrusted values, and the kind
/// name grammar.</summary>
internal sealed class PluginIdentityRulesTests
{
    #region Helpers

    /// <summary>The problem of an identity, or <see langword="null"/> when it is valid.</summary>
    private static string? _Problem(string? name = "Vendor.Plugin", string? uiName = "Vendor plugin", string? description = "") =>
        PluginIdentityRules.TryValidate(name, uiName, description, out string? problem)
            ? null
            : problem;

    #endregion

    #region Name

    [Test]
    public async Task NameIsJudgedByLengthAndGrammar()
    {
        await Assert.That(_Problem()).IsNull();
        await Assert.That(_Problem(name: "a." + new string('b', 254))).IsNull();
        await Assert.That(_Problem(name: "a." + new string('b', 255))).IsNotNull();
        await Assert.That(_Problem(name: string.Empty)).IsEqualTo(
            "the name '' is not 1–256 characters of dot-separated identifiers (letters, digits, underscores)");
        await Assert.That(_Problem(name: null)).IsEqualTo(
            "the name '(none)' is not 1–256 characters of dot-separated identifiers (letters, digits, underscores)");
        await Assert.That(_Problem(name: "Bad Name")).IsNotNull();
        await Assert.That(_Problem(name: "bad..name")).IsNotNull();
        await Assert.That(_Problem(name: ".bad")).IsNotNull();
        await Assert.That(_Problem(name: "Good_Name.V2")).IsNull();
    }

    #endregion

    #region UI name

    [Test]
    public async Task UiNameIsJudgedByLengthAndControlCharacters()
    {
        await Assert.That(_Problem(uiName: new string('u', 100))).IsNull();
        await Assert.That(_Problem(uiName: new string('u', 101))).IsNotNull();
        await Assert.That(_Problem(uiName: string.Empty)).IsEqualTo("the UI name '' is not 1–100 characters without control characters");
        await Assert.That(_Problem(uiName: "a\tb")).IsEqualTo("the UI name 'a\\u0009b' is not 1–100 characters without control characters");
        await Assert.That(_Problem(uiName: "Vendor – plugin ✓")).IsNull();
    }

    #endregion

    #region Description

    [Test]
    public async Task DescriptionIsJudgedByLengthAndControlCharactersAndNeverRepeated()
    {
        await Assert.That(_Problem(description: null)).IsEqualTo("the description is missing");
        await Assert.That(_Problem(description: string.Empty)).IsNull();
        await Assert.That(_Problem(description: new string('d', 1_000))).IsNull();
        await Assert.That(_Problem(description: new string('d', 1_001))).IsEqualTo("the description holds 1001 characters; the most is 1000");
        await Assert.That(_Problem(description: "line one\nline two\r\nline three")).IsNull();
        await Assert.That(_Problem(description: "secret\u0007")).IsEqualTo(
            "the description holds the control character U+0007; only line breaks are allowed");
        await Assert.That(_Problem(description: "secret\u007F")).IsEqualTo(
            "the description holds the control character U+007F; only line breaks are allowed");
        await Assert.That(_Problem(description: "secret\u0085")).IsEqualTo(
            "the description holds the control character U+0085; only line breaks are allowed");
    }

    #endregion

    #region Echo

    [Test]
    public async Task EchoShortensAndEscapes()
    {
        string exact = new('e', 64);

        await Assert.That(PluginIdentityRules.Echo(null)).IsEqualTo("(none)");
        await Assert.That(PluginIdentityRules.Echo(exact)).IsEqualTo(exact);
        await Assert.That(PluginIdentityRules.Echo(exact + "f")).IsEqualTo(exact + "…");
        await Assert.That(PluginIdentityRules.Echo("a\nb\u001b[31m")).IsEqualTo("a\\u000Ab\\u001B[31m");
    }

    [Test]
    public async Task ANameReasonRepeatsAtMost64EscapedCharacters()
    {
        string? problem = _Problem(name: new string('n', 70) + "\n");

        await Assert.That(problem).IsEqualTo(
            "the name '" + new string('n', 64) + "…' is not 1–256 characters of dot-separated identifiers (letters, digits, underscores)");
    }

    #endregion

    #region Kind names

    [Test]
    public async Task KindNamesAreLowerCaseLettersAndDigitsStartingWithALetter()
    {
        await Assert.That(PluginIdentityRules.IsValidKindName("networkinspector")).IsTrue();
        await Assert.That(PluginIdentityRules.IsValidKindName("kind2")).IsTrue();
        await Assert.That(PluginIdentityRules.IsValidKindName("a" + new string('b', 63))).IsTrue();
        await Assert.That(PluginIdentityRules.IsValidKindName("a" + new string('b', 64))).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName(null)).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName(string.Empty)).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName("2kind")).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName("Kind")).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName("my-kind")).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName("my.kind")).IsFalse();
        await Assert.That(PluginIdentityRules.IsValidKindName("käse")).IsFalse();
    }

    #endregion
}
