// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Settings;

/// <summary>Links to Settings below the page: the display cut of address text, the tab lookup, the group keys a link
/// may name, the
/// sentence of an unknown tab or group in English and German, the page host's handling of a refused Settings tab, and
/// the
/// parameters of the Plugins page's Plugin paths tool.</summary>
public sealed class SettingsLinkCodeTests
{
    /// <summary>The facts of a count limit.</summary>
    private static readonly LimitRowFacts _Count = new("counts", "10 to 10000000", "10000", true, "Everything is kept.", ["a", "b", "c"]);

    /// <summary>The English base texts.</summary>
    private static readonly BaseTexts _En = new();

    /// <summary>The German base texts.</summary>
    private static readonly BaseTexts _De = new BaseTextsGerman();

    #region Display cut

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(64)]
    public async Task CutForDisplayKeepsATextOfAtMost64Characters(int length)
    {
        string text = new('x', length);

        string shown = SettingsPageModel.CutForDisplay(text);

        await Assert.That(shown).IsEqualTo(text);
    }

    [Test]
    [Arguments(65)]
    [Arguments(2_000)]
    public async Task CutForDisplayEndsALongerTextAfter64CharactersWithAnEllipsis(int length)
    {
        string text = "<script>" + new string('y', length - 8);

        string shown = SettingsPageModel.CutForDisplay(text);

        await Assert.That(shown).IsEqualTo(text[..64] + "…");
    }

    [Test]
    public async Task CutForDisplayRefusesNull() =>
        await Assert.That(() => SettingsPageModel.CutForDisplay(null!)).Throws<ArgumentNullException>();

    #endregion

    #region Tab lookup

    [Test]
    public async Task TryFindScopeFindsALiveScopeByItsTextOrdinally()
    {
        SettingScopeId counter = new("counter", "1");
        SettingScopeId[] scopes = [SettingScopeId.Application, SettingScopeId.Profile, counter];

        bool found = SettingsPageModel.TryFindScope("counter:1", scopes, out SettingScopeId scope);
        bool profile = SettingsPageModel.TryFindScope("profile", scopes, out SettingScopeId profileScope);
        bool upper = SettingsPageModel.TryFindScope("PROFILE", scopes, out SettingScopeId upperScope);

        await Assert.That(found).IsTrue();
        await Assert.That(scope).IsEqualTo(counter);
        await Assert.That(profile).IsTrue();
        await Assert.That(profileScope).IsEqualTo(SettingScopeId.Profile);
        await Assert.That(upper).IsFalse();
        await Assert.That(upperScope).IsEqualTo(SettingScopeId.Profile);
    }

    [Test]
    [Arguments("nope")]
    [Arguments("")]
    [Arguments("counter:2")]
    public async Task TryFindScopeAnswersProfileForATextNoScopeHas(string text)
    {
        bool found = SettingsPageModel.TryFindScope(text, [SettingScopeId.Application, new SettingScopeId("counter", "1")],
            out SettingScopeId scope);
        bool none = SettingsPageModel.TryFindScope(text, [], out SettingScopeId noScope);

        await Assert.That(found).IsFalse();
        await Assert.That(scope).IsEqualTo(SettingScopeId.Profile);
        await Assert.That(none).IsFalse();
        await Assert.That(noScope).IsEqualTo(SettingScopeId.Profile);
    }

    [Test]
    public async Task TryFindScopeRefusesNull()
    {
        await Assert.That(() => SettingsPageModel.TryFindScope(null!, [], out _)).Throws<ArgumentNullException>();
        await Assert.That(() => SettingsPageModel.TryFindScope("application", null!, out _)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Group keys

    [Test]
    public async Task GroupKeysFollowTheGroupRulesOnceEachInFirstRowOrder()
    {
        SettingRow plugin = _Row("sampleplugin.greeting", "sampleplugin", "Sample plugin");
        SettingRow first = _Row("plugins.paths", "plugins", "Base");
        SettingRow second = _Row("plugins.callTimeout", "plugins", "Base");
        SettingRow limit = _Row("messages.entries", "messages", "Base", _Count);
        SettingRow pluginLimit = _Row("sampleplugin.emitTextSize", "sampleplugin", "Sample plugin", _Count);

        IReadOnlyList<string> keys = SettingsPageModel.GroupKeys([plugin, first, second, limit, pluginLimit],
            static owner => owner == "Sample plugin" ? owner : null);
        IReadOnlyList<string> built = [.. SettingsPageModel.Build([plugin, first, second, limit, pluginLimit], string
            .Empty,
            static owner => owner == "Sample plugin" ? owner : null, "Limits", "Base").Select(static group => group.Key)];

        await Assert.That(keys).IsEquivalentTo(["plugin:Sample plugin", "plugins", "limits"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(keys).IsEquivalentTo(built);
    }

    [Test]
    public async Task GroupKeysOfZeroAndOneRow()
    {
        IReadOnlyList<string> none = SettingsPageModel.GroupKeys([], static _ => null);
        IReadOnlyList<string> one = SettingsPageModel.GroupKeys([_Row("sample.counter.step", "counter", "Sample Application")], static _ => null);

        await Assert.That(none).IsEmpty();
        await Assert.That(one).IsEquivalentTo(["counter"]);
    }

    [Test]
    public async Task GroupKeysRefuseNull()
    {
        await Assert.That(() => SettingsPageModel.GroupKeys(null!, static _ => null)).Throws<ArgumentNullException>();
        await Assert.That(() => SettingsPageModel.GroupKeys([], null!)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Link sentence

    [Test]
    public async Task LinkSentenceIsNullWhenTabAndGroupWereFound() =>
        await Assert.That(SettingsPageModel.LinkSentence(_En, null, null)).IsNull();

    [Test]
    public async Task LinkSentenceNamesAnUnknownTabAGroupOrBothLiterally()
    {
        string? tab = SettingsPageModel.LinkSentence(_En, "nope", null);
        string? group = SettingsPageModel.LinkSentence(_En, null, "nothing");
        string? both = SettingsPageModel.LinkSentence(_En, "nope", "nothing");
        string? markup = SettingsPageModel.LinkSentence(_En, "<b>x</b>", null);

        await Assert.That(tab).IsEqualTo("There is no settings tab \"nope\".");
        await Assert.That(group).IsEqualTo("There is no settings group \"nothing\".");
        await Assert.That(both).IsEqualTo("There is no settings tab \"nope\". There is no settings group \"nothing\".");
        await Assert.That(markup).IsEqualTo("There is no settings tab \"<b>x</b>\".");
    }

    [Test]
    public async Task LinkSentenceCutsALongTabAndALongGroup()
    {
        string hostile = "<script>window.niHostile=1</script>" + new string('x', 1_965);

        string? tab = SettingsPageModel.LinkSentence(_En, hostile, null);
        string? group = SettingsPageModel.LinkSentence(_En, null, hostile);

        await Assert.That(tab).IsEqualTo("There is no settings tab \"" + hostile[..64] + "…\".");
        await Assert.That(group).IsEqualTo("There is no settings group \"" + hostile[..64] + "…\".");
    }

    [Test]
    public async Task LinkSentenceInGermanAndItsGuard()
    {
        await Assert.That(SettingsPageModel.LinkSentence(_De, "nope", null)).IsEqualTo("Es gibt keinen Einstellungsreiter „nope“.");
        await Assert.That(SettingsPageModel.LinkSentence(_De, null, "nothing")).IsEqualTo("Es gibt keine Einstellungsgruppe „nothing“.");
        await Assert.That(() => SettingsPageModel.LinkSentence(null!, "nope", null)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task EnglishTabSentenceEqualsTheRefusalOfUiNavigate()
    {
        string hostile = new('z', 100);

        await Assert.That(SettingsPageModel.LinkSentence(_En, hostile, null)).IsEqualTo(PageRegistry.UnknownSettingsTab(
            hostile));
        await Assert.That(SettingsPageModel.CutForDisplay(hostile[..64])).IsEqualTo(PageRegistry.CutForDisplay(hostile[
            ..64]));
        await Assert.That(SettingsPageModel.CutForDisplay(hostile[..65])).IsEqualTo(PageRegistry.CutForDisplay(hostile[
            ..65]));
    }

    #endregion

    #region Page host: a refused Settings tab

    [Test]
    public async Task IsRefusedSettingsTabOnlyForInvalidParametersNamingTabOnSettings()
    {
        CommandError tab = new(CommandErrorCode.InvalidParameters, "There is no settings tab \"nope\".", "tab");

        await Assert.That(PageHost.IsRefusedSettingsTab("settings", tab)).IsTrue();
        await Assert.That(PageHost.IsRefusedSettingsTab("counter", tab)).IsFalse();
        await Assert.That(PageHost.IsRefusedSettingsTab("settings", tab with { Parameter = "group" })).IsFalse();
        await Assert.That(PageHost.IsRefusedSettingsTab("settings", tab with { Parameter = null })).IsFalse();
        await Assert.That(PageHost.IsRefusedSettingsTab("settings", tab with { Code = CommandErrorCode.InvalidState }))
            .IsFalse();
        await Assert.That(PageHost.IsRefusedSettingsTab("settings", null)).IsFalse();
    }

    [Test]
    [Arguments(null, null)]
    [Arguments("{\"tab\":\"nope\"}", null)]
    [Arguments("{}", null)]
    [Arguments("{\"tab\":\"nope\",\"group\":\"counter\",\"search\":\"step\"}", "{\"group\":\"counter\",\"search\":\"step\"}")]
    [Arguments("{\"search\":\"step\"}", "{\"search\":\"step\"}")]
    [Arguments("[1]", null)]
    [Arguments("not json", null)]
    public async Task WithoutTabDropsOnlyTheTab(string? json, string? expected) =>
        await Assert.That(PageHost.WithoutTab(json)).IsEqualTo(expected);

    #endregion

    #region Plugins page tool

    [Test]
    public async Task PluginPathsToolOpensTheApplicationTabThePluginsGroupAndTheKey()
    {
        using JsonDocument navigation = JsonDocument.Parse(PluginsPage.PluginPathsNavigation);
        JsonElement root = navigation.RootElement;
        SettingsPageParameters parameters = root.GetProperty("parameters").Deserialize<SettingsPageParameters>(BaseJson.Options)!;

        await Assert.That(root.GetProperty("page").GetString()).IsEqualTo("settings");
        await Assert.That(parameters).IsEqualTo(new SettingsPageParameters("application", PluginPathsSetting.Name,
            PluginPathsSetting.GroupName));
        await Assert.That(PageRegistry.CheckSettingsParameters(parameters, [SettingScopeId.Application])).IsNull();
    }

    #endregion

    /// <summary>A row of the application scope.</summary>
    /// <param name="key">The key.</param>
    /// <param name="group">The settings group.</param>
    /// <param name="owner">The owner.</param>
    /// <param name="limit">The limit facts, or null.</param>
    /// <returns>The row.</returns>
    private static SettingRow _Row(string key, string group, string owner, LimitRowFacts? limit = null) =>
        new(key, key, "A setting.", group, group, owner, SettingScopeId.Application, limit is null ? "String" : "Limit", "v", "v", null,
            SettingRowState.Default, null, null, limit);
}
