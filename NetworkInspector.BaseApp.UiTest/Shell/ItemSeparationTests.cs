// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Shell;

/// <summary>Adjacent rows, menu entries, and cards are visibly apart: a line between them, a gap, or a background
/// change, in both
/// themes and both bands.</summary>
/// <remarks>
/// Sync: Styles/lists.css (.ni-list-row; the entry list's cards: each .ni-entry has its frame and stands apart from
/// the next
/// inside its row), Styles/shell.css (.ni-menu-item), Styles/pages.css (.ni-license-entry; its inset shadow
/// line).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample, two themes, two bands.
public sealed class ItemSeparationTests : JourneyTest
{
    /// <summary>Reads the first two shown items of a selector (an item without a box of its own, a table row of display
    /// contents,
    /// stands for its first cell) and returns null when they are apart, else what the test saw.</summary>
    /// <remarks>A dividing line is a border (the first item's bottom, the second's top) or an inset shadow line of at
    /// least 1 px
    /// on the same edges: a vertical offset of at least 1 px toward the other item, or a spread of at least 1 px, in a
    /// color that is
    /// not transparent. The computed shadow lists the color first, then the lengths x, y, blur, spread, then
    /// <c>inset</c>.</remarks>
    private const string _Apart = """
        (selector) => {
          const box = (e) => getComputedStyle(e).display === 'contents' ? e.firstElementChild : e;
          const items = [...document.querySelectorAll(selector)].map(box).filter((e) => e && e.checkVisibility());
          if (items.length < 2) {
            return `fewer than two of ${selector}`;
          }

          const [a, b] = items;
          const sa = getComputedStyle(a);
          const sb = getComputedStyle(b);
          const clear = (color) => color === 'transparent' || /^rgba\(.*,\s*0\)$/.test(color);
          const line = (width, style, color) => parseFloat(width) >= 1 && style !== 'none' && style !== 'hidden' && !clear(color);

          // edge -1: a line at the bottom (negative y offset); edge 1: a line at the top (positive y offset).
          const insetLine = (shadow, edge) => shadow.split(/,(?![^(]*\))/).some((part) => {
            const color = part.match(/rgba?\([^)]*\)/)?.[0] ?? '';
            if (!/\binset\b/.test(part) || color === '' || clear(color)) {
              return false;
            }

            const lengths = (part.replace(color, '').match(/-?[\d.]+px/g) ?? []).map(parseFloat);
            const y = lengths[1] ?? 0;
            const spread = lengths[3] ?? 0;
            return spread >= 1 || edge * y >= 1;
          });
          const border = line(sa.borderBottomWidth, sa.borderBottomStyle, sa.borderBottomColor)
            || line(sb.borderTopWidth, sb.borderTopStyle, sb.borderTopColor)
            || insetLine(sa.boxShadow, -1) || insetLine(sb.boxShadow, 1);
          const gap = b.getBoundingClientRect().top - a.getBoundingClientRect().bottom;
          const background = sa.backgroundColor !== sb.backgroundColor;
          return border || gap >= 2 || background
            ? null
            : `${selector}: no line, gap ${gap}, background ${sa.backgroundColor}, shadow ${sa.boxShadow}`;
        }
        """;

    [Test, Property("Card", "TEST-UI-ITEM-SEPARATION")]
    public async Task RowsMenuEntriesAndLicenseCardsAreApart()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "sample.messages.emit", "{\"text\":\"row\",\"count\":3,\"distinct\":true}");
        List<string> together = [];
        foreach (string theme in (string[])["dark", "light"])
        {
            _ = await Shells.RunAsync(sample, "ui.theme.set", Invariant($"{{\"value\":\"{theme}\"}}"));
            foreach ((int width, int height) in ((int, int)[])[(1920, 1080), (390, 844)])
            {
                string where = Invariant($"{theme} {width}×{height}");
                await Page.SetViewportSizeAsync(width, height);
                await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
                await Assertions.Expect(Shells.Html(Page)).ToHaveAttributeAsync("data-theme", theme);

                // Two adjacent rows of Messages: each row of the entry list shows its entry as a card, so the cards are
                // what the eye
                // separates (the row around a card only holds it).
                _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"messages\"}");
                await Shells.ExpectShownAsync(Page, "messages");
                await Page.Locator(".ni-list-row[data-index='1']").WaitForAsync();
                together.Add(await _ApartAsync(where, ".ni-list-row[data-index='0'] .ni-entry, .ni-list-row[data-index='1'] .ni-entry"));

                // Two adjacent app-menu entries: the profile default and Manage profiles under Profiles (in the
                // drawer's tree on a
                // phone, under its Menu node, which opens with its branches closed as the menu does).
                if (width < 744)
                {
                    _ = await Shells.OpenDrawerMenuAsync(Page);
                }
                else
                {
                    await Shells.AppMenuButton(Page).ClickAsync();
                }

                await Shells.AppMenuNode(Page, "profiles").ClickAsync();

                await Assertions.Expect(Shells.AppMenuNode(Page, "profiles/:manage")).ToBeVisibleAsync();
                together.Add(await _ApartAsync(where, "[data-menu='profiles/default'], [data-menu='profiles/:manage']"));
                await Page.Keyboard.PressAsync("Escape");
                if (width < 744)
                {
                    // In the drawer the first Escape closes the Menu node that holds Profiles, the second the drawer.
                    await Page.Keyboard.PressAsync("Escape");
                    await Assertions.Expect(Page.Locator("[data-test=drawer]")).ToHaveCountAsync(0);
                }

                // Two adjacent license entries on About (one compact line each); licenses is its alias.
                _ = await Shells.RunAsync(sample, "ui.navigate", "{\"page\":\"licenses\"}");
                await Shells.ExpectShownAsync(Page, "about");
                await Page.Locator("[data-test=license-entry]").Nth(1).WaitForAsync();
                together.Add(await _ApartAsync(where, "[data-test=license-entry]"));
            }
        }

        await Assert.That(together.Where(static found => found.Length > 0)).IsEmpty();
    }

    /// <summary>Reads one pair.</summary>
    /// <param name="where">The theme and the viewport, for the report.</param>
    /// <param name="selector">The selector of the items.</param>
    /// <returns>An empty text when apart, else what the test saw.</returns>
    private async Task<string> _ApartAsync(string where, string selector)
    {
        string? found = await Page.EvaluateAsync<string?>(_Apart, selector);
        return found is null
            ? string.Empty
            : Invariant($"{where} {found}");
    }
}
