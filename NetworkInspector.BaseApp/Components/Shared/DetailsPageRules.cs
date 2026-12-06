// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>What every base list page with a <see cref="DetailsPanel{TItem}"/> decides the same way: its top-row tool
/// Details, the
/// entry Details that ends the row menu of each entry, and whether its selected entry is gone. Stateless;
/// thread-safe.</summary>
/// <remarks>
/// Sync: the hook <c>data-tool=details</c> and the menu entry <c>Details</c> ↔ DetailsPanelTests, EntryActionsTests,
/// and
/// README § Base pages.</remarks>
/// <seealso cref="DetailsPanel{TItem}"/>
internal static class DetailsPageRules
{
    /// <summary>The id of the Details tool, its <c>data-tool</c> hook.</summary>
    internal const string ToolId = "details";

    /// <summary>Declares Details in the row menu of one entry, the last entry of that menu on every base list page: its
    /// tooltip says
    /// that it shows the entry's details, and it selects that entry and opens the page's panel for it.</summary>
    /// <param name="open">Selects the entry and opens the page's details panel for it (the page's own path).</param>
    /// <returns>The menu entry, a local action (no command: it changes only what this window shows); always
    /// enabled.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    /// <remarks>The page builds it when the menu of a row opens, never per rendered row. Its label and tooltip resolve
    /// in the window
    /// language when the menu shows (<see cref="BaseTexts.Details"/>,
    /// <see cref="BaseTexts.ShowEntryDetails"/>).</remarks>
    /// <example><code>
    /// IReadOnlyList&lt;ContextMenuEntry&gt; menu = [cancel, remove, DetailsPageRules.DetailsMenuEntry(() =&gt;
    /// _OpenDetailsOfAsync(job))];
    /// </code></example>
    /// <seealso cref="DetailsTool"/>
    internal static ContextMenuEntry DetailsMenuEntry(Func<ValueTask> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        return new ContextMenuEntry(LocalText.Of<BaseTexts>(static t => t.Details), Local: open)
        {
            Tooltip = LocalText.Of<BaseTexts>(static t => t.ShowEntryDetails),
        };
    }

    /// <summary>Declares the Details tool for one render of a page: it opens and closes the page's panel, shows its
    /// pressed state while
    /// the panel is open, and is disabled with its reason while no entry is selected.</summary>
    /// <param name="t">The base texts of the window language.</param>
    /// <param name="open">Whether the page's details panel is open now: the pressed state and the tooltip (hide or
    /// show).</param>
    /// <param name="selected">Whether the page has a selected entry; without one the tool is disabled with
    /// <see cref="BaseTexts.DetailsNeedSelection"/>.</param>
    /// <param name="toggle">Opens a closed panel and closes an open one
    /// (<see cref="DetailsPanel{TItem}.ToggleAsync"/>).</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="t"/> or <paramref name="toggle"/> is null.</exception>
    /// <remarks>The page declares it on each render with its own open state and selection (as every tool,
    /// <see cref="Tool"/>), so the
    /// tooltip and the pressed state follow an open or a close at once.</remarks>
    internal static Tool DetailsTool(BaseTexts t, bool open, bool selected, Func<Task> toggle)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(toggle);
        string tooltip = open
            ? t.DetailsToolClose
            : t.DetailsToolOpen;
        ToolState state = selected
            ? new ToolState(true, null, open)
            : new ToolState(false, t.DetailsNeedSelection, open);
        return new Tool(ToolId, t.Details, Icons.About, tooltip, toggle, state: () => state);
    }

    /// <summary>Whether the selected entry counts as gone after the list reported no active row.</summary>
    /// <typeparam name="TItem">The entry type.</typeparam>
    /// <param name="gone">The gone mark before the report.</param>
    /// <param name="selected">The selected entry before the report, or null.</param>
    /// <param name="reread">Reads the entry again from the page's current rows; null when it left them.</param>
    /// <returns>Without a selected entry, <paramref name="gone"/> unchanged: the list drops the selection of an entry
    /// that left it
    /// after the page's refresh already took the entry and marked it gone. With one, whether it left the rows (a person
    /// who clears the
    /// selection of a present entry sees no gone sentence).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reread"/> is null.</exception>
    internal static bool GoneAfterDrop<TItem>(bool gone, TItem? selected, Func<TItem, TItem?> reread)
        where TItem : class
    {
        ArgumentNullException.ThrowIfNull(reread);
        return selected is null
            ? gone
            : reread(selected) is null;
    }
}
