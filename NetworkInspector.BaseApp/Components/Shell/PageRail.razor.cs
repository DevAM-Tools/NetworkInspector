// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The page rail (and its copy in the drawer on phones): every visible page in rail order with the
/// current-page mark, plugin
/// marks, badges, disabled reasons, and the headings of rail groups (a divider while collapsed). The working pages
/// (Welcome, the
/// application's, the plugins') scroll; the base pages (<see cref="MenuOrder.BaseRank"/>) form a fixed lower block
/// below them, ending
/// with Plugins, Settings, and About. Collapsed, every entry is its icon with its title as tooltip, and a count badge
/// stays as a mark on
/// the icon. A count badge shows at most three digits (<c>999+</c> above, the exact count as its tooltip), so it never
/// widens its
/// entry. Not meant for direct use: the shell renders it, with the collapse button and the Exit control in the rail's
/// foot.</summary>
/// <remarks>Entries are real links, so a middle or modified click opens a new tab natively; a plain click runs
/// <c>ui.navigate</c>
/// (shell.js cancels the native navigation once the circuit is up). This is the one validation point of data-supplied
/// page icons:
/// an unknown name shows the neutral icon and becomes one Warning per name and run.
/// <para>Before acceptance the rail lies in the inert shell body under the license popup, and the drawer cannot open,
/// so no entry can
/// be pointed at, focused, or clicked then; the rail keeps no gate state (<c>Shell._ShowPage</c> states the invariant),
/// and
/// <c>ui.navigate</c> keeps its own gate.</para></remarks>
/// <seealso cref="MenuOrder"/>
public partial class PageRail : IDisposable
{
    /// <summary>Whether the rail shows icons only (titles become tooltips).</summary>
    [Parameter]
    public bool Collapsed { get; set; }

    /// <summary>Whether this is the drawer's copy (never collapsed; a click closes the drawer).</summary>
    [Parameter]
    public bool InDrawer { get; set; }

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The web registrations (the shell contributions).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>Runs commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's appearance (language).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The plugin UI names by unique name, from the scan.</summary>
    private FrozenDictionary<string, string> _Plugins = FrozenDictionary<string, string>.Empty;

    /// <summary>The working pages (ranks below <see cref="MenuOrder.BaseRank"/>) in rail order, grouped per owner block
    /// (<see cref="RailGroups.ArrangeByBlock"/>): Welcome and the application's pages, then the plugins' pages; in each
    /// block the
    /// ungrouped pages first, then each rail group with its heading on its first page.</summary>
    private IReadOnlyList<RailEntry> _Entries = [];

    /// <summary>The base pages of the fixed lower block (<see cref="MenuOrder.BaseRank"/>) in rail order, by
    /// <see cref="PageDeclaration.Order"/>: they never scroll away and end with Plugins, Settings, and About.</summary>
    private IReadOnlyList<PageDeclaration> _BaseEntries = [];

    /// <summary>The open page id.</summary>
    private string _Open = string.Empty;

    /// <summary>The coalescer of page, plugin, message, and job events.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>The watch of the open page.</summary>
    private IDisposable? _Watch;

    /// <summary>The window language.</summary>
    private string _Language => _View is { } view
        ? view.Language
        : "en";

    /// <summary>Reads the plugins and the pages.</summary>
    protected override void OnInitialized()
    {
        _Plugins = _Composition.Plugins.Scan.Plugins.Where(static plugin => plugin.Identity is not null)
            .Select(static plugin => plugin.Identity!).DistinctBy(static identity => identity.Name, StringComparer
                .Ordinal)
            .ToFrozenDictionary(static identity => identity.Name, static identity => identity.UiName, StringComparer
                .Ordinal);
        _Read();
    }

    /// <summary>Subscribes after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_Reload), 10, _Session, _Composition
            .Messages);
        _Composition.Pages.PagesChanged += _OnSourceChanged;
        _Composition.Plugins.Changed += _OnSourceChanged;
        _Composition.Messages.Changed += _OnSourceChanged;
        _Composition.Jobs.Changed += _OnSourceChanged;
        _Watch = _Composition.UiState.Watch(_Composition.Pages.OpenPage, page => _ = InvokeAsync(_Reload));
        _Reload();
    }

    /// <summary>Reads every visible page in rail order (split into the working list and the base block) and the open
    /// page.</summary>
    /// <remarks>Cost: one sort and two passes over the visible pages per rail refresh (at most ten a second).</remarks>
    private void _Read()
    {
        // Every visible page: the working pages (Welcome and the application's, then the plugins') scroll, each owner
        // block with its
        // own rail groups; the base pages form the fixed lower block.
        FrozenDictionary<string, string> plugins = _Plugins;
        IReadOnlyList<PageDeclaration> sorted = MenuOrder.Sort(_Composition.Pages.Visible, plugins.ContainsKey);
        _Entries = RailGroups.ArrangeByBlock([.. sorted.Where(page => MenuOrder.Rank(page, plugins.ContainsKey(page
            .Owner)) < MenuOrder.BaseRank)],
            plugins.ContainsKey, _GroupKey);
        _BaseEntries = [.. sorted.Where(page => MenuOrder.Rank(page, plugins.ContainsKey(page.Owner)) == MenuOrder
            .BaseRank)];
        _Open = _Composition.Pages.OpenPage.Value.Id;
    }

    /// <summary>Reads and re-renders (dispatcher).</summary>
    private void _Reload()
    {
        _Read();
        StateHasChanged();
    }

    /// <summary>The link of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The site-relative address.</returns>
    private static string _Href(PageDeclaration page) => "/" + page.Id;

    /// <summary>Whether the page is the open one.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when open.</returns>
    private bool _IsOpen(PageDeclaration page) => string.Equals(page.Id, _Open, StringComparison.Ordinal);

    /// <summary>Whether the page opens now: its availability says so.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when enabled.</returns>
    private static bool _Enabled(PageDeclaration page) => _Availability(page).Enabled;

    /// <summary>The availability of a page; a throwing delegate counts as not available (plugin pages are guarded by
    /// the core).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The availability.</returns>
    private static PageAvailability _Availability(PageDeclaration page) => page.Availability is { } availability
        ? availability()
        : new PageAvailability(true, null);

    /// <summary>The tooltip: the reason while disabled, else title and description when a description is declared (in
    /// both collapsed and expanded states), or the title alone while collapsed.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The tooltip, or null.</returns>
    private string? _TipFor(PageDeclaration page)
    {
        if (_Availability(page) is { Enabled: false, Reason: { } reason })
        {
            return reason.Resolve(_Composition.Texts, _Language);
        }

        string title = _TitleOf(page);
        if (_DescriptionFor(page) is { Length: > 0 } description)
        {
            return title + "\n" + description;
        }

        return Collapsed && !InDrawer
            ? title
            : null;
    }

    /// <summary>The accessible description of a page entry in the window language: its disabled reason when disabled,
    /// else its declared description, or <see langword="null"/> when none is declared.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The description, or null.</returns>
    private string? _DescriptionFor(PageDeclaration page)
    {
        if (_Availability(page) is { Enabled: false, Reason: { } reason })
        {
            return reason.Resolve(_Composition.Texts, _Language);
        }

        if (page.Description is { } description)
        {
            string resolved = description.Resolve(_Composition.Texts, _Language);
            return resolved.Length > 0
                ? resolved
                : null;
        }

        return null;
    }

    /// <summary>Whether a rail group shows as a divider: in the collapsed rail (icons only), never in the
    /// drawer.</summary>
    private bool _Divider => Collapsed && !InDrawer;

    /// <summary>The accessible name of an entry while the rail shows icons only: the title the hidden label no longer
    /// gives, followed by
    /// the count the corner mark shows (so the name holds the visible text); null while the label shows.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The name, or null.</returns>
    private string? _NameFor(PageDeclaration page)
    {
        if (!_Divider)
        {
            return null;
        }

        // The exact count, not the capped text: a reader hears "Messages 1 500" where the mark shows 999+.
        string title = _TitleOf(page);
        return _BadgeOf(page) is { Text: { Length: > 0 } badge } shown
            ? Invariant($"{title} {shown.Tip ?? badge}")
            : title;
    }

    /// <summary>The identity of a rail group: its English text, so a group reads the same in every window
    /// language.</summary>
    /// <param name="group">The group's text.</param>
    /// <returns>The English text.</returns>
    private string _GroupKey(LocalText group) => group.Resolve(_Composition.Texts, "en");

    /// <summary>A rail group's heading in the window language.</summary>
    /// <param name="group">The group's text.</param>
    /// <returns>The heading.</returns>
    private string _TextOf(LocalText group) => group.Resolve(_Composition.Texts, _Language);

    /// <summary>The title of a page in the window language.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The title.</returns>
    private string _TitleOf(PageDeclaration page) => page.Title.Resolve(_Composition.Texts, _Language);

    /// <summary>The UI name of a plugin page's plugin, or null.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The plugin name, or null.</returns>
    private string? _PluginName(PageDeclaration page) => _Plugins.TryGetValue(page.Owner, out string? name)
        ? name
        : null;

    /// <summary>The largest count a badge shows in full; above it the badge reads <see cref="_CappedText"/>.</summary>
    /// <remarks>A display rule, not a limit: three digits keep the badge inside its entry in every form of the rail,
    /// and the exact count
    /// stays in the badge's tooltip and the entry's accessible name.</remarks>
    private const long _BadgeCap = 999;

    /// <summary>The text of a capped count badge, the same in every language.</summary>
    private const string _CappedText = "999+";

    /// <summary>The count badge text of a count: the count with digit groups up to <see cref="_BadgeCap"/>, else
    /// <see cref="_CappedText"/>.</summary>
    /// <param name="count">The count, 1 or more.</param>
    /// <returns>For example <c>12</c> or <c>999+</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is 0 or less: such a count shows no
    /// badge.</exception>
    internal static string CappedCount(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return count > _BadgeCap
            ? _CappedText
            : DisplayFormat.Count(count);
    }

    /// <summary>The badge of a page: an application badge's text without a tooltip, or a base page's count (unseen
    /// errors and warnings,
    /// running jobs) capped by <see cref="CappedCount"/> with the exact count as tooltip; no text when there is no
    /// badge.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The badge text (null for none) and its tooltip (null for none).</returns>
    /// <remarks>Cost: one count read per entry and render (O(1) for messages, one pass over the jobs).</remarks>
    private (string? Text, string? Tip) _BadgeOf(PageDeclaration page)
    {
        if (page.Badge is { } badge)
        {
            return (badge.Resolve(_Composition.Texts, _Language), null);
        }

        return page.Owner == BasePages.Owner && BaseBadges.CountOf(_Composition, page.Id) is long count and > 0
            ? (CappedCount(count), DisplayFormat.Count(count))
            : (null, null);
    }

    /// <summary>The icon of a page, a bundled or an application icon; an unknown name shows the neutral icon and is
    /// reported once per
    /// name and run.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A known icon name.</returns>
    private string _IconFor(PageDeclaration page)
    {
        if (_Web.Icons.Contains(page.Icon))
        {
            return page.Icon;
        }

        if (_Web.Shell.TryMarkIconWarned(page.Icon))
        {
            _Composition.Messages.Emit(MessageType.Warning, "Shell", Invariant($"Page {page.Id}: unknown icon '{page.Icon}'; the neutral icon is shown."));
        }

        return Icons.File;
    }

    /// <summary>A plain primary click navigates every window with <c>ui.navigate</c>; modified and middle clicks are
    /// the browser's.</summary>
    /// <param name="args">The click.</param>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private async Task _OnEntryClickAsync(MouseEventArgs args, PageDeclaration page)
    {
        if (args.CtrlKey || args.MetaKey || args.ShiftKey || args.AltKey || args.Button != 0 || !_Enabled(page))
        {
            return;
        }

        _Session.CloseDrawer();
        _ = await _Commands.RunAsync("ui.navigate", JsonSerializer.Serialize(new Dictionary<string, string> { ["page"] = page.Id }))
            .ConfigureAwait(true);
    }

    /// <summary>A page, plugin, message, or job event (any thread).</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Stops the subscriptions.</summary>
    public void Dispose()
    {
        _Composition.Pages.PagesChanged -= _OnSourceChanged;
        _Composition.Plugins.Changed -= _OnSourceChanged;
        _Composition.Messages.Changed -= _OnSourceChanged;
        _Composition.Jobs.Changed -= _OnSourceChanged;
        _Watch?.Dispose();
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }
}
