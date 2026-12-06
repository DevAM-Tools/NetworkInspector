// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>Where a page sits in the menu.</summary>
public enum MenuPlace : byte
{
    /// <summary>The application's group, first.</summary>
    Application,

    /// <summary>The base group (welcome, messages, jobs, …), after the application's.</summary>
    Base,
}

/// <summary>A page an application, the base, or a plugin offers.</summary>
/// <param name="Id">Lower-case words of letters and digits joined by <c>-</c> or <c>.</c>, at most 64
/// characters.</param>
/// <param name="Title">The title in the menu and the header.</param>
/// <param name="Icon">The icon name: lower-case letters, digits, and dashes in parts joined by dots (a bundled icon or
/// an application
/// icon such as <c>sample.flask</c>); a name the shell does not know shows the neutral icon.</param>
/// <param name="Place">The menu group.</param>
/// <param name="Order">The position inside the group; ties go by id.</param>
/// <param name="ReachableBeforeAcceptance">Whether the page opens while the licenses are not accepted.</param>
/// <param name="ParametersType">The record its parameters read into, or null for a page without parameters.</param>
/// <param name="Owner">Who added it: <c>Base</c>, the application, or the unique plugin name.</param>
/// <param name="Badge">A short text next to the menu entry, or null.</param>
/// <param name="Availability">Whether the page is enabled now; null means always. Cheap by contract: called on the
/// caller's
/// thread whenever the menu or a command needs it.</param>
/// <param name="Group">The rail group, or null for none: the page rail shows the group's heading once, above the
/// group's first page,
/// and lists the pages without a group first. Pages are in one group when their texts read the same in English.</param>
public sealed record PageDeclaration(string Id, LocalText Title, string Icon, MenuPlace Place, int Order,
    bool ReachableBeforeAcceptance,
    Type? ParametersType, string Owner, LocalText? Badge = null, Func<PageAvailability>? Availability = null,
        LocalText? Group = null)
{
    /// <summary>Short explanation of what the page is for, shown under the title in the rail tooltip and read by
    /// agents in English; <see langword="null"/> when none is declared.</summary>
    public LocalText? Description { get; init; }
}

/// <summary>Whether a page is enabled now.</summary>
/// <param name="Enabled">Whether it opens.</param>
/// <param name="Reason">Why not, or null.</param>
public readonly record struct PageAvailability(bool Enabled, LocalText? Reason);

/// <summary>The open page: its id and its parameters as compact JSON.</summary>
/// <param name="Id">The page id.</param>
/// <param name="ParametersJson">The parameters, or null.</param>
public sealed record PageRef(string Id, string? ParametersJson);

/// <summary>
/// The pages of the application: added before the build or while running (plugins at commit), hidden before the build,
/// removed by their owner. The menu shows <see cref="Visible"/> in order (place, order, id); the open page is one UI
/// state part.
/// </summary>
/// <remarks>Thread safety: the page list is an immutable array replaced by compare-exchange, so a reader never sees a
/// torn
/// list and an add or remove never blocks one; <see cref="PagesChanged"/> is raised once per successful change, outside
/// any lock.
/// The hidden ids are set before the build only.
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para></remarks>
/// <seealso cref="BasePages"/>
public sealed class PageRegistry
{
    #region State

    /// <summary>The longest page id or icon name.</summary>
    private const int _MaxIdLength = 64;

    /// <summary>The pages sorted for the menu, hidden ones included.</summary>
    private PageDeclaration[] _Pages = [];

    /// <summary>The hidden base page ids (ordinal); set before the build.</summary>
    private readonly HashSet<string> _Hidden = new(StringComparer.Ordinal);

    /// <summary>The start page id.</summary>
    private string _StartPage = BasePages.WelcomeId;

    /// <summary>Where a throwing <see cref="PagesChanged"/> handler is reported.</summary>
    private IMessageSink? _Messages;

    /// <summary>Set by the build.</summary>
    private volatile bool _Frozen;

    /// <summary>Creates the registry with the base pages and the open page part.</summary>
    /// <param name="store">The UI state store.</param>
    internal PageRegistry(UiStateStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        OpenPage = store.AddBasePart<PageRef>("ui.page", new PageRef(BasePages.WelcomeId, null));
        foreach (PageDeclaration page in BasePages.All)
        {
            if (!TryAdd(page, out string? problem))
            {
                throw new InvalidOperationException(problem);
            }
        }
    }

    /// <summary>The open page shared by every window; set only by <c>ui.navigate</c> (and by the restore at
    /// start).</summary>
    public UiStatePart<PageRef> OpenPage { get; }

    /// <summary>The start page: shown first and after the open page was removed; must be visible at build.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    /// <exception cref="InvalidOperationException">Set after the build.</exception>
    public string StartPage
    {
        get => Volatile.Read(ref _StartPage);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _ThrowIfFrozen();
            Volatile.Write(ref _StartPage, value);
        }
    }

    /// <summary>The pages of the menu in order: place, order, id; hidden pages left out.</summary>
    public IReadOnlyList<PageDeclaration> Visible
    {
        get
        {
            PageDeclaration[] pages = Volatile.Read(ref _Pages);
            return _Hidden.Count == 0
                ? pages
                : Array.FindAll(pages, page => !_Hidden.Contains(page.Id));
        }
    }

    /// <summary>Raised once per added or removed page and when a plugin is disabled (its pages change
    /// availability).</summary>
    public event EventHandler? PagesChanged;

    #endregion

    #region Change

    /// <summary>Adds a page.</summary>
    /// <param name="page">The declaration.</param>
    /// <param name="problem">Why it is refused: a broken id, icon, or owner, a taken id, or parameters that cannot be
    /// read.</param>
    /// <returns><see langword="true"/> when added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    public bool TryAdd(PageDeclaration page, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(page);
        problem = _Check(page);
        if (problem is not null)
        {
            return false;
        }

        // The new array is built outside any lock and published by compare-exchange; a taken id is checked on the array
        // that wins.
        while (true)
        {
            PageDeclaration[] current = Volatile.Read(ref _Pages);
            PageDeclaration? existing = Array.Find(current, other => string.Equals(other.Id, page.Id, StringComparison
                .Ordinal));
            if (existing is not null)
            {
                problem = Invariant($"Page '{page.Id}' exists already (owner {existing.Owner}).");
                return false;
            }

            PageDeclaration[] next = [.. current, page];
            Array.Sort(next, _MenuOrder);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Pages, next, current), current))
            {
                break;
            }
        }

        _RaiseChanged();
        return true;
    }

    /// <summary>Removes a page of the given owner; never the start page.</summary>
    /// <param name="id">The page id.</param>
    /// <param name="owner">Who asks: only the owner of the page may remove it.</param>
    /// <param name="problem">A missing page, the start page, or another owner.</param>
    /// <returns><see langword="true"/> when removed.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public bool TryRemove(string id, string owner, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(owner);
        while (true)
        {
            PageDeclaration[] current = Volatile.Read(ref _Pages);
            int index = Array.FindIndex(current, page => string.Equals(page.Id, id, StringComparison.Ordinal));
            if (index < 0)
            {
                problem = Invariant($"Page '{StrictParameters.Clip(id)}' does not exist.");
                return false;
            }

            if (string.Equals(id, StartPage, StringComparison.Ordinal))
            {
                problem = Invariant($"Page '{id}' is the start page and cannot be removed.");
                return false;
            }

            if (!string.Equals(current[index].Owner, owner, StringComparison.Ordinal))
            {
                problem = Invariant($"Page '{id}' belongs to {current[index].Owner}; {StrictParameters.Clip(owner)} cannot remove it.");
                return false;
            }

            PageDeclaration[] next = [.. current[..index], .. current[(index + 1)..]];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Pages, next, current), current))
            {
                break;
            }
        }

        _RaiseChanged();
        problem = null;
        return true;
    }

    /// <summary>Hides a base page before the build; About (which holds the licenses) must stay reachable.</summary>
    /// <param name="baseId">One of <see cref="BasePages.AllIds"/>.</param>
    /// <exception cref="ArgumentException">The id is <c>about</c> or its alias <c>licenses</c> (both refused with
    /// <c>The page about cannot be hidden: it must stay reachable.</c>), or no base page.</exception>
    /// <exception cref="InvalidOperationException">Called after the build.</exception>
    public void Hide(string baseId)
    {
        ArgumentNullException.ThrowIfNull(baseId);
        _ThrowIfFrozen();

        // An alias is its target page: hiding licenses would hide About's licenses, so the refusal names About.
        string target = TryResolveAlias(baseId, out PageRef? alias)
            ? alias.Id
            : baseId;
        if (target is BasePages.AboutId)
        {
            throw new ArgumentException(Invariant($"The page {target} cannot be hidden: it must stay reachable."), nameof(baseId));
        }

        if (!BasePages.AllIds.Contains(baseId, StringComparer.Ordinal))
        {
            throw new ArgumentException(Invariant(
                $"The page {StrictParameters.Clip(baseId)} is no base page; base pages: {string.Join(", ", BasePages.AllIds)}."),
                nameof(baseId));
        }

        _ = _Hidden.Add(baseId);
    }

    /// <summary>Checks one declaration.</summary>
    /// <param name="page">The declaration.</param>
    /// <returns>The problem, or null.</returns>
    private static string? _Check(PageDeclaration page)
    {
        if (!IsValidId(page.Id))
        {
            return Invariant($"Page id '{StrictParameters.Clip(page.Id ?? string.Empty)}' is not lower-case words of letters and digits joined by - or . (at most {_MaxIdLength} characters).");
        }

        // An alias id stays the base's: a page of that id could never be opened, because ui.navigate resolves the alias
        // first.
        if (TryResolveAlias(page.Id, out PageRef? alias))
        {
            return Invariant($"Page '{page.Id}' exists already (owner {BasePages.Owner}): it opens the page {alias.Id}.");
        }

        if (!_IsValidIcon(page.Icon))
        {
            return Invariant($"The icon of page {page.Id} is not lower-case letters, digits, dashes, and dots (at most {_MaxIdLength} characters).");
        }

        if (string.IsNullOrWhiteSpace(page.Owner) || page.Title is null)
        {
            return Invariant($"Page {page.Id} needs an owner and a title.");
        }

        if (page.ParametersType is { } type)
        {
            try
            {
                _ = ParameterShape.For(type);
            }
            catch (Exception exception) when (exception is ArgumentException
                or InvalidOperationException
                or NotSupportedException)
            {
                return Invariant($"The parameters of page {page.Id} cannot be read from JSON: {exception.Message}");
            }
        }

        return null;
    }

    /// <summary>Whether a page id follows the page id rule: lower-case words of letters and digits joined by <c>-</c>
    /// or <c>.</c>,
    /// at most 64 characters (the web package checks the ids of page views with it).</summary>
    /// <param name="id">The id.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    public static bool IsValidPageId(string? id) => IsValidId(id);

    /// <summary>Whether an id is lower-case words of letters and digits joined by <c>-</c> or <c>.</c>, at most 64
    /// characters.</summary>
    /// <param name="id">The id.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    /// <remarks>Underscores are excluded so a page id never collides with a framework path such as
    /// <c>_framework</c>.</remarks>
    internal static bool IsValidId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > _MaxIdLength || !char.IsAsciiLetterLower(id[0]))
        {
            return false;
        }

        bool afterSeparator = false;
        foreach (char c in id)
        {
            if (c is '-' or '.')
            {
                if (afterSeparator)
                {
                    return false;
                }

                afterSeparator = true;
            }
            else if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c))
            {
                afterSeparator = false;
            }
            else
            {
                return false;
            }
        }

        return !afterSeparator;
    }

    /// <summary>Whether an icon name is lower-case letters, digits, and dashes in parts joined by single dots (a
    /// bundled name such as
    /// <c>hash</c>, or an application icon such as <c>sample.flask</c>), at most 64 characters.</summary>
    /// <param name="icon">The name.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    /// <remarks>
    /// Sync: the icon name rule of NetworkInspector.BaseApp <c>IconCatalog.IsValidName</c> and of
    /// <c>ActionRegistry</c> here
    /// (the same rule, written out because this package cannot see the web package).</remarks>
    private static bool _IsValidIcon(string? icon)
    {
        if (string.IsNullOrEmpty(icon) || icon.Length > _MaxIdLength)
        {
            return false;
        }

        // A dot only between two parts: none first, none last, never two in a row.
        bool afterDot = true;
        foreach (char c in icon)
        {
            if (c == '.')
            {
                if (afterDot)
                {
                    return false;
                }

                afterDot = true;
            }
            else if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
            {
                afterDot = false;
            }
            else
            {
                return false;
            }
        }

        return !afterDot;
    }

    /// <summary>The menu order: place, order, id.</summary>
    private static readonly Comparison<PageDeclaration> _MenuOrder = static (left, right) =>
    {
        int place = left.Place.CompareTo(right.Place);
        if (place != 0)
        {
            return place;
        }

        int order = left.Order.CompareTo(right.Order);
        return order != 0
            ? order
            : string.CompareOrdinal(left.Id, right.Id);
    };

    /// <summary>Refuses a change after the build.</summary>
    private void _ThrowIfFrozen()
    {
        if (_Frozen)
        {
            throw new InvalidOperationException("The start page and the hidden pages are set before BuildAsync.");
        }
    }

    #endregion

    #region Aliases

    /// <summary>The part of About that holds the licenses: the value of <see cref="AboutPageParameters.Part"/> that the
    /// alias
    /// <see cref="BasePages.LicensesId"/> opens.</summary>
    /// <remarks>Sync: <c>AboutPage.LicensesPart</c> (AboutPage.razor.cs) and the alias query <c>?part=licenses</c> of
    /// <c>PageHost._LicensesPartQuery</c> (NetworkInspector.BaseApp, which cannot reference this member).</remarks>
    internal const string LicensesPart = "licenses";

    /// <summary>Where the alias <see cref="BasePages.LicensesId"/> leads: About with its licenses part, in the compact
    /// JSON form that
    /// <c>ui.navigate</c> stores for <see cref="AboutPageParameters"/>.</summary>
    private static readonly PageRef _LicensesAlias = new(BasePages.AboutId, "{\"part\":\"" + LicensesPart + "\"}");

    /// <summary>Resolves a page id that is no page of its own but an alias of another page with fixed parameters:
    /// <c>licenses</c>
    /// opens About at its licenses part, so links, saved addresses, agents, and the base's own actions that name
    /// <c>licenses</c>
    /// reach the licenses. The alias is not listed by <see cref="Visible"/> or <c>ui.pages</c>, cannot be hidden on its
    /// own, and cannot be
    /// taken by an added page.</summary>
    /// <param name="id">The requested page id (ordinal).</param>
    /// <param name="target">The page and the parameters JSON the alias opens, when it is one.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is an alias.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <remarks>Only <c>ui.navigate</c>, <see cref="Hide"/>, and the restore of the UI state file (an open page saved
    /// as
    /// <c>licenses</c>) resolve aliases. <see cref="TryGetVisible"/> does not: its callers keep the id they pass (a
    /// popup's page, a
    /// plugin's new page), and an alias stored as a page id would name no page. Cost: one ordinal comparison.</remarks>
    internal static bool TryResolveAlias(string id, [NotNullWhen(true)] out PageRef? target)
    {
        ArgumentNullException.ThrowIfNull(id);
        target = string.Equals(id, BasePages.LicensesId, StringComparison.Ordinal)
            ? _LicensesAlias
            : null;
        return target is not null;
    }

    #endregion

    #region Composition

    /// <summary>Freezes the start page and the hidden pages and checks that the start page is visible.</summary>
    /// <param name="problem"><c>The start page {id} is no visible page.</c></param>
    /// <returns><see langword="false"/> when the start page is not visible.</returns>
    internal bool TryFreeze([NotNullWhen(false)] out string? problem)
    {
        _Frozen = true;
        string start = StartPage;
        if (!Visible.Any(page => string.Equals(page.Id, start, StringComparison.Ordinal)))
        {
            problem = Invariant($"The start page {start} is no visible page.");
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>Attaches the hub and the containment: a disabled plugin changes the availability of its
    /// pages.</summary>
    /// <param name="messages">The sink of a throwing handler.</param>
    /// <param name="containment">The containment.</param>
    internal void Attach(IMessageSink messages, PluginContainment containment)
    {
        _Messages = messages;
        containment.Disabled += (_, _) => _RaiseChanged();
    }

    /// <summary>A visible page by id.</summary>
    /// <param name="id">The id.</param>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when visible.</returns>
    internal bool TryGetVisible(string id, [NotNullWhen(true)] out PageDeclaration? page)
    {
        page = Volatile.Read(ref _Pages).FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison
            .Ordinal));
        if (page is not null && _Hidden.Contains(page.Id))
        {
            page = null;
        }

        return page is not null;
    }

    /// <summary>The refusal of a page id that is no visible page: <c>Unknown page '{id}'. Pages: {visible ids}.</c>,
    /// naming the
    /// parameter <c>page</c>. One sentence for every command that takes a page (<c>ui.navigate</c>,
    /// <c>ui.popup.open</c>).</summary>
    /// <param name="id">The refused id, as the caller sent it (clipped in the sentence).</param>
    /// <returns><c>InvalidParameters</c> naming <c>page</c>.</returns>
    /// <remarks>Cost: one join over the visible pages; only a refusal pays it.</remarks>
    internal CommandError UnknownPage(string id) => new(CommandErrorCode.InvalidParameters,
        Invariant($"Unknown page '{StrictParameters.Clip(id)}'. Pages: {string.Join(", ", Visible.Select(static visible => visible.Id))}."), "page");

    /// <summary>The most characters of an address text a sentence shows before it ends the text with
    /// <c>…</c>.</summary>
    /// <remarks>A display rule, not a limit: the text was already read whole and bounded by the request size; the cut
    /// only keeps a
    /// sentence readable.</remarks>
    internal const int DisplayCut = 64;

    /// <summary>The check of the Settings page's parameters that the strict read cannot make: the tab must be a scope
    /// that exists
    /// now. The group is not checked: the page names an unknown group itself.</summary>
    /// <param name="parameters">The parameters as read strictly.</param>
    /// <param name="tabs">The scopes that have a tab now (<see cref="SettingsService.Scopes"/>).</param>
    /// <returns>Null when the tab is absent or names a scope of <paramref name="tabs"/> (ordinal, as the page
    /// compares); else
    /// <c>InvalidParameters</c> naming <c>tab</c> with <see cref="UnknownSettingsTab"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Why refuse at all: an agent that sends a wrong tab learns it from the answer, instead of a window that
    /// shows another
    /// tab. Cost: one pass over the scopes, a short list.</remarks>
    internal static CommandError? CheckSettingsParameters(SettingsPageParameters parameters,
        IReadOnlyList<SettingScopeId> tabs)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(tabs);
        if (parameters.Tab is not { } tab)
        {
            return null;
        }

        foreach (SettingScopeId scope in tabs)
        {
            if (string.Equals(scope.ToString(), tab, StringComparison.Ordinal))
            {
                return null;
            }
        }

        return new CommandError(CommandErrorCode.InvalidParameters, UnknownSettingsTab(tab), "tab");
    }

    /// <summary>The check of the About page's parameters that the strict read cannot make: the part must be one the
    /// page has, which
    /// is <see cref="LicensesPart"/> only.</summary>
    /// <param name="parameters">The parameters as read strictly.</param>
    /// <returns>Null when the part is absent or <see cref="LicensesPart"/> (ordinal); else <c>InvalidParameters</c>
    /// naming <c>part</c>
    /// with <see cref="UnknownAboutPart"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is null.</exception>
    /// <remarks>Why refuse at all: an agent that sends a wrong part learns it and the allowed value from the answer,
    /// instead of a
    /// window that shows the top of the page; the same rule as the Settings tab
    /// (<see cref="CheckSettingsParameters"/>).</remarks>
    internal static CommandError? CheckAboutParameters(AboutPageParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return parameters.Part is not { } part || string.Equals(part, LicensesPart, StringComparison.Ordinal)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters, UnknownAboutPart(part), "part");
    }

    /// <summary>
    /// The sentence of an About part the page does not have: <c>The About page has no part "{part}"; the allowed part
    /// is
    /// "licenses".</c></summary>
    /// <param name="part">The part text as the caller sent it (untrusted).</param>
    /// <returns>The sentence with the part cut by <see cref="CutForDisplay"/>.</returns>
    /// <remarks>Security: the part is caller text; the sentence carries at most <see cref="DisplayCut"/> characters of
    /// it, and every
    /// client shows it as text, never as markup.</remarks>
    internal static string UnknownAboutPart(string part) =>
        Invariant($"The About page has no part \"{CutForDisplay(part)}\"; the allowed part is \"{LicensesPart}\".");

    /// <summary>The sentence of a Settings tab no scope has: <c>There is no settings tab "{tab}".</c></summary>
    /// <param name="tab">The tab text as the caller sent it (untrusted).</param>
    /// <returns>The sentence with the tab cut by <see cref="CutForDisplay"/>.</returns>
    /// <remarks>Security: the tab is caller text; the sentence carries at most <see cref="DisplayCut"/> characters of
    /// it, and every
    /// client shows it as text, never as markup.</remarks>
    internal static string UnknownSettingsTab(string tab) => Invariant($"There is no settings tab \"{CutForDisplay(tab)}\".");

    /// <summary>An address text for a sentence: whole up to <see cref="DisplayCut"/> characters, else its first 64
    /// characters and
    /// <c>…</c> without splitting a UTF-16 surrogate pair.</summary>
    /// <param name="text">The text (untrusted).</param>
    /// <returns>The text to show.</returns>
    internal static string CutForDisplay(string text) => TextClip.WithEllipsis(text, DisplayCut);

    /// <summary>The availability of a page: its delegate, or always enabled.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The availability.</returns>
    internal static PageAvailability AvailabilityOf(PageDeclaration page) => page.Availability is { } availability
        ? availability()
        : new PageAvailability(true, null);

    /// <summary>Wraps a plugin page's availability: a disabled plugin's page shows the disabled text and no plugin code
    /// runs; the
    /// author's delegate runs bounded on a pool thread, and a reader gets the last finished answer (see
    /// <see cref="GuardedAvailability"/>).</summary>
    /// <param name="containment">The containment.</param>
    /// <param name="pluginName">The unique plugin name.</param>
    /// <param name="pageId">The page id.</param>
    /// <param name="author">The plugin's delegate, or null.</param>
    /// <returns>The guarded delegate.</returns>
    internal Func<PageAvailability> Guarded(PluginContainment containment, string pluginName, string pageId,
        Func<PageAvailability>? author) =>
        new GuardedAvailability(containment, pluginName, pageId, author, _RaiseChanged).Read;

    /// <summary>Raises <see cref="PagesChanged"/> outside any lock.</summary>
    private void _RaiseChanged()
    {
        if (_Messages is { } messages)
        {
            SafeEvents.Raise(PagesChanged, this, messages, "ui", "PageRegistry.PagesChanged");
            return;
        }

        PagesChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion
}

/// <summary>The parameters of the Settings page: the tab to show, a search text, and the group to open.</summary>
/// <param name="Tab">The scope text form of the tab (<c>application</c>, <c>profile</c>, <c>counter:2</c>), or null for
/// Profile, the first tab.
/// <c>ui.navigate</c> refuses a tab no scope has now (<see cref="PageRegistry.CheckSettingsParameters"/>).</param>
/// <param name="Search">The search text, or null.</param>
/// <param name="Group">The key of the group to open (<c>counter</c>, <c>limits</c>, <c>plugin:{name}</c>), or null; the
/// page opens
/// only that group. An unknown group is not refused: the page names it.</param>
/// <remarks>The address carries the same members by their camel-case names:
/// <c>settings?tab=counter:1&amp;group=counter&amp;search=step</c>.</remarks>
public sealed record SettingsPageParameters(string? Tab = null, string? Search = null, string? Group = null);

/// <summary>The parameters of the About page: the part to show.</summary>
/// <param name="Part">The part of the page to show: <c>licenses</c> (the components), or null for the top of the page.
/// The alias
/// page <see cref="BasePages.LicensesId"/> opens About with <c>licenses</c>. <c>ui.navigate</c> refuses any other part
/// (<see cref="PageRegistry.CheckAboutParameters"/>).</param>
/// <remarks>The address carries the member by its camel-case name: <c>about?part=licenses</c>.</remarks>
public sealed record AboutPageParameters(string? Part = null);

/// <summary>The base pages, owner <c>Base</c>, in rail order: Welcome first among the working pages, then the fixed
/// lower block of the
/// page rail, Messages, Jobs, Commands, Plugins, Settings, About. The licenses are a part of About; the id
/// <c>licenses</c> is its
/// alias (<see cref="LicensesId"/>). Immutable; thread-safe.</summary>
/// <remarks>
/// Sync: the icon names with the <c>Icons</c> constants of the web package, which the core cannot reference; the lower
/// block
/// with <c>MenuOrder</c> and <c>PageRail</c> of the web package and the base page table of its README (§
/// Shell).</remarks>
public static class BasePages
{
    /// <summary>The owner of the base pages (and of every base command); the shell ranks base pages by it.</summary>
    public const string Owner = BaseCommandSet.Owner;

    /// <summary>The start page id of the base.</summary>
    public const string WelcomeId = "welcome";

    /// <summary>The Messages page id; also the key of its details panel (open state, stored share).</summary>
    public const string MessagesId = "messages";

    /// <summary>The Jobs page id; also the key of its details panel.</summary>
    public const string JobsId = "jobs";

    /// <summary>The Commands page id; also the key of its details panel.</summary>
    public const string CommandsId = "commands";

    /// <summary>The Plugins page id; also the key of its details panel.</summary>
    public const string PluginsId = "plugins";

    /// <summary>The alias id <c>licenses</c>: <c>ui.navigate</c> and the address <c>/licenses</c> open About at
    /// its licenses part (<c>{"part":"licenses"}</c>). It is no page of its own: not listed, and hiding it is refused
    /// like hiding
    /// About.</summary>
    /// <seealso cref="AboutPageParameters"/>
    public const string LicensesId = "licenses";

    /// <summary>The About page id; it holds the licenses and cannot be hidden.</summary>
    public const string AboutId = "about";

    /// <summary>Every base page in rail order, by <see cref="PageDeclaration.Order"/>: the lower block ends with
    /// Plugins, Settings, and
    /// About, so the application-wide pages sit at the rail's foot. Two of them take typed parameters: Settings
    /// (<see cref="SettingsPageParameters"/>) and About (<see cref="AboutPageParameters"/>).</summary>
    public static IReadOnlyList<PageDeclaration> All { get; } =
    [
        _Page(WelcomeId, LocalText.Of<BaseTexts>(static t => t.WelcomeTitle),
            LocalText.Of<BaseTexts>(static t => t.WelcomeDescription), 0, "house", false),
        _Page(MessagesId, LocalText.Of<BaseTexts>(static t => t.MessagesTitle),
            LocalText.Of<BaseTexts>(static t => t.MessagesDescription), 10, "message-square", false),
        _Page(JobsId, LocalText.Of<BaseTexts>(static t => t.JobsTitle),
            LocalText.Of<BaseTexts>(static t => t.JobsDescription), 20, "list-checks", false),
        _Page(CommandsId, LocalText.Of<BaseTexts>(static t => t.CommandsTitle),
            LocalText.Of<BaseTexts>(static t => t.CommandsDescription), 30, "terminal", false),
        _Page(PluginsId, LocalText.Of<BaseTexts>(static t => t.PluginsTitle),
            LocalText.Of<BaseTexts>(static t => t.PluginsDescription), 40, "puzzle", false),
        new("settings", LocalText.Of<BaseTexts>(static t => t.SettingsTitle), "settings", MenuPlace.Base, 50, false,
            typeof(SettingsPageParameters),
            BaseCommandSet.Owner)
        {
            Description = LocalText.Of<BaseTexts>(static t => t.SettingsDescription),
        },
        new(AboutId, LocalText.Of<BaseTexts>(static t => t.AboutTitle), "info", MenuPlace.Base, 70, true,
            typeof(AboutPageParameters),
            BaseCommandSet.Owner)
        {
            Description = LocalText.Of<BaseTexts>(static t => t.AboutDescription),
        },
    ];

    /// <summary>The ids of the base pages, in rail order.</summary>
    public static IReadOnlyList<string> AllIds { get; } = [.. All.Select(static page => page.Id)];

    /// <summary>One base page.</summary>
    /// <param name="id">The id.</param>
    /// <param name="title">The title.</param>
    /// <param name="description">What the page is for.</param>
    /// <param name="order">The order.</param>
    /// <param name="icon">The icon.</param>
    /// <param name="beforeAcceptance">Whether it opens before acceptance.</param>
    /// <returns>The declaration.</returns>
    private static PageDeclaration _Page(string id, LocalText title, LocalText description, int order, string icon,
        bool beforeAcceptance) =>
        new(id, title, icon, MenuPlace.Base, order, beforeAcceptance, null, BaseCommandSet.Owner)
        {
            Description = description,
        };
}

/// <summary>The availability of one plugin page: a reader gets the last finished answer at once and never waits for
/// plugin code;
/// at most one bounded call per page runs at a time. Thread-safe: the answer is published by a volatile write of an
/// immutable
/// box, the running call is one compare-exchange flag.</summary>
/// <param name="containment">The containment that bounds the call.</param>
/// <param name="pluginName">The unique plugin name.</param>
/// <param name="pageId">The page id.</param>
/// <param name="author">The plugin's delegate, or null for always available.</param>
/// <param name="changed">Raises <see cref="PageRegistry.PagesChanged"/> when a finished answer turns the page on or
/// off.</param>
/// <remarks>Security: availability is read on queue <c>app</c> (<c>ui.pages</c>, <c>ui.navigate</c>) and while a window
/// renders its
/// menu. Threat: a delegate that never returns blocks every untargeted changing command or freezes a window.
/// Mitigation: the call
/// runs through <see cref="PluginContainment.RunAsync{T}"/>, which abandons it at <c>plugins.callTimeout</c>; readers
/// see the last
/// answer. Rejected: the inline read with exceptions contained only. Residual risk: the first read after the start
/// shows the page
/// available until the first answer arrives; a reason text that changes while the page stays on or off shows on the
/// next render.
/// Perf: no allocation on a read; a box per finished answer.</remarks>
internal sealed class GuardedAvailability(PluginContainment containment, string pluginName, string pageId,
    Func<PageAvailability>? author,
    Action changed)
{
    /// <summary>The last finished answer; published by Volatile. The first render shows the page available.</summary>
    private Answer _Last = new(new PageAvailability(true, null));

    /// <summary>1 while a bounded call runs; changed by compare-exchange only.</summary>
    private int _Busy;

    /// <summary>The page's availability now: the disabled text for a disabled plugin, else the last finished answer;
    /// starts a new
    /// bounded call when none runs.</summary>
    /// <returns>The availability.</returns>
    internal PageAvailability Read()
    {
        // A disabled plugin first: its page is shown as not available with the stored reason, and no plugin code runs.
        if (containment.IsDisabled(pluginName, out string? text))
        {
            return new PageAvailability(false, LocalText.Fixed(text));
        }

        if (author is null)
        {
            return new PageAvailability(true, null);
        }

        // Perf/Security: never more than one plugin call per page at a time, and the caller never waits for it.
        if (Interlocked.CompareExchange(ref _Busy, 1, 0) == 0)
        {
            _ = _RefreshAsync(author);
        }

        return Volatile.Read(ref _Last).Value;
    }

    /// <summary>Runs the author's delegate bounded and publishes the answer; a throw or a timeout makes the page not
    /// available.</summary>
    /// <param name="read">The author's delegate.</param>
    /// <returns>A task that never faults (the containment reports the failure).</returns>
    private async Task _RefreshAsync(Func<PageAvailability> read)
    {
        try
        {
            PluginCallResult<Answer> call = await containment.RunAsync(pluginName, Invariant($"page {pageId} availability"),
                () => new Answer(read())).ConfigureAwait(false);
            PageAvailability next = call.Succeeded
                ? call.Value!.Value // Non-null: a succeeded call carries the box.
                : new PageAvailability(false, LocalText.Fixed(Invariant($"The page {pageId} could not check its availability: see the Messages page")));
            Answer previous = Interlocked.Exchange(ref _Last, new Answer(next));

            // Only an answer that turns the page on or off renders the windows again: comparing the reason texts would
            // need the
            // text registry, and a new text object per call would render without end.
            if (previous.Value.Enabled != next.Enabled || previous.Value.Reason is null != next.Reason is null)
            {
                changed();
            }
        }
        finally
        {
            Volatile.Write(ref _Busy, 0);
        }
    }

    /// <summary>One finished answer as a reference, so it is published with one volatile write.</summary>
    /// <param name="Value">The availability.</param>
    private sealed record Answer(PageAvailability Value);
}
