// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.UserSettings;

/// <summary>The closed lists of the value rules: the language codes a language row offers and the native name of each
/// code.</summary>
public sealed class ValueRulesTests
{
    #region Choices

    [Test]
    public async Task ChoicesOfTheLanguageAreTheRegisteredCodesInOrder()
    {
        TextRegistry texts = new();
        ValueRules rules = new(texts);

        string[]? two = rules.ChoicesOf(ValueRules.Language);
        texts.AddLanguage(new TextLanguage("fr", "Français"));
        string[]? three = rules.ChoicesOf(ValueRules.Language);

        await Assert.That(two).IsEquivalentTo(["en", "de"], CollectionOrdering.Matching);
        await Assert.That(three).IsEquivalentTo(["en", "de", "fr"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("ui.theme")]
    [Arguments("UI.LANGUAGE")]
    [Arguments("")]
    public async Task ChoicesOfAnyOtherKeyIsNull(string key)
    {
        ValueRules rules = new(new TextRegistry());

        string[]? choices = rules.ChoicesOf(key);

        await Assert.That(choices).IsNull();
    }

    [Test]
    public async Task ChoicesOfRefusesNull() =>
        await Assert.That(() => new ValueRules(new()).ChoicesOf(null!)).Throws<ArgumentNullException>();

    #endregion

    #region Native names

    [Test]
    [Arguments("en", "English")]
    [Arguments("de", "Deutsch")]
    public async Task NativeNameOfARegisteredCodeIsItsName(string code, string name)
    {
        ValueRules rules = new(new TextRegistry());

        string shown = rules.NativeNameOf(code);

        await Assert.That(shown).IsEqualTo(name);
    }

    [Test]
    [Arguments("xx")]
    [Arguments("DE")]
    [Arguments("")]
    public async Task NativeNameOfAnUnknownCodeIsTheCode(string code)
    {
        ValueRules rules = new(new TextRegistry());

        string shown = rules.NativeNameOf(code);

        await Assert.That(shown).IsEqualTo(code);
    }

    [Test]
    public async Task NativeNameOfRefusesNull() =>
        await Assert.That(() => new ValueRules(new()).NativeNameOf(null!)).Throws<ArgumentNullException>();

    #endregion
}
