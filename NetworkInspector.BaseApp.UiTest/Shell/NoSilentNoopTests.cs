// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Proves that non-applicable base controls are marked <c>aria-disabled="true"</c> with a localized rendered
/// tooltip and <c>aria-description</c> in English and German, and change nothing when activated.</summary>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class NoSilentNoopTests : JourneyTest
{
    [Test, Property("Card", "TEST-UI-NO-SILENT-NOOP")]
    public async Task NonApplicableControlsExposeDisabledLookTooltipAndAriaDescriptionInEnglishAndGerman()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);

        foreach (string language in (string[])["en", "de"])
        {
            using (JsonDocument set = await sample.PostCommandAsync("settings.set",
                Invariant($"{{\"scope\":\"profile\",\"key\":\"ui.language\",\"value\":\"{language}\"}}")))
            {
                UiSample.ThrowUnlessOk(set);
            }

            using (JsonDocument apply = await sample.PostCommandAsync("settings.apply", "{\"scope\":\"profile\"}"))
            {
                UiSample.ThrowUnlessOk(apply);
            }

            await OpenInteractiveAsync(Page, new Uri(sample.Root, "settings").AbsoluteUri);

            // Apply and Discard are disabled when nothing is edited.
            await _AssertDisabledWithLocalizedReasonAsync(Page.Locator("[data-test='apply']"), "Apply", language);
            await _AssertDisabledWithLocalizedReasonAsync(Page.Locator("[data-test='discard']"), "Discard", language);

            // Expand all -> disabled when all groups are expanded; Collapse all -> disabled when all are collapsed.
            ILocator expandAll = Page.Locator(".ni-settings-bar button").Nth(0);
            ILocator collapseAll = Page.Locator(".ni-settings-bar button").Nth(1);
            await expandAll.ClickAsync();
            await _AssertDisabledWithLocalizedReasonAsync(expandAll, "ExpandAll", language);
            await collapseAll.ClickAsync();
            await _AssertDisabledWithLocalizedReasonAsync(collapseAll, "CollapseAll", language);

            // Expand Application tab path-list setting (access.agentReadFolders): empty Add input is disabled.
            await Page.Locator(".ni-tab[data-scope='application']").ClickAsync();
            await Page.Locator(".ni-settings-bar button").Nth(0).ClickAsync();
            ILocator readFolders = Page.Locator("[data-setting='access.agentReadFolders']");
            await Assertions.Expect(readFolders).ToBeVisibleAsync();
            ILocator addButton = readFolders.Locator(".ni-list-editor-add button").First;
            await _AssertDisabledWithLocalizedReasonAsync(addButton, "List Add", language);
            await addButton.ClickAsync(new() { Force = true });
            await Assertions.Expect(readFolders.Locator(".ni-list-editor-row")).ToHaveCountAsync(0);

            // Add two temporary paths so boundary Move up (first) and Move down (last) are verified.
            string dirA = TestRunTemp.CreateFolder("ni-noop-a-").FullName;
            string dirB = TestRunTemp.CreateFolder("ni-noop-b-").FullName;
            ILocator addInput = readFolders.Locator(".ni-list-editor-add input");
            await addInput.FillAsync(dirA);
            await addButton.ClickAsync();
            await addInput.FillAsync(dirB);
            await addButton.ClickAsync();
            ILocator rows = readFolders.Locator(".ni-list-editor-row");
            await Assertions.Expect(rows).ToHaveCountAsync(2);
            await _AssertDisabledWithLocalizedReasonAsync(rows.First.Locator("button").Nth(0), "First MoveUp", language);
            await _AssertDisabledWithLocalizedReasonAsync(rows.Last.Locator("button").Nth(1), "Last MoveDown", language);
            await Page.Locator("[data-test='discard']").ClickAsync();

            // File browser: Choose without a selection has a localized disabled reason; Up at top level is disabled.
            using (JsonDocument openBrowser = await sample.PostCommandAsync("ui.popup.open",
                "{\"type\":\"base.fileBrowser\",\"page\":\"settings\",\"parameters\":{\"mode\":\"open\"}}"))
            {
                UiSample.ThrowUnlessOk(openBrowser);
            }
            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToBeVisibleAsync();
            ILocator openChoose = Page.Locator("[data-test='file-choose']");
            await _AssertDisabledWithLocalizedReasonAsync(openChoose, "FileBrowser Choose", language);
            await openChoose.ClickAsync(new() { Force = true });
            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToBeVisibleAsync();

            string rootPath = OperatingSystem.IsWindows()
                ? (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\")
                : "/";
            ILocator pathInput = Page.Locator("[data-test='file-path']");
            await pathInput.FillAsync(rootPath);
            await pathInput.PressAsync("Enter");
            ILocator upButton = Page.Locator("[data-test='file-up']");
            if (OperatingSystem.IsWindows()
                && await upButton.GetAttributeAsync("aria-disabled") != "true")
            {
                // Stepping up once more on Windows enters the drives view where Up is disabled.
                await upButton.ClickAsync();
            }

            await _AssertDisabledWithLocalizedReasonAsync(upButton, "FileBrowser Up at top level", language);
            await Page.Locator("[data-test='file-cancel']").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToHaveCountAsync(0);

            // File browser Save mode with empty filename: Choose is disabled with localized reason and does not close.
            using (JsonDocument openSave = await sample.PostCommandAsync("ui.popup.open",
                "{\"type\":\"base.fileBrowser\",\"page\":\"settings\",\"parameters\":{\"mode\":\"save\"}}"))
            {
                UiSample.ThrowUnlessOk(openSave);
            }

            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToBeVisibleAsync();
            ILocator saveChoose = Page.Locator("[data-test='file-choose']");
            await _AssertDisabledWithLocalizedReasonAsync(saveChoose, "FileBrowser Save Choose", language);
            await saveChoose.ClickAsync(new() { Force = true });
            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToBeVisibleAsync();
            await Page.Locator("[data-test='file-cancel']").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test='file-browser']")).ToHaveCountAsync(0);
        }
    }

    /// <summary>Verifies <c>aria-disabled="true"</c>, non-empty <c>aria-description</c>, matching rendered tooltip
    /// <c>#ni-tip</c>, and default cursor.</summary>
    private async Task _AssertDisabledWithLocalizedReasonAsync(ILocator control, string name, string language)
    {
        await Assertions.Expect(control).ToBeVisibleAsync();
        await Assertions.Expect(control).ToHaveAttributeAsync("aria-disabled", "true");

        string? tipAttr = await control.GetAttributeAsync("data-tip");
        string? ariaDesc = await control.GetAttributeAsync("aria-description");
        string cursor = await control.EvaluateAsync<string>("el => getComputedStyle(el).cursor");

        await Assert.That(tipAttr).IsNotNull().And.IsNotEmpty().Because(Invariant($"{name} ({language}) data-tip"));
        await Assert.That(ariaDesc).IsEqualTo(tipAttr).Because(Invariant($"{name} ({language}) aria-description"));
        await Assert.That(cursor).IsEqualTo("default").Because(Invariant($"{name} ({language}) cursor"));

        await Page.Mouse.MoveAsync(0, 0);
        await control.HoverAsync(new() { Force = true });
        await Assertions.Expect(Page.Locator("#ni-tip")).ToHaveTextAsync(tipAttr ?? string.Empty);
        await Page.Mouse.MoveAsync(0, 0);
    }
}
