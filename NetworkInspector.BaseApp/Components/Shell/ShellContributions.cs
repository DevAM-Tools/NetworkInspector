// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>One welcome item of the application or a plugin.</summary>
/// <param name="Id">The item id, unique among the welcome items.</param>
/// <param name="Order">The position; ties by add sequence.</param>
/// <param name="Component">The component that renders it.</param>
/// <param name="Owner">The application owner or the unique plugin name.</param>
/// <param name="OwnerName">The name shown in messages: the application's display name or the plugin's UI name.</param>
internal sealed record ItemContribution(string Id, int Order, Type Component, string Owner, string OwnerName);

/// <summary>One app menu entry of the application or a plugin.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="OwnerName">The application's display name or the plugin's UI name (the label and badge of the plugin's
/// branch).</param>
/// <param name="FromPlugin">Whether a plugin added it: its path lies inside the plugin's branch.</param>
internal sealed record MenuContribution(AppMenuEntry Entry, string OwnerName, bool FromPlugin);

/// <summary>One submenu declaration of the application or a plugin: the parts of the submenu its path names.</summary>
/// <param name="Submenu">The declaration; its path is checked already.</param>
/// <param name="OwnerName">The application's display name or the plugin's UI name (the source of an unknown icon's
/// Warning).</param>
/// <param name="FromPlugin">Whether a plugin declared it: its path lies inside the plugin's branch.</param>
/// <param name="Owner">The application's owner text, or the plugin's unique name, which keys the plugin's
/// branch.</param>
/// <seealso cref="MenuContribution"/>
internal sealed record SubmenuContribution(AppMenuSubmenu Submenu, string OwnerName, bool FromPlugin, string Owner);

/// <summary>One guide of the application under Help in the app menu, between Welcome and Licenses.</summary>
/// <param name="Key">The guide key, 1 to 64 characters, unique among guides (the node key
/// <c>help/guide/{key}</c>).</param>
/// <param name="Label">The shown text.</param>
/// <param name="CommandName">The command the entry runs with origin Ui.</param>
/// <param name="ParametersJson">Its parameters as JSON, or null for <c>{}</c>.</param>
/// <param name="Owner">The owner text (the application's owner).</param>
internal sealed record GuideContribution(string Key, LocalText Label, string CommandName, string? ParametersJson,
    string Owner);

/// <summary>Status, app menu (entries and submenu declarations), guide, welcome, and about contributions; failed items
/// and warned icons are remembered for the
/// run.</summary>
/// <remarks>Thread-safe: one immutable snapshot swapped under <c>_Gate</c> (writers are the builder and plugin commits,
/// rare);
/// readers take the snapshot reference lock-free and allocate nothing. The failed-item and warned-icon sets are
/// <see cref="ImmutableHashSet{T}"/> swapped with <see cref="Interlocked.CompareExchange{T}(ref T, T, T)"/>, so two
/// windows that
/// fail the same item at once emit one Error. <see cref="Changed"/> is raised outside the lock.
/// <see cref="StatusRefresh"/> is a
/// plain event: its add and remove are the compiler's lock-free swaps, and <see cref="SignalStatus"/> reads the
/// delegate once.</remarks>
/// <seealso cref="StatusItem"/>
internal sealed class ShellContributions
{
    /// <summary>Guards the writers; readers never take it.</summary>
    private readonly Lock _Gate = new();

    /// <summary>The contributions now.</summary>
    private Snapshot _Now = new([], [], [], null, [], []);

    /// <summary>Item ids that failed once in this run.</summary>
    private ImmutableHashSet<string> _Failed = ImmutableHashSet.Create<string>(StringComparer.Ordinal);

    /// <summary>Unknown icon names reported once in this run.</summary>
    private ImmutableHashSet<string> _WarnedIcons = ImmutableHashSet.Create<string>(StringComparer.Ordinal);

    /// <summary>The declared status items: by priority, highest first, ties by declaration order.</summary>
    internal ImmutableArray<StatusItem> Status => Volatile.Read(ref _Now).Status;

    /// <summary>The app menu entries in add order.</summary>
    internal ImmutableArray<MenuContribution> Menu => Volatile.Read(ref _Now).Menu;

    /// <summary>The app menu submenu declarations in add order (the application's, then each plugin's at its
    /// commit).</summary>
    internal ImmutableArray<SubmenuContribution> Submenus => Volatile.Read(ref _Now).Submenus;

    /// <summary>The welcome contents in add order (the application's first).</summary>
    internal ImmutableArray<ItemContribution> Welcome => Volatile.Read(ref _Now).Welcome;

    /// <summary>The about content of the application, or null.</summary>
    internal Type? About => Volatile.Read(ref _Now).About;

    /// <summary>The application's guides under Help, in add order.</summary>
    internal ImmutableArray<GuideContribution> Guides => Volatile.Read(ref _Now).Guides;

    /// <summary>Raised after a plugin commit added contributions.</summary>
    internal event EventHandler? Changed;

    /// <summary>Raised on any thread when a status item asks to be read again (<see cref="StatusItem.Refresh"/>); each
    /// window's bar
    /// subscribes its refresh coalescer, which never blocks.</summary>
    internal event Action? StatusRefresh;

    /// <summary>Asks every window's bar to read its status items again; the signal of every
    /// <see cref="StatusItem"/>.</summary>
    /// <remarks>Perf: one delegate call per subscribed window, no allocation; a burst of signals costs each window at
    /// most one read
    /// per interval of its coalescer.</remarks>
    internal void SignalStatus() => StatusRefresh?.Invoke();

    /// <summary>Adds the parts of one owner at once: the application at build, a plugin at commit.</summary>
    /// <param name="status">Status items.</param>
    /// <param name="menu">App menu entries.</param>
    /// <param name="welcome">Welcome contents.</param>
    /// <param name="raise">Whether to raise <see cref="Changed"/> (a plugin commit while windows may be open).</param>
    /// <param name="submenus">App menu submenu declarations, or null for none.</param>
    /// <exception cref="ArgumentException">A status id is taken (the sentence names both owners); nothing was
    /// added.</exception>
    internal void Add(IReadOnlyList<StatusItem> status, IReadOnlyList<MenuContribution> menu,
        IReadOnlyList<ItemContribution> welcome,
        bool raise, IReadOnlyList<SubmenuContribution>? submenus = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(welcome);
        submenus ??= [];
        if (status.Count + menu.Count + welcome.Count + submenus.Count == 0)
        {
            return;
        }

        lock (_Gate)
        {
            Snapshot now = _Now;
            CheckStatusIds(now.Status, status);
            Volatile.Write(ref _Now, now with
            {
                Status = _Ordered(now.Status, status),
                Menu = now.Menu.AddRange(menu),
                Submenus = now.Submenus.AddRange(submenus),
                Welcome = now.Welcome.AddRange(welcome),
            });
        }

        if (raise)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Adds the application's guides (builder time; plugins add none).</summary>
    /// <param name="guides">The guides in add order; their keys are unique (the builder checked them).</param>
    internal void AddGuides(IReadOnlyList<GuideContribution> guides)
    {
        ArgumentNullException.ThrowIfNull(guides);
        if (guides.Count == 0)
        {
            return;
        }

        lock (_Gate)
        {
            Volatile.Write(ref _Now, _Now with { Guides = _Now.Guides.AddRange(guides) });
        }
    }

    /// <summary>Sets the application's about content (builder time).</summary>
    /// <param name="component">The component.</param>
    internal void SetAbout(Type component)
    {
        ArgumentNullException.ThrowIfNull(component);
        lock (_Gate)
        {
            Volatile.Write(ref _Now, _Now with { About = component });
        }
    }

    /// <summary>Records the first failure of an item; true only the first time (one Error per item and run).</summary>
    /// <param name="itemId">The item id.</param>
    /// <returns><see langword="true"/> the first time.</returns>
    internal bool TryMarkFailed(string itemId) => _TryAdd(ref _Failed, itemId);

    /// <summary>Whether an item failed in this run.</summary>
    /// <param name="itemId">The item id.</param>
    /// <returns><see langword="true"/> when it failed.</returns>
    internal bool IsFailed(string itemId) => Volatile.Read(ref _Failed).Contains(itemId);

    /// <summary>Records that the unknown icon <paramref name="name"/> was reported; true only the first time.</summary>
    /// <param name="name">The icon name.</param>
    /// <returns><see langword="true"/> the first time.</returns>
    internal bool TryMarkIconWarned(string name) => _TryAdd(ref _WarnedIcons, name);

    /// <summary>Merges new items into the bar: by priority, highest first, then by add sequence (the old items keep
    /// theirs, the new
    /// ones follow).</summary>
    /// <param name="existing">The bar.</param>
    /// <param name="added">The new items.</param>
    /// <returns>The merged bar.</returns>
    /// <remarks>Perf: LINQ and a new array per call are fine here: it runs once per build or plugin commit, never per
    /// render.</remarks>
    private static ImmutableArray<StatusItem> _Ordered(ImmutableArray<StatusItem> existing,
        IReadOnlyList<StatusItem> added) =>
        [.. existing.Concat(added).Select(static (item, index) => (item, index)).OrderByDescending(static pair => pair
            .item.Priority)
            .ThenBy(static pair => pair.index).Select(static pair => pair.item)];

    /// <summary>Adds a value to a swapped set; true when this call added it.</summary>
    /// <param name="set">The set field.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when added by this call.</returns>
    private static bool _TryAdd(ref ImmutableHashSet<string> set, string value)
    {
        while (true)
        {
            ImmutableHashSet<string> current = Volatile.Read(ref set);
            if (current.Contains(value))
            {
                return false;
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref set, current.Add(value), current), current))
            {
                return true;
            }
        }
    }

    /// <summary>Refuses a status item id that is taken in the bar or twice in the new items, naming both
    /// owners.</summary>
    /// <param name="existing">The bar (or the items staged before).</param>
    /// <param name="added">The new items.</param>
    /// <exception cref="ArgumentException">An id is taken:
    /// <c>The status item {id} of {owner} is taken by {owner}.</c></exception>
    /// <remarks>Also the check of <see cref="ShellBuilder.AddStatusItem"/>, so the application and a plugin read the
    /// same sentence.</remarks>
    internal static void CheckStatusIds(IReadOnlyList<StatusItem> existing, IReadOnlyList<StatusItem> added)
    {
        Dictionary<string, StatusItem> ids = new(existing.Count + added.Count, StringComparer.Ordinal);
        foreach (StatusItem item in existing)
        {
            ids[item.Id] = item;
        }

        foreach (StatusItem item in added)
        {
            if (!ids.TryAdd(item.Id, item))
            {
                throw new ArgumentException(Invariant($"The status item {item.Id} of {item.OwnerName} is taken by {ids[item.Id].OwnerName}."),
                    nameof(added));
            }
        }
    }

    /// <summary>The contributions at one moment. Immutable.</summary>
    /// <param name="Status">Status items by priority.</param>
    /// <param name="Menu">App menu entries in add order.</param>
    /// <param name="Welcome">Welcome contents in add order.</param>
    /// <param name="About">The application's about content, or null.</param>
    /// <param name="Guides">The application's guides in add order.</param>
    /// <param name="Submenus">App menu submenu declarations in add order.</param>
    private sealed record Snapshot(ImmutableArray<StatusItem> Status, ImmutableArray<MenuContribution> Menu,
        ImmutableArray<ItemContribution> Welcome,
        Type? About, ImmutableArray<GuideContribution> Guides, ImmutableArray<SubmenuContribution> Submenus);
}
