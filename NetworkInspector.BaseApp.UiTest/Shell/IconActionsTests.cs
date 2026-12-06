// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using DashboardJourneys = NetworkInspector.BaseApp.UiTest.Dashboard.DashboardJourneys;

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Every action in a page top row and a widget header is an icon button with an accessible name and a tooltip,
/// or a
/// control with a visible label; a top row holds at most one such text button.</summary>
/// <remarks>Menu entries (a page's menu bar, a header menu) are entries of a menu, not actions of the row, and are not
/// walked.
/// Sync: the class names and data-* hooks of NetworkInspector.BaseApp/Components/Shared/ToolRow.razor (data-tool),
/// Dashboard/WidgetFrame.razor (.ni-widget-head), and the counter widget's tools of
/// samples/Sample.Application/Widgets/CounterWidget.razor.cs (ids, tooltips).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample, every page of the rail.
public sealed class IconActionsTests : JourneyTest
{
    /// <summary>Reads every visible button of the top row and of each widget header: where it is, its text, its
    /// accessible name,
    /// and its tooltip.</summary>
    private const string _Collect = """
        () => [...document.querySelectorAll('[data-test=top-row] button, .ni-widget-head button')]
            .filter(b => b.checkVisibility() && !(b.getAttribute('role') || '').startsWith('menuitem'))
            .map(b => ({
                Where: b.closest('.ni-widget-head') ? 'header ' + (b.closest('.ni-widget')?.dataset.type ?? '') : 'top row',
                Text: (b.innerText || '').trim(),
                Name: (b.getAttribute('aria-label') || '').trim(),
                Tip: (b.getAttribute('data-tip') || b.getAttribute('data-tip-source') || '').trim()
            }))
        """;

    [Test, Property("Card", "TEST-UI-ICON-ACTIONS")]
    public async Task EveryTopRowAndHeaderButtonIsAnIconWithNameAndTooltipOrALabel()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        IReadOnlyList<string> pages = await Shells.MenuIdsAsync(Page);
        List<string> without = [];
        List<string> crowded = [];
        foreach (string id in pages)
        {
            _ = await Shells.RunAsync(sample, "ui.navigate", Invariant($"{{\"page\":\"{id}\"}}"));
            await Shells.ExpectShownAsync(Page, id);
            if (id == "dashboard")
            {
                await Page.Locator(".ni-dash[data-measured='true']").WaitForAsync();
            }

            // Each button: an icon button with a name and a tooltip, or a button whose visible text is its label.
            JsonElement found = await Page.EvaluateAsync<JsonElement>(_Collect);
            Button[] buttons = [.. found.EnumerateArray().Select(static item => new Button(item.GetProperty("Where")
                .GetString()!,
                item.GetProperty("Text").GetString()!, item.GetProperty("Name").GetString()!, item.GetProperty("Tip")
                    .GetString()!))];
            foreach (Button button in buttons)
            {
                bool icon = button.Text.Length == 0 && button.Name.Length > 0 && button.Tip.Length > 0;
                if (!icon && button.Text.Length == 0)
                {
                    without.Add(Invariant($"{id} {button.Where}: '{button.Name}' tip '{button.Tip}'"));
                }
            }

            int texts = buttons.Count(static button => button.Where == "top row" && button.Text.Length > 0);
            if (texts > 1)
            {
                crowded.Add(Invariant($"{id}: {texts}"));
            }
        }

        // The counter widget: Rename and Reset are icon buttons whose tooltips name the action (Reset after Add one, so
        // it is enabled).
        await DashboardJourneys.OpenAsync(Page, sample);
        ILocator counter = DashboardJourneys.FrameOfType(Page, "sample.counter").First;
        await counter.Locator("[data-test=counter-widget-add]").ClickAsync();
        ILocator rename = counter.Locator(".ni-tool-row > [data-tool=counter-widget-rename]");
        ILocator reset = counter.Locator(".ni-tool-row > [data-tool=counter-widget-reset]");
        await Assertions.Expect(reset).Not.ToHaveAttributeAsync("aria-disabled", "true");
        string?[] renameParts = [await rename.GetAttributeAsync("class"), await rename.GetAttributeAsync("data-tip")];
        string?[] resetParts = [await reset.GetAttributeAsync("class"), await reset.GetAttributeAsync("data-tip")];

        await Assert.That(pages).Contains("dashboard");
        await Assert.That(without).IsEmpty();
        await Assert.That(crowded).IsEmpty();
        await Assert.That(renameParts[0]).Contains("ni-icon-button");
        await Assert.That(renameParts[1]).IsEqualTo("Rename this counter");
        await Assert.That(resetParts[0]).Contains("ni-icon-button");
        await Assert.That(resetParts[1]).IsEqualTo("Reset this counter to 0");
    }

    /// <summary>One collected button.</summary>
    /// <param name="Where">The top row, or the header and the widget type.</param>
    /// <param name="Text">The visible text.</param>
    /// <param name="Name">The <c>aria-label</c>.</param>
    /// <param name="Tip">The tooltip text or source key.</param>
    private sealed record Button(string Where, string Text, string Name, string Tip);
}
