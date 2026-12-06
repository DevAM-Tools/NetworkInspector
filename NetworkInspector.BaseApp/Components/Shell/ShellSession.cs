// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>One per-window notice: text, an optional action label and callback, and a close button.</summary>
/// <param name="Id">The notice id; adding the same id again replaces the notice.</param>
/// <param name="Text">The text.</param>
/// <param name="ActionLabel">The label of the action button, or null.</param>
/// <param name="Action">The action, or null.</param>
internal sealed record ShellNotice(string Id, string Text, string? ActionLabel, Func<Task>? Action);

/// <summary>View details of one window that are never shared with other windows: the one open popover,
/// the drawer, document visibility, notices, the open and the maximized details panels.</summary>
/// <remarks>Registered scoped (one per circuit). Used on the circuit's dispatcher only; not thread-safe by design,
/// except
/// <see cref="Visible"/>, which a refresh timer reads from a pool thread (a volatile flag), and
/// <see cref="BecameVisible"/>,
/// whose add and remove are the compiler's thread-safe event accessors.</remarks>
internal sealed class ShellSession
{
    /// <summary>The longest notice list; an older notice drops out when a new one would pass it.</summary>
    private const int _MaxNotices = 8;

    /// <summary>The notices, newest last.</summary>
    private readonly List<ShellNotice> _Notices = [];

    /// <summary>Whether the document is visible; read by refresh timers on pool threads.</summary>
    private volatile bool _Visible = true;

    /// <summary>The page ids whose details panel is open in this window. A plain set: only the circuit's dispatcher
    /// touches it.</summary>
    private readonly HashSet<string> _DetailsOpen = new(StringComparer.Ordinal);

    /// <summary>The page ids whose details panel is maximized in this window. A plain set: only the circuit's
    /// dispatcher touches it.</summary>
    private readonly HashSet<string> _DetailsMaximized = new(StringComparer.Ordinal);

    /// <summary>The id of the open popover, or null.</summary>
    internal string? OpenPopover { get; private set; }

    /// <summary>Whether the drawer is open (phones).</summary>
    internal bool DrawerOpen { get; set; }

    /// <summary>Whether the document is visible.</summary>
    internal bool Visible => _Visible;

    /// <summary>The notices, oldest first.</summary>
    internal IReadOnlyList<ShellNotice> Notices => _Notices;

    /// <summary>Raised on the dispatcher after any change.</summary>
    internal event Action? Changed;

    /// <summary>Raised when the document became visible again; refresh coalescers signal on it.</summary>
    internal event Action? BecameVisible;

    /// <summary>Opens <paramref name="id"/> and closes any other popover: one popover per window; the open one
    /// closes.</summary>
    /// <param name="id">The popover id.</param>
    internal void TogglePopover(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        OpenPopover = string.Equals(OpenPopover, id, StringComparison.Ordinal)
            ? null
            : id;
        Changed?.Invoke();
    }

    /// <summary>Closes the open popover; nothing when none is open.</summary>
    internal void ClosePopover()
    {
        if (OpenPopover is null)
        {
            return;
        }

        OpenPopover = null;
        Changed?.Invoke();
    }

    /// <summary>Opens or closes the drawer.</summary>
    /// <param name="open">Whether it is open.</param>
    internal void SetDrawer(bool open)
    {
        if (DrawerOpen == open)
        {
            return;
        }

        DrawerOpen = open;
        Changed?.Invoke();
    }

    /// <summary>Closes the drawer.</summary>
    internal void CloseDrawer() => SetDrawer(false);

    /// <summary>Records the document visibility; becoming visible raises <see cref="BecameVisible"/>.</summary>
    /// <param name="visible">Whether the document is visible.</param>
    internal void SetVisible(bool visible)
    {
        if (_Visible == visible)
        {
            return;
        }

        _Visible = visible;
        Changed?.Invoke();
        if (visible)
        {
            BecameVisible?.Invoke();
        }
    }

    /// <summary>Adds a notice; a notice of the same id is replaced; the oldest drops out past eight.</summary>
    /// <param name="notice">The notice.</param>
    internal void AddNotice(ShellNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        _ = _Notices.RemoveAll(existing => string.Equals(existing.Id, notice.Id, StringComparison.Ordinal));
        _Notices.Add(notice);
        if (_Notices.Count > _MaxNotices)
        {
            _Notices.RemoveAt(0);
        }

        Changed?.Invoke();
    }

    /// <summary>Removes a notice; nothing when it is not shown.</summary>
    /// <param name="id">The notice id.</param>
    internal void RemoveNotice(string id)
    {
        if (_Notices.RemoveAll(existing => string.Equals(existing.Id, id, StringComparison.Ordinal)) > 0)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Whether the details panel of a page is open in this window. The open state belongs to the window, as
    /// the selection
    /// does: another window keeps its own, and a reload starts closed; only the panel's height share is shared (the UI
    /// state part
    /// <c>ui.detailsShares</c>).</summary>
    /// <param name="page">The page id (ordinal).</param>
    /// <returns><see langword="true"/> after <see cref="SetDetailsOpen"/> recorded the page as open;
    /// <see langword="false"/> for a
    /// page never opened in this window.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    /// <seealso cref="DetailsPanel{TItem}"/>
    internal bool IsDetailsOpen(string page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _DetailsOpen.Contains(page);
    }

    /// <summary>Records whether the details panel of a page is open in this window; recording the state it has already
    /// changes
    /// nothing. Raises no <see cref="Changed"/>: only the panel of that page reads the state, and it renders
    /// itself.</summary>
    /// <param name="page">The page id (ordinal).</param>
    /// <param name="open">Whether the panel is open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    internal void SetDetailsOpen(string page, bool open)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (open)
        {
            _ = _DetailsOpen.Add(page);
        }
        else
        {
            _ = _DetailsOpen.Remove(page);
        }
    }

    /// <summary>Whether the details panel of a page is maximized in this window: it takes the whole list area while
    /// open. The state
    /// belongs to the window and the page as the open state does, and it outlives a close: the next open of that page
    /// is maximized
    /// again. The panel keeps it over a reload in the tab's session storage and records it here again after the reload
    /// (<see cref="DetailsPanel{TItem}"/>).</summary>
    /// <param name="page">The page id (ordinal).</param>
    /// <returns><see langword="true"/> after <see cref="SetDetailsMaximized"/> recorded the page as maximized;
    /// <see langword="false"/>
    /// for a page never maximized in this window.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    /// <seealso cref="IsDetailsOpen"/>
    internal bool IsDetailsMaximized(string page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _DetailsMaximized.Contains(page);
    }

    /// <summary>Records whether the details panel of a page is maximized in this window; recording the state it has
    /// already changes
    /// nothing. Raises no <see cref="Changed"/>: only the panel of that page reads the state, and it renders
    /// itself.</summary>
    /// <param name="page">The page id (ordinal).</param>
    /// <param name="maximized">Whether the panel is maximized.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    internal void SetDetailsMaximized(string page, bool maximized)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (maximized)
        {
            _ = _DetailsMaximized.Add(page);
        }
        else
        {
            _ = _DetailsMaximized.Remove(page);
        }
    }
}
