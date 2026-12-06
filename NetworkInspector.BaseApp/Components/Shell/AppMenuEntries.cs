// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The application's app menu entries while it runs: <see cref="Add"/> adds one to every window's menu, and
/// disposing the
/// returned handle removes it again. The entries built with <see cref="ShellBuilder.AddMenuEntry"/> stay; these come
/// after them in
/// their branch, under the same rules (path, parts, groups).</summary>
/// <remarks>Singleton of the web host (inject it); only the application adds here: a plugin adds its entries at its
/// commit, and an
/// entry whose owner is a plugin's unique name is refused. Thread-safe: the entries are one array, never changed in
/// place, swapped by
/// <see cref="Interlocked.CompareExchange{T}(ref T, T, T)"/>, so adds and removals from any thread never lose one
/// another, and each
/// window reads the array lock-free when its menu builds; <see cref="Changed"/> is raised after each swap, outside any
/// lock. Cost: an
/// add or a removal copies the array (a cold path: a few entries per user action).
/// Sync: NetworkInspector.BaseApp/README.md § App menu (live entries and the snippet).</remarks>
/// <example>
/// <code>
/// IDisposable entry = menu.Add(new AppMenuEntry("Sample/Counters/Counter 3", label, "ui.navigate",
/// "{\"page\":\"counter\"}", app));
/// entry.Dispose();   // removes it from every window
/// </code>
/// </example>
/// <seealso cref="AppMenuEntry"/>
/// <seealso cref="AppMenuTree"/>
public sealed class AppMenuEntries
{
    #region Configuration and state

    /// <summary>The refusal of an entry whose owner is a plugin.</summary>
    internal const string OnlyApplication = "Only the application adds app menu entries while running; plugins add theirs at commit.";

    /// <summary>The source of the Error of a throwing <see cref="Changed"/> handler.</summary>
    private const string _Source = "Shell";

    /// <summary>The build-time contributions, which a runtime entry must not collide with.</summary>
    private readonly ShellContributions _Shell;

    /// <summary>The composition of the run, or null before it is composed (no plugin is known then, and no window
    /// exists).</summary>
    private readonly Func<CoreComposition?> _Composition;

    /// <summary>The runtime entries in add order; never changed in place, replaced as a whole
    /// (copy-on-write).</summary>
    private MenuContribution[] _Entries = [];

    /// <summary>Creates the runtime entries of one run.</summary>
    /// <param name="shell">The build-time contributions.</param>
    /// <param name="composition">Reads the composition of the run (its plugins, its display name, its messages), or
    /// null before.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AppMenuEntries(ShellContributions shell, Func<CoreComposition?> composition)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(composition);
        _Shell = shell;
        _Composition = composition;
    }

    /// <summary>Raised on the thread of the add or the removal after the entries changed; every window's menu rebuilds,
    /// coalesced.
    /// Handlers must not block; one that throws is reported as one Error and the others still run.</summary>
    public event EventHandler? Changed;

    /// <summary>The runtime entries now, in add order, for the menu's build.</summary>
    internal ImmutableArray<MenuContribution> Current => ImmutableCollectionsMarshal.AsImmutableArray(Volatile.Read(
        ref _Entries));

    #endregion

    #region Add and remove

    /// <summary>Adds an entry of the application to every window's menu, after the entries of its branch that exist
    /// already.</summary>
    /// <param name="entry">The entry; its path follows the rule of <see cref="ShellBuilder.AddMenuEntry"/> (the first
    /// segment is the
    /// application's branch, never Profiles, Help, or Exit).</param>
    /// <returns>The handle; its <see cref="IDisposable.Dispose"/> removes exactly this entry, once (a second call
    /// changes nothing).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    /// <exception cref="ArgumentException">The path is invalid or reserved; the owner is a plugin
    /// (<c>Only the application adds app menu entries while running; plugins add theirs at commit.</c>); or the path
    /// names the same
    /// menu node as another entry's (the sentence names both paths).</exception>
    /// <remarks>Security: the owner check is a backstop, not a boundary: a plugin never gets this service from its
    /// builder, and one
    /// that resolves it from the services and passes its own unique name is refused; one that passes another owner text
    /// would be
    /// accepted, which is the residual risk of trusted in-process plugin code. Labels and tooltips render as
    /// text.</remarks>
    public IDisposable Add(AppMenuEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (AppMenuTree.CheckApplicationPath(entry.Path) is { } problem)
        {
            throw new ArgumentException(problem, nameof(entry));
        }

        CoreComposition? composition = _Composition();
        if (composition is not null && _IsPlugin(composition.Plugins, entry.Owner))
        {
            throw new ArgumentException(OnlyApplication, nameof(entry));
        }

        // Copy-on-write: the collision check and the swap see the same array, so two adds of one path never both win.
        MenuContribution added = new(entry, composition?.Identity.DisplayName ?? WebMessages.ApplicationOwner,
            FromPlugin: false);
        while (true)
        {
            MenuContribution[] current = Volatile.Read(ref _Entries);
            if (AppMenuTree.CheckKeys([.. _Shell.Menu, .. current], added) is { } collision)
            {
                throw new ArgumentException(collision, nameof(entry));
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _Entries, [.. current, added], current), current))
            {
                break;
            }
        }

        _RaiseChanged();
        return new Handle(this, added);
    }

    /// <summary>Removes one entry, found by reference; nothing when it is gone already.</summary>
    /// <param name="entry">The contribution <see cref="Add"/> created.</param>
    private void _Remove(MenuContribution entry)
    {
        while (true)
        {
            MenuContribution[] current = Volatile.Read(ref _Entries);
            int index = Array.FindIndex(current, existing => ReferenceEquals(existing, entry));
            if (index < 0)
            {
                return;
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _Entries, [.. current.AsSpan(0, index), .. current
                .AsSpan(index + 1)], current), current))
            {
                break;
            }
        }

        _RaiseChanged();
    }

    /// <summary>Whether an owner text is the unique name of a plugin of this run (plugin names are unique ignoring
    /// case).</summary>
    /// <param name="plugins">The plugins of the run.</param>
    /// <param name="owner">The owner text.</param>
    /// <returns><see langword="true"/> when a scanned plugin has that name.</returns>
    private static bool _IsPlugin(PluginHost plugins, string owner)
    {
        foreach (ScannedPlugin plugin in plugins.Scan.Plugins)
        {
            if (plugin.Identity is { } identity && string.Equals(identity.Name, owner, StringComparison
                .OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Raises <see cref="Changed"/>, each handler in its own try, so a throwing handler of the application
    /// does not keep
    /// the windows' menus from hearing the change.</summary>
    private void _RaiseChanged()
    {
        if (Changed is not { } handlers)
        {
            return;
        }

        foreach (EventHandler handler in handlers.GetInvocationList().Cast<EventHandler>())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _Composition()?.Messages.Emit(MessageType.Error, _Source,
                    Invariant($"A handler of the app menu entries failed: {ContributionBoundary.SafeMessage(exception)}"), exception);
            }
        }
    }

    /// <summary>The handle of one added entry: its first <see cref="Dispose"/> removes the entry.</summary>
    /// <param name="owner">The entries.</param>
    /// <param name="entry">The added contribution.</param>
    /// <remarks>Thread-safe: the first call wins by <see cref="Interlocked.Exchange(ref int, int)"/>.</remarks>
    private sealed class Handle(AppMenuEntries owner, MenuContribution entry) : IDisposable
    {
        /// <summary>1 after the first dispose.</summary>
        private int _Disposed;

        /// <summary>Removes the entry from every window's menu, once.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _Disposed, 1) == 0)
            {
                owner._Remove(entry);
            }
        }
    }

    #endregion
}
