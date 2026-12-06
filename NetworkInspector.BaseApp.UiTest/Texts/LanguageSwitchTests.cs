// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Texts;

/// <summary>A language switch by an agent reaches every window at once and keeps typed text, the scroll position, and
/// open popups.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class LanguageSwitchTests : JourneyTest
{
    [Test, Property("Card", "TEST-I18N-LANGUAGE")]
    public async Task AgentSwitchKeepsPopupTextAndScroll()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 400);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IPage other = await OpenWindowAsync(sample.Root.AbsoluteUri);
        using JsonDocument languages = JsonDocument.Parse(await Shells.RunAsync(sample, "texts.languages"));
        string listed = languages.RootElement.GetRawText();
        await Assertions.Expect(Shells.Entry(Page, "welcome")).ToContainTextAsync("Welcome");

        for (int i = 0; i < 20; i++)
        {
            _ = await Shells.RunAsync(sample, "sample.counter.create", Invariant($"{{\"name\":\"Counter {i}\",\"startValue\":{i}}}"));
        }

        await Assertions.Expect(Page.Locator("[data-test=named-counters] li")).ToHaveCountAsync(20);
        await Page.Locator("[data-test=counter-note]").FillAsync("abc");
        int scrolled = await Page.Locator("#ni-page").EvaluateAsync<int>("e => { e.scrollTop = 200; return e.scrollTop; }");
        _ = await Shells.RunAsync(sample, "ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"}}");
        await Assertions.Expect(Page.Locator("[data-test=rename-name]")).ToBeVisibleAsync();

        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Shells.Entry(Page, "welcome")).ToContainTextAsync("Willkommen");
        await Assertions.Expect(Shells.Entry(other, "welcome")).ToContainTextAsync("Willkommen");
        bool popupOpen = await Page.Locator("[data-test=rename-name]").IsVisibleAsync();
        string note = await Page.Locator("[data-test=counter-note]").InputValueAsync();
        int scroll = await Page.Locator("#ni-page").EvaluateAsync<int>("e => e.scrollTop");

        await Assert.That(listed).Contains("English");
        await Assert.That(listed).Contains("Deutsch");
        await Assert.That(popupOpen).IsTrue();
        await Assert.That(note).IsEqualTo("abc");
        await Assert.That(scrolled).IsGreaterThan(0);
        await Assert.That(scroll).IsEqualTo(scrolled);
    }
}
