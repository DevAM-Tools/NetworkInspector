// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Texts;

/// <summary>An untranslated member shows its English text and is listed by the coverage command.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class FallbackTests : JourneyTest
{
    [Test, Property("Card", "TEST-I18N-FALLBACK")]
    public async Task UntranslatedMemberShowsEnglishAndIsListed()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();

        // The sample plugin raises the counter during its start: once it settled, the counter starts at 0 again.
        await Shells.WaitSettledAsync(sample);
        _ = await Shells.RunAsync(sample, "sample.counter.reset");
        _ = await Shells.RunAsync(sample, "sample.counter.add", "{\"amount\":3}");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        string typed = "kept while the language changes";
        await Page.Locator("[data-test=counter-note]").FillAsync(typed);

        _ = await Shells.RunAsync(sample, "ui.language.set", "{\"value\":\"de\"}");
        await Assertions.Expect(Page.Locator(".ni-page-title:visible")).ToHaveTextAsync("Zähler");
        await Assertions.Expect(Page.Locator("[data-status='sample.counter']")).ToHaveTextAsync("Counter 3");
        await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("lang", "de");
        await ShotAsync(Page, "shell-1280-german");
        string note = await Page.Locator("[data-test=counter-note]").InputValueAsync();
        using JsonDocument coverage = JsonDocument.Parse(await Shells.RunAsync(sample, "texts.coverage", "{\"language\":\"de\"}"));
        string[] untranslated = [.. coverage.RootElement.GetProperty("untranslated").EnumerateArray()
            .Select(static item => item.GetProperty("set").GetString() + "." + item.GetProperty("member").GetString())];

        await Assert.That(note).IsEqualTo(typed);
        await Assert.That(untranslated).Contains("SampleTexts.CounterValue");
        await Assert.That(untranslated.Where(static item => item.StartsWith("SampleTexts.", StringComparison.Ordinal)))
            .IsEquivalentTo(["SampleTexts.CounterValue"]);
    }
}
