// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using LicenseEntry = NetworkInspector.Licensing.LicenseEntry;
using LicenseEntryKind = NetworkInspector.Licensing.LicenseEntryKind;
using LicenseInventory = NetworkInspector.Licensing.LicenseInventory;
using SampleApplication = Sample.Application.SampleApplication;

namespace NetworkInspector.BaseApp.UiTest.Licenses;

/// <summary>The hooks of the component list (a table with a heading row where its columns fit, else a card per entry;
/// each entry
/// opens in place; used by About and the license popup), the About part that holds it, and the shared reads and
/// inventories of the
/// license journeys.</summary>
/// <remarks>
/// Stateless; thread-safe. Sync: the hooks of Components/Shared/LicenseEntries.razor (data-test license-headrow with
/// role=columnheader cells and data-column; data-test license-entry with data-license and data-dependency, its line
/// role=row with
/// the cells data-field name, version, license, holder, link; in the opened part data-field requiredBy and text;
/// data-license-group;
/// data-test entry-expand with aria-expanded, license-filter, license-filter-count, license-filter-none,
/// license-filter-clear), of
/// Components/Pages/AboutPage.razor (the part id <c>licenses</c>, about-license), of
/// Components/Shell/LicensePopup.razor
/// (license-summary, license-list), and the texts of BaseTexts.LicenseColumn and LicenseHeading (labels and
/// headings).</remarks>
internal static class LicenseHooks
{
    #region Locators

    /// <summary>The absent value.</summary>
    internal const string None = "—";

    /// <summary>Measures the height of one list row of the density scale (<c>--list-row</c>) with a probe element, in
    /// CSS pixels.</summary>
    internal const string ListRowHeightScript = "() => { const probe = document.createElement('div'); probe.style.height = 'var(--list-row)';"
        + " document.body.append(probe); const height = probe.getBoundingClientRect().height; probe.remove(); return height; }";

    /// <summary>Whether the page scrolls sideways (the document wider than the window).</summary>
    internal const string PageFitsScript = "() => document.documentElement.scrollWidth <= window.innerWidth";

    /// <summary>The part of About that holds the components (the target of the address <c>licenses</c>).</summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Part(IPage page) => page.Locator("[data-test=about-page] #licenses");

    /// <summary>Every entry line inside <paramref name="scope"/>.</summary>
    /// <param name="scope">The list's container: the About part or the popup.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Entries(ILocator scope) => scope.Locator("[data-test=license-entry]");

    /// <summary>The entry lines with the shown name <paramref name="name"/> inside <paramref name="scope"/>.</summary>
    /// <param name="scope">The list's container.</param>
    /// <param name="name">The shown name (a plugin shows its UI name).</param>
    /// <param name="visibleOnly">Whether to match the shown lines only (a filter hides the others).</param>
    /// <returns>The locator.</returns>
    internal static ILocator Entry(ILocator scope, string name, bool visibleOnly = false)
    {
        string shown = visibleOnly
            ? ":visible"
            : string.Empty;
        return scope.Locator("[data-test=license-entry][data-license='" + name.Replace("'", "\\'", StringComparison.Ordinal) + "']" + shown);
    }

    /// <summary>The first entry named <c>Avalonia</c> whose license reads MIT, inside
    /// <paramref name="scope"/>.</summary>
    /// <param name="page">The browser page.</param>
    /// <param name="scope">The list's container.</param>
    /// <returns>The locator.</returns>
    internal static ILocator AvaloniaMit(IPage page, ILocator scope) =>
        Entry(scope, "Avalonia").Filter(new() { Has = page.Locator("[data-field=license]", new() { HasText = "MIT" }) }).First;

    /// <summary>A group of the list (<c>application</c>, <c>components</c>, <c>runtime</c>, <c>assets</c>,
    /// <c>plugins</c>).</summary>
    /// <param name="scope">The list's container.</param>
    /// <param name="group">The group id.</param>
    /// <returns>The locator.</returns>
    internal static ILocator Group(ILocator scope, string group) => scope.Locator(Invariant($"[data-license-group='{group}']"));

    /// <summary>The group ids of the list in order.</summary>
    /// <param name="scope">The list's container.</param>
    /// <returns>The ids.</returns>
    internal static async Task<IReadOnlyList<string>> GroupIdsAsync(ILocator scope) =>
        await scope.Locator("[data-license-group]").EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.licenseGroup)");

    /// <summary>The shown names of the entries in order (the <c>data-license</c> of each line).</summary>
    /// <param name="scope">The list's container.</param>
    /// <returns>The names.</returns>
    internal static async Task<IReadOnlyList<string>> NamesAsync(ILocator scope) =>
        await Entries(scope).EvaluateAllAsync<string[]>("all => all.map(e => e.dataset.license)");

    #endregion

    #region Reading and opening

    /// <summary>The trimmed texts of the named fields of an entry, joined with <c> · </c>.</summary>
    /// <param name="entry">The entry line.</param>
    /// <param name="fields">The <c>data-field</c> names, in the order to join.</param>
    /// <returns>The joined texts.</returns>
    internal static async Task<string> FieldsAsync(ILocator entry, params string[] fields)
    {
        List<string> texts = new(fields.Length);
        foreach (string field in fields)
        {
            texts.Add((await entry.Locator(Invariant($"[data-field={field}]")).First.InnerTextAsync()).Trim());
        }

        return string.Join(" · ", texts);
    }

    /// <summary>Opens an entry in place with its expand tool and waits until it says so.</summary>
    /// <param name="entry">The entry line.</param>
    /// <returns>A task.</returns>
    internal static async Task OpenAsync(ILocator entry)
    {
        ILocator expand = entry.Locator("[data-test=entry-expand]");
        await expand.ClickAsync();
        await Assertions.Expect(expand).ToHaveAttributeAsync("aria-expanded", "true");
    }

    /// <summary>Closes an opened entry with its expand tool and waits until it says so.</summary>
    /// <param name="entry">The entry line.</param>
    /// <returns>A task.</returns>
    internal static async Task CloseAsync(ILocator entry)
    {
        ILocator expand = entry.Locator("[data-test=entry-expand]");
        await expand.ClickAsync();
        await Assertions.Expect(expand).ToHaveAttributeAsync("aria-expanded", "false");
    }

    /// <summary>The application's inventory entries as <c>license.read</c> answers them.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The entries (a JSON element each, detached from the document).</returns>
    internal static async Task<IReadOnlyList<JsonElement>> ReadEntriesAsync(ISampleRun sample)
    {
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "license.read"));
        return [.. read.RootElement.GetProperty("entries").EnumerateArray().Select(static entry => entry.Clone())];
    }

    /// <summary>The holder of the first entry named <c>Avalonia</c> under license MIT, as <c>license.read</c> names it:
    /// the holder
    /// <see cref="AvaloniaMit"/> must show when opened.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The holder line.</returns>
    /// <exception cref="InvalidOperationException">The inventory holds no such entry.</exception>
    internal static async Task<string> AvaloniaMitHolderAsync(ISampleRun sample)
    {
        foreach (JsonElement entry in await ReadEntriesAsync(sample))
        {
            if (entry.GetProperty("name").GetString() == "Avalonia" && entry.GetProperty("license").GetString() == "MIT"
                && entry.GetProperty("holder").GetString() is { Length: > 0 } holder)
            {
                return holder;
            }
        }

        throw new InvalidOperationException("license.read names no Avalonia entry under license MIT.");
    }

    /// <summary>Whether one of the four searched facts of an entry (name, version, license, holder) holds
    /// <paramref name="text"/>,
    /// ignoring case: the rule of the component filter.</summary>
    /// <param name="entry">An entry of <c>license.read</c>.</param>
    /// <param name="text">The filter text.</param>
    /// <returns>True when the entry matches.</returns>
    internal static bool Matches(JsonElement entry, string text)
    {
        foreach (string field in new[] { "name", "version", "license", "holder" })
        {
            if (entry.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String
                && (value.GetString() ?? string.Empty).Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Test inventories

    /// <summary>The sample's own embedded inventory with <paramref name="extra"/> entries after its own.</summary>
    /// <param name="extra">The entries to add.</param>
    /// <returns>The inventory.</returns>
    /// <exception cref="InvalidOperationException">The sample carries no readable inventory.</exception>
    internal static LicenseInventory SampleInventoryWith(params LicenseEntry[] extra)
    {
        LicenseInventory own = SampleInventory();
        return new LicenseInventory([.. own.Entries, .. extra]);
    }

    /// <summary>The sample's own embedded inventory.</summary>
    /// <returns>The inventory.</returns>
    /// <exception cref="InvalidOperationException">The sample carries no readable inventory.</exception>
    internal static LicenseInventory SampleInventory()
    {
        using Stream embedded = typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory
            .ResourceName)
            ?? throw new InvalidOperationException("The sample carries no license inventory.");
        return LicenseInventory.TryRead(embedded, 64L * 1024 * 1024, out LicenseInventory? own, out string? problem)
            ? own
            : throw new InvalidOperationException(problem);
    }

    /// <summary>The application entry of the sample's own inventory.</summary>
    /// <returns>The entry.</returns>
    internal static LicenseEntry SampleApplicationEntry() => SampleInventory().Entries.First(static entry => entry.Kind
        == LicenseEntryKind.Application);

    /// <summary>A new stream of the inventory as the embedded resource holds it.</summary>
    /// <param name="inventory">The inventory.</param>
    /// <returns>The stream, at position 0.</returns>
    internal static MemoryStream Stream(LicenseInventory inventory)
    {
        MemoryStream stream = new();
        inventory.Write(stream);
        stream.Position = 0;
        return stream;
    }

    #endregion
}
