// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>Own accessibility checks of a page (axe-core is MPL-2.0, outside the allowed licenses): accessible names,
/// icon-only
/// controls, and text contrast. Each check returns its violations as sentences; an empty list passes.</summary>
internal static class A11yScan
{
    /// <summary>The roles that need a non-empty accessible name.</summary>
    private static readonly HashSet<string> _NamedRoles = new(StringComparer.Ordinal)
    {
        "button", "link", "menuitem", "menuitemradio", "tab", "checkbox", "switch", "textbox", "combobox", "searchbox",
    };

    /// <summary>Every control role of the accessibility tree has a non-empty name.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The violations.</returns>
    public static async Task<IReadOnlyList<string>> NamesAsync(IPage page)
    {
        ICDPSession session = await page.Context.NewCDPSessionAsync(page);
        JsonElement? tree = await session.SendAsync("Accessibility.getFullAXTree");
        List<string> problems = [];
        foreach (JsonElement node in tree!.Value.GetProperty("nodes").EnumerateArray())
        {
            if (node.TryGetProperty("ignored", out JsonElement ignored) && ignored.GetBoolean())
            {
                continue;
            }

            string role = node.TryGetProperty("role", out JsonElement roleElement) && roleElement.TryGetProperty("value",
                out JsonElement roleValue)
                ? roleValue.GetString() ?? string.Empty
                : string.Empty;
            string name = node.TryGetProperty("name", out JsonElement nameElement) && nameElement.TryGetProperty("value",
                out JsonElement nameValue)
                ? nameValue.GetString() ?? string.Empty
                : string.Empty;
            if (_NamedRoles.Contains(role) && string.IsNullOrWhiteSpace(name))
            {
                problems.Add(Invariant($"A {role} has no accessible name."));
            }
        }

        await session.DetachAsync();
        return problems;
    }

    /// <summary>No interactive control is nested inside another interactive ancestor
    /// (<c>nested-interactive</c>).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The violations.</returns>
    public static async Task<IReadOnlyList<string>> NestedInteractiveAsync(IPage page) =>
        await page.EvaluateAsync<string[]>("""
            () => {
              const interactive = 'button, a[href], input:not([type=hidden]), select, textarea, [role=button], [role=option], [role=checkbox], [role=menuitem], [role=tab], [tabindex]:not([tabindex="-1"])';
              const problems = [];
              for (const el of document.querySelectorAll(interactive)) {
                if (!el.checkVisibility({ checkVisibilityCSS: true, checkOpacity: true }) || el.closest('[inert]')) continue;
                const parent = el.parentElement?.closest(interactive);
                if (parent) {
                  problems.push(`Nested interactive <${el.tagName.toLowerCase()}> inside <${parent.tagName.toLowerCase()} role="${parent.getAttribute('role') || ''}">.`);
                }
              }
              return problems;
            }
            """);

    /// <summary>Every button without text has an aria-label and a tooltip, and its icon is hidden from assistive
    /// technology.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The violations.</returns>
    /// <remarks>A tooltip is the button's own non-empty <c>data-tip</c>, or for a list card's More button
    /// (<c>[data-list-more]</c>)
    /// the non-empty <c>data-more-tip</c> of its list root, which the tooltip layer shows for it, so no row carries a
    /// tip attribute.
    /// Sync: NetworkInspector.BaseApp/wwwroot/shell.js (tipOf, targetOf) and Lists/VirtualList.razor
    /// (data-more-tip).
    /// </remarks>
    public static async Task<IReadOnlyList<string>> IconOnlyAsync(IPage page) =>
        await page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll('button')].filter(b => b.textContent.trim() === '').flatMap(b => {
              const problems = [];
              const label = b.getAttribute('aria-label') || '(no label)';
              const listTip = b.matches('[data-list-more]') ? b.closest('[data-more-tip]')?.getAttribute('data-more-tip') : '';
              if (!b.getAttribute('aria-label')) problems.push('An icon-only button has no aria-label.');
              if (!b.getAttribute('data-tip') && !listTip) problems.push(`The icon-only button ${label} has no tooltip.`);
              for (const svg of b.querySelectorAll('svg')) {
                if (svg.getAttribute('aria-hidden') !== 'true') problems.push(`The icon of ${label} is not aria-hidden.`);
              }
              return problems;
            })
            """);

    /// <summary>Every visible control with both a visible text and an aria-label names its visible text inside the
    /// label (speech
    /// users say what they see).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The violations.</returns>
    public static async Task<IReadOnlyList<string>> LabelInNameAsync(IPage page) =>
        await page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll('button, a[href], [role=button], [role=menuitem], [role=tab]')]
              .filter(e => e.getAttribute('aria-label') && e.innerText.trim() !== '' && e.checkVisibility({ checkVisibilityCSS: true }))
              .filter(e => !e.getAttribute('aria-label').toLowerCase().includes(e.innerText.trim().toLowerCase()))
              .map(e => `The control "${e.innerText.trim()}" has the accessible name "${e.getAttribute('aria-label')}" without its visible text.`)
            """);

    /// <summary>Every visible element with own text reaches 4.5:1 (3:1 for large text) against its first opaque
    /// background.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The violations.</returns>
    public static async Task<IReadOnlyList<string>> ContrastAsync(IPage page) =>
        await page.EvaluateAsync<string[]>("""
            () => {
              const parse = c => { const m = c.match(/rgba?\(([^)]+)\)/); if (!m) return null; const p = m[1].split(/[ ,/]+/).filter(x => x).map(Number); return [p[0], p[1], p[2], p.length > 3 ? p[3] : 1]; };
              const lin = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
              const lum = c => 0.2126 * lin(c[0]) + 0.7152 * lin(c[1]) + 0.0722 * lin(c[2]);
              const bg = el => { for (let e = el; e; e = e.parentElement) { const c = parse(getComputedStyle(e).backgroundColor); if (c && c[3] > 0) return c; } return [255, 255, 255, 1]; };
              const problems = [];
              for (const el of document.querySelectorAll('body *')) {
                const own = [...el.childNodes].some(n => n.nodeType === 3 && n.textContent.trim() !== '');
                const style = getComputedStyle(el);
                if (!own || style.visibility === 'hidden' || style.display === 'none' || el.offsetParent === null && style.position !== 'fixed') continue;
                const fg = parse(style.color); const back = bg(el);
                const mixed = [fg[0] * fg[3] + back[0] * (1 - fg[3]), fg[1] * fg[3] + back[1] * (1 - fg[3]), fg[2] * fg[3] + back[2] * (1 - fg[3])];
                const a = lum(mixed), b = lum(back);
                const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
                const size = parseFloat(style.fontSize); const bold = parseInt(style.fontWeight, 10) >= 700;
                const floor = size >= 24 || (size >= 18.66 && bold) ? 3 : 4.5;
                if (ratio < floor) problems.push(`${el.tagName.toLowerCase()} "${el.textContent.trim().slice(0, 40)}" ${ratio.toFixed(2)} < ${floor}`);
              }
              return problems;
            }
            """);
}
