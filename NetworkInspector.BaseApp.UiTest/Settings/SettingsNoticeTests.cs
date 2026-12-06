// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BaseApplicationBuilder = NetworkInspector.BaseApp.BaseApplicationBuilder;
using InstanceFace = NetworkInspector.BaseApp.Core.Commands.InstanceFace;
using LocalText = NetworkInspector.BaseApp.Core.Texts.LocalText;
using Setting = NetworkInspector.Settings.Setting;
using SettingActivation = NetworkInspector.Settings.SettingActivation;
using SettingScopeId = NetworkInspector.BaseApp.Core.UserSettings.SettingScopeId;
using TargetInstanceId = NetworkInspector.BaseApp.Core.Commands.TargetInstanceId;

namespace NetworkInspector.BaseApp.UiTest.Settings;

/// <summary>The window notices of Apply: one per kind of wait, naming the values; a restart notice that stays across
/// tabs and pages
/// until its user closes it; a reset notice that offers the reset the kind declares and goes once it ran; no button for
/// a kind without
/// a reset; no notice for a value that took effect at once.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process and drives headless Edge; the plugin
/// path is a
/// folder of <see cref="TestRunTemp"/>. The kind without a reset is a test application: the sample with the extra
/// configuration of
/// <see cref="_AddBoxKind"/>, because a plugin builder declares no target kind and no scope kind. Sync: the hooks of
/// Components/Shell/NoticeStrip.razor (data-test=notices, ni-notice, ni-notice-text, the action button ni-button, the
/// close icon
/// button), the counter setting and commands of samples/Sample.Application (sample.counter.resetValue,
/// sample.counter.restart as the
/// counter kind's reset, sample.counter.add),
/// and the notice texts of BaseTexts (<c>TakeEffectAfterRestart</c>, <c>TakeEffectAfterReset</c>,
/// <c>ResetInstance</c>).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class SettingsNoticeTests : JourneyTest
{
    #region Hooks and shared steps

    /// <summary>The target kind and scope kind of the test application's box: it declares no reset.</summary>
    private const string _BoxKind = "testbox";

    /// <summary>The owner of the box declarations.</summary>
    private const string _BoxOwner = "Box test application";

    /// <summary>The box setting that takes effect after a reset of its box.</summary>
    private const string _SizeKey = "test.box.size";

    /// <summary>The box setting that takes effect at once.</summary>
    private const string _LabelKey = "test.box.label";

    /// <summary>The notice of the window's notice strip whose text contains <paramref name="text"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="text">A part of the notice text, for example a setting key.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Notice(IPage page, string text) => page.Locator("[data-test=notices] .ni-notice", new() { HasText = text });

    /// <summary>The counter value now, read with <c>sample.counter.add</c> of 0 (changes nothing).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The value.</returns>
    private static async Task<long> _CounterValueAsync(UiSample sample)
    {
        using JsonDocument value = JsonDocument.Parse(await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":0}"));
        return value.RootElement.GetProperty("value").GetInt64();
    }

    /// <summary>Adds the box of the test application: target kind and scope kind <c>testbox</c> without a reset, the
    /// settings
    /// <c>test.box.size</c> (after a reset) and <c>test.box.label</c> (at once), and the one instance
    /// <c>testbox:1</c>.</summary>
    /// <param name="builder">The builder of the sample, after the sample's own configuration.</param>
    /// <exception cref="InvalidOperationException">The instance is refused when the core is composed; the start fails
    /// with it.</exception>
    private static void _AddBoxKind(BaseApplicationBuilder builder)
    {
        builder.Core.Commands.AddTargetKind(_BoxKind, LocalText.Fixed("Box"), _BoxOwner);
        builder.Core.Settings.AddScopeKind(_BoxKind, _BoxOwner);
        builder.Core.Settings.Add(new SettingScopeId(_BoxKind, null), _BoxOwner, static registrar =>
        {
            registrar.RegisterGroup("box", "Box", "The settings of one box.");
            _ = registrar.RegisterSetting(Setting.I64(_SizeKey, "Size", "box", 1, 1, 100, "The size of the box; a change takes effect at its next reset.",
                SettingActivation.SessionReset));
            _ = registrar.RegisterSetting(Setting.String(_LabelKey, "Label", "box", "Plain", "The label of the box; a change takes effect at once."));
        });
        builder.Core.Composed += static composition =>
        {
            if (!composition.Targets.TryAdd(new TargetInstanceId(_BoxKind, "1"), new InstanceFace("Box one", 2),
                out string? problem))
            {
                throw new InvalidOperationException(problem);
            }
        };
    }

    #endregion

    #region Restart and reset notices

    /// <summary>A restart notice names <c>plugins.paths</c>, stays across tabs and pages, and goes when closed; a reset
    /// notice names the
    /// counter setting, offers <c>Reset counter 1</c>, runs the kind's reset, and goes.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-APPLY-NOTICE")]
    public async Task RestartNoticeStaysUntilClosedAndResetNoticeOffersTheKindsReset()
    {
        string folder = TestRunTemp.CreateFolder("ni-notice-paths-").FullName;
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        // plugins.paths gets a folder and is applied: the window notice names it and the restart.
        await SettingsJourneys.OpenAsync(Page, sample, "application", "plugins.paths");
        ILocator paths = SettingsJourneys.Row(Page, "plugins.paths");
        await paths.Locator(".ni-list-editor-add input").FillAsync(folder);
        await paths.Locator(".ni-list-editor-add input").PressAsync("Enter");
        await Assertions.Expect(paths.Locator(".ni-list-editor-row")).ToHaveCountAsync(1);
        await SettingsJourneys.ApplyAsync(Page);
        ILocator restart = _Notice(Page, "plugins.paths");
        await Assertions.Expect(restart.Locator(".ni-notice-text")).ToHaveTextAsync("plugins.paths take effect after a restart.");

        // It stays on another tab and on another page, and goes when the user closes it.
        await SettingsJourneys.TabAsync(Page, "profile");
        await Assertions.Expect(restart).ToBeVisibleAsync();
        await Shells.OpenFromRailAsync(Page, "messages");
        await Assertions.Expect(restart).ToBeVisibleAsync();
        await restart.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Assertions.Expect(restart).ToHaveCountAsync(0);

        // On the tab of counter 1 the value that waits for a reset is applied: the notice names it and offers the
        // kind's reset.
        await SettingsJourneys.OpenAsync(Page, sample, "counter:1", "resetValue");
        await SettingsJourneys.TypeAsync(Page, "sample.counter.resetValue", "42");
        await SettingsJourneys.ApplyAsync(Page);
        ILocator reset = _Notice(Page, "sample.counter.resetValue");
        await Assertions.Expect(reset).ToBeVisibleAsync();
        string resetText = await reset.Locator(".ni-notice-text").InnerTextAsync();
        ILocator action = reset.Locator("button.ni-button");
        await Assertions.Expect(action).ToHaveTextAsync("Reset counter 1");

        // Pressing it runs the reset: the counter uses the new value and the notice goes.
        await action.ClickAsync();
        await Assertions.Expect(reset).ToHaveCountAsync(0);
        long value = await _CounterValueAsync(sample);

        await Assert.That(resetText).StartsWith("sample.counter.resetValue take effect after a reset of ");
        await Assert.That(value).IsEqualTo(42);
    }

    #endregion

    #region A kind without reset, a value at once

    /// <summary>A value of a kind without a reset that waits for a reset shows its notice without a button; a value
    /// that takes effect
    /// at once shows no notice.</summary>
    /// <returns>A task.</returns>
    [Test, Property("Card", "TEST-SETTINGS-NOTICE-NO-RESET")]
    public async Task KindWithoutResetGetsNoButtonAndImmediateValueNoNotice()
    {
        await using UiSample sample = await UiSample.StartAsync(_AddBoxKind);
        await sample.AcceptLicensesAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await SettingsJourneys.OpenAsync(Page, sample, "testbox:1", "test.box");

        // The size waits for a reset of the box: its notice names it, with no button but the close tool.
        await SettingsJourneys.TypeAsync(Page, _SizeKey, "7");
        await SettingsJourneys.ApplyAsync(Page);
        ILocator size = _Notice(Page, _SizeKey);
        await Assertions.Expect(size).ToBeVisibleAsync();
        string sizeText = await size.Locator(".ni-notice-text").InnerTextAsync();
        int buttons = await size.Locator("button.ni-button").CountAsync();

        // The label takes effect at once: it is stored and no notice names it.
        await SettingsJourneys.TypeAsync(Page, _LabelKey, "Blue");
        await SettingsJourneys.ApplyAsync(Page);
        JsonElement label = await SettingsJourneys.ReadRowAsync(sample, "testbox:1", _LabelKey);
        int labelNotices = await _Notice(Page, _LabelKey).CountAsync();

        await Assert.That(sizeText).StartsWith("test.box.size take effect after a reset of ");
        await Assert.That(buttons).IsEqualTo(0).Because("the box kind declares no reset");
        await Assert.That(label.GetProperty("valueText").GetString()).IsEqualTo("Blue");
        await Assert.That(labelNotices).IsEqualTo(0);
    }

    #endregion
}
