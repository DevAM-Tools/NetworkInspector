// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.PluginHosting;

/// <summary>How many contributions of one kind a plugin made.</summary>
/// <param name="Kind">The contribution kind (<c>command</c>, <c>texts</c>, <c>status</c>, …).</param>
/// <param name="Count">How many.</param>
public sealed record ContributionCount(string Kind, int Count);

/// <summary>One named contribution of a plugin: an item of <see cref="PluginRow.Items"/> and of <c>plugins.list</c>
/// <c>items</c>.</summary>
/// <param name="Kind">The kind id the base records (<c>command</c>, <c>page</c>, <c>popup</c>, <c>widget</c>,
/// <c>settings</c>,
/// <c>status</c>, <c>statusitem</c>, <c>menuentry</c>, <c>menusubmenu</c>, <c>action</c>, <c>subjectkind</c>,
/// <c>closeimpact</c>,
/// <c>closingwork</c>, <c>welcome</c>, <c>texts</c>); an application's own builder may add more.</param>
/// <param name="Name">The name of the contribution: a command name, a page id, an action's English label, an app menu
/// path, a settings
/// group, ….</param>
/// <param name="Description">What it is or does, in English: a command's description, a page's title, an action's
/// tooltip, ….</param>
/// <remarks>Security: <see cref="Name"/> and <see cref="Description"/> are plugin text, kept as the plugin wrote it
/// (not trimmed or
/// cut; the plugin metadata size limit bounds the plugin file). Threat: a plugin text that reads as an instruction to
/// an agent, or as
/// markup on a page. Mitigation: both carry <see cref="UntrustedTextAttribute"/>, so every agent answer names them
/// untrusted, and a
/// page shows them as text. Rejected: cutting them here (the agent would lose the full text). Residual risk: an agent
/// may ignore the
/// mark.
/// Sync: the kind ids of <see cref="BasePluginBuilder"/> and of the web package's <c>WebPluginBuilder</c>, listed in
/// docs/agents.md § Plugins and in NetworkInspector.BaseApp.Core/README.md § Plugin kinds.</remarks>
public sealed record ContributionItem(string Kind, [property: UntrustedText] string Name,
    [property: UntrustedText] string Description);

/// <summary>One row of the Plugins page and of <c>plugins.list</c>.</summary>
/// <param name="UiName">The display name; the file name when the file could not be read.</param>
/// <param name="Name">The unique plugin name; the file name when the file could not be read.</param>
/// <param name="Version">The semantic version of the plugin; empty when the file could not be read.</param>
/// <param name="RequiresHost">The host versions the plugin needs, for example <c>2.0.0 ≤ host</c>; empty when it states
/// none.</param>
/// <param name="Kinds">The plugin kinds it implements.</param>
/// <param name="Path">The plugin file.</param>
/// <param name="State">Waiting, starting, loaded, failed, or skipped.</param>
/// <param name="Reason">Why it failed or was skipped, or null. A plugin the containment disabled names that cause
/// first, then the
/// loader's own reason when it has one
/// (<c>plugin {name} failed to start: StartAsync failed: {exception type}: {message}</c>).</param>
/// <param name="License">Its license (from its embedded inventory), <c>not stated</c>, or <c>unknown</c>.</param>
/// <param name="Contributions">Its contributions by kind, after the load: the counts of <see cref="Items"/> per kind,
/// in the order each
/// kind first occurs.</param>
/// <param name="LoadTime">How long its load took, after the load.</param>
/// <param name="Faults">Contained faults since start (exceptions and timeouts of calls into this plugin; refusals are
/// not counted).</param>
/// <param name="Origin">Where the plugin came from: built into the application, from an application plugin folder, or
/// from the setting
/// <c>plugins.paths</c>.</param>
/// <param name="Items">Its contributions one by one with name and description, in record order, after the load; null
/// reads as
/// empty.</param>
public sealed record PluginRow(string UiName, string Name, string Version, string RequiresHost,
    IReadOnlyList<string> Kinds, string Path,
    PluginState State, string? Reason, string License, IReadOnlyList<ContributionCount> Contributions,
        TimeSpan? LoadTime, int Faults,
    PluginOrigin Origin, IReadOnlyList<ContributionItem>? Items = null)
{
    /// <summary>Its contributions one by one with name and description, in record order; empty before the load and for
    /// a plugin
    /// that did not load.</summary>
    public IReadOnlyList<ContributionItem> Items { get; init; } = Items ?? [];
}

/// <summary>Where a plugin row came from. <c>plugins.list</c> writes it in camel case (<c>builtIn</c>,
/// <c>application</c>,
/// <c>setting</c>).</summary>
public enum PluginOrigin : byte
{
    /// <summary>A plugin type the application ships in its own assembly
    /// (<see cref="PluginKindRegistry.AddBuiltIn{TPlugin}"/>).</summary>
    BuiltIn,

    /// <summary>A plugin of an application plugin folder (<see cref="PluginKindRegistry.AddApplicationFolder"/>), or
    /// that missing
    /// folder.</summary>
    Application,

    /// <summary>A plugin of the setting <c>plugins.paths</c>, or a missing path of it.</summary>
    Setting,
}

/// <summary>
/// The plugins of this run: the scan before the load, the load report after it, the plugins the containment disabled,
/// and their
/// fault counts. Thread-safe: the report and the failed list are immutable snapshots published with volatile writes or
/// compare-exchange; <see cref="Changed"/> is raised through <see cref="SafeEvents"/>.
/// </summary>
/// <seealso cref="PluginRow"/>
public sealed class PluginHost
{
    #region State

    /// <summary>The license text of a plugin whose inventory has no plugin entry.</summary>
    private const string _Unknown = "unknown";

    /// <summary>The display names by unique name, from the scan.</summary>
    private readonly FrozenDictionary<string, string> _UiNames;

    /// <summary>The load report, null until loaded.</summary>
    private PluginLoadReport? _Report;

    /// <summary>The plugins marked failed after their load, with the reason; replaced as a whole.</summary>
    private FrozenDictionary<string, string> _Failed = FrozenDictionary<string, string>.Empty;

    /// <summary>The containment, set once by <see cref="Attach"/>.</summary>
    private PluginContainment? _Containment;

    /// <summary>Where a throwing <see cref="Changed"/> handler is reported; set by <see cref="Attach"/>.</summary>
    private IMessageSink? _Messages;

    /// <summary>Whether every plugin settled.</summary>
    private volatile bool _Settled;

    /// <summary>The application plugin folders (full paths without a trailing separator); immutable after
    /// construction.</summary>
    private readonly FrozenSet<string> _ApplicationFolders;

    /// <summary>How plugin paths compare: ignoring case where the file system usually does (Windows, macOS), exactly on
    /// Linux.</summary>
    /// <remarks>
    /// Sync: <c>ScanCache.PathComparer</c> of NetworkInspector.Plugins.Loader (the scan names each file once by this
    /// rule; the
    /// origin must find the same folder).</remarks>
    internal static StringComparer PathComparer { get; } = OperatingSystem.IsLinux()
        ? StringComparer.Ordinal
        : StringComparer.OrdinalIgnoreCase;

    /// <summary>The <see cref="StringComparison"/> of <see cref="PathComparer"/>, for prefix checks.</summary>
    internal static StringComparison PathComparison { get; } = OperatingSystem.IsLinux()
        ? StringComparison.Ordinal
        : StringComparison.OrdinalIgnoreCase;

    /// <summary>Creates the host over a scan.</summary>
    /// <param name="scan">The scan (metadata only).</param>
    /// <param name="applicationFolders">The application plugin folders the scan read before <c>plugins.paths</c>
    /// (<see cref="PluginKindRegistry.ApplicationFolders"/>); they decide
    /// <see cref="PluginOrigin.Application"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal PluginHost(PluginScan scan, IReadOnlyList<string> applicationFolders)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(applicationFolders);
        Scan = scan;
        _ApplicationFolders = applicationFolders.ToFrozenSet(PathComparer);
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        foreach (ScannedPlugin plugin in scan.Plugins)
        {
            if (plugin.Identity is { } identity)
            {
                names.TryAdd(identity.Name, identity.UiName);
            }
        }

        _UiNames = names.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>The scan of this run (metadata only, before acceptance).</summary>
    public PluginScan Scan { get; }

    /// <summary>The load report; null until the plugins were loaded.</summary>
    public PluginLoadReport? Report => Volatile.Read(ref _Report);

    /// <summary>Whether every plugin loaded, failed, or was skipped.</summary>
    public bool AllSettled => _Settled;

    /// <summary>The guard of this run; the web package wraps the factories of plugin contributions with it.</summary>
    /// <exception cref="InvalidOperationException">Read before the composition attached the containment (a composition
    /// bug).</exception>
    public PluginGuard Guard => _ContainmentOrThrow().Guard;

    /// <summary>Raised when a row changed: loaded, settled, disabled, or a fault was counted. Handlers must not
    /// block.</summary>
    public event EventHandler? Changed;

    /// <summary>Plus one per change of the rows (before <see cref="Changed"/> is raised); the paged <c>plugins.list</c>
    /// reads
    /// it to refuse a cursor of an older list. Thread-safe: one atomic read.</summary>
    internal long Version => Interlocked.Read(ref _Version);

    /// <summary>The change counter behind <see cref="Version"/>; written with
    /// <see cref="Interlocked.Increment(ref long)"/> only.</summary>
    private long _Version;

    #endregion

    #region Rows

    /// <summary>The rows of every plugin: from the scan before the load, from the load report after it.</summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<PluginRow> Rows()
    {
        FrozenDictionary<string, string> failed = Volatile.Read(ref _Failed);
        PluginContainment? containment = Volatile.Read(ref _Containment);
        if (Report is { } report)
        {
            return [.. report.Plugins.Select(record => _Row(record.Identity, record.Identity.Path, record.State, record
                .Reason, record.Licenses,
                record.Contributions, record.LoadTime, failed, containment, _OriginOf(record.Identity, record.Identity
                    .Path)))];
        }

        return [.. Scan.Plugins.Select(plugin => _Row(plugin.Identity, plugin.Path, plugin.State, plugin.Reason, plugin
            .Licenses, [], null, failed,
            containment, _OriginOf(plugin.Identity, plugin.Path)))];
    }

    /// <summary>The origin of a row: built in, from an application folder, or from <c>plugins.paths</c>.</summary>
    /// <param name="identity">The identity, or null for a row the scan could not identify.</param>
    /// <param name="path">The plugin file, or the missing path as the scan resolved it.</param>
    /// <returns>The origin.</returns>
    /// <remarks>Invariant: the scan reads the application folders before <c>plugins.paths</c>, searches each folder
    /// only directly
    /// (never its subfolders), and names each file once, by its first path. So a file directly inside an application
    /// folder (and an
    /// application folder that is missing) came from that folder even when <c>plugins.paths</c> names it too; every
    /// other non-built-in
    /// row came from the setting. A row without an entry type (a missing path, a directly named file that is no plugin
    /// assembly) exists
    /// only because a path named it, so it is an application row only when that path is an application folder itself.
    /// Deciding from
    /// the path keeps the loader's scan and rows unchanged.</remarks>
    private PluginOrigin _OriginOf(PluginIdentity? identity, string path)
    {
        if (identity is { BuiltIn: true })
        {
            return PluginOrigin.BuiltIn;
        }

        // The common case of an application without folders costs nothing more.
        if (_ApplicationFolders.Count == 0)
        {
            return PluginOrigin.Setting;
        }

        string trimmed = System.IO.Path.TrimEndingDirectorySeparator(path);
        if (_ApplicationFolders.Contains(trimmed))
        {
            return PluginOrigin.Application;
        }

        bool identified = identity is { EntryType.Length: > 0 };
        return identified && System.IO.Path.GetDirectoryName(trimmed) is { } folder && _ApplicationFolders.Contains(
            folder)
            ? PluginOrigin.Application
            : PluginOrigin.Setting;
    }

    /// <summary>Whether a plugin is disabled, with the text its commands answer.</summary>
    /// <param name="pluginName">The unique plugin name.</param>
    /// <param name="text"><c>plugin {UiName} is disabled: {reason}</c>.</param>
    /// <returns><see langword="true"/> when disabled.</returns>
    public bool TryGetDisabled(string pluginName, [NotNullWhen(true)] out string? text)
    {
        ArgumentNullException.ThrowIfNull(pluginName);
        text = null;
        return Volatile.Read(ref _Containment) is { } containment && containment.IsDisabled(pluginName, out text);
    }

    /// <summary>The display name of a plugin; the name itself when unknown.</summary>
    /// <param name="name">The unique name.</param>
    /// <returns>The display name.</returns>
    internal string UiNameOf(string name) => _UiNames.TryGetValue(name, out string? uiName)
        ? uiName
        : name;

    /// <summary>Builds one row.</summary>
    /// <param name="identity">The identity, or null.</param>
    /// <param name="path">The file.</param>
    /// <param name="state">The state.</param>
    /// <param name="reason">The reason, or null.</param>
    /// <param name="licenses">The embedded inventory, or null.</param>
    /// <param name="contributions">The contributions in record order.</param>
    /// <param name="loadTime">The load time, or null.</param>
    /// <param name="failed">The plugins failed after load.</param>
    /// <param name="containment">The containment, or null before attach.</param>
    /// <param name="origin">Where the plugin came from.</param>
    /// <returns>The row.</returns>
    /// <remarks>Perf: not a hot path (tens of plugins, hundreds of contributions, built once per read of the rows); the
    /// LINQ grouping
    /// stays for clarity.</remarks>
    private static PluginRow _Row(PluginIdentity? identity, string path, PluginState state, string? reason,
        LicenseInventory? licenses,
        IReadOnlyList<ContributionEntry> contributions, TimeSpan? loadTime, FrozenDictionary<string, string> failed,
            PluginContainment? containment,
        PluginOrigin origin)
    {
        string fileName = System.IO.Path.GetFileNameWithoutExtension(path);
        string name = identity?.Name ?? fileName;
        if (failed.TryGetValue(name, out string? failure))
        {
            state = PluginState.Failed;
            reason = _FailedReason(failure, reason);
        }

        string license = licenses is null
            ? "not stated"
            : licenses.Entries.FirstOrDefault(static entry => entry.Kind == LicenseEntryKind.Plugin)?.License
                ?? _Unknown;

        // Every contribution with its name and description in record order, then the counts per kind from the same
        // items, so the
        // counts and the items never disagree.
        ContributionItem[] items = new ContributionItem[contributions.Count];
        for (int index = 0; index < items.Length; index++)
        {
            ContributionEntry entry = contributions[index];
            items[index] = new ContributionItem(entry.Kind.Name, entry.Name, entry.Description);
        }

        ContributionCount[] counts = [.. items.GroupBy(static item => item.Kind, StringComparer.Ordinal)
            .Select(static group => new ContributionCount(group.Key, group.Count()))];
        return new PluginRow(identity?.UiName ?? fileName, name, identity?.Version ?? string.Empty, identity
            ?.RequiresHost ?? string.Empty,
            identity?.Kinds ?? [], path, state, reason, license, counts, loadTime, containment?.FaultsOf(name) ?? 0,
                origin, items);
    }

    /// <summary>The reason of a plugin the containment disabled: the containment's cause, followed by the loader's own
    /// reason when the
    /// loader has a different one.</summary>
    /// <param name="failure">The cause the containment recorded, for example <c>plugin {name} failed to start</c> (the
    /// first cause wins).</param>
    /// <param name="loaderReason">The reason of the load report or the scan, or null; for a failed start it holds the
    /// start error
    /// (<c>StartAsync failed: InvalidOperationException: missing setting x</c>).</param>
    /// <returns><c>{failure}: {loaderReason}</c>; <paramref name="failure"/> alone when the loader has no reason or the
    /// same one.</returns>
    /// <remarks>The containment's sentence names what happened (the start failed, the calls hung) and the loader's
    /// names why; a row with
    /// only the first would hide the plugin's own message from the person and from agents. The loader's text is kept
    /// whole: it is
    /// plugin text the page cuts for display and agents read in full.</remarks>
    private static string _FailedReason(string failure, string? loaderReason) =>
        string.IsNullOrEmpty(loaderReason) || string.Equals(failure, loaderReason, StringComparison.Ordinal)
            ? failure
            : Invariant($"{failure}: {loaderReason}");

    #endregion

    #region Composition

    /// <summary>Attaches the containment once: a disabled plugin becomes a failed row, a counted fault raises
    /// <see cref="Changed"/>.</summary>
    /// <param name="containment">The containment of this run.</param>
    /// <param name="messages">Where a throwing handler of <see cref="Changed"/> is reported.</param>
    /// <exception cref="InvalidOperationException">Attached twice.</exception>
    internal void Attach(PluginContainment containment, IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(containment);
        ArgumentNullException.ThrowIfNull(messages);
        _Messages = messages;
        if (Interlocked.CompareExchange(ref _Containment, containment, null) is not null)
        {
            throw new InvalidOperationException("The plugin host has a containment already.");
        }

        containment.Disabled += (name, reason) => SetFailed(name, reason);
        containment.FaultCounted += _ => _RaiseChanged();

        // A plugin without an embedded inventory is listed with license "not stated"; one Warning per plugin and run
        // makes the gap
        // visible before anyone accepts (no plugin code runs for this: the scan read the metadata only).
        foreach (ScannedPlugin plugin in Scan.Plugins)
        {
            if (plugin is { State: PluginState.Waiting, Licenses: null, Identity: { } identity })
            {
                messages.Emit(MessageType.Warning, "Plugins",
                    Invariant($"Plugin {identity.UiName} ({identity.Name}) states no licenses; it is listed with license not stated."));
            }
        }
    }

    /// <summary>Publishes the load report.</summary>
    /// <param name="report">The report.</param>
    internal void SetLoaded(PluginLoadReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        Volatile.Write(ref _Report, report);
        _RaiseChanged();
    }

    /// <summary>Marks the load (the plugin start) of every plugin as ended.</summary>
    internal void Settle()
    {
        _Settled = true;
        _RaiseChanged();
    }

    /// <summary>Marks one plugin failed after its load, with the reason; the first reason wins.</summary>
    /// <param name="name">The unique plugin name.</param>
    /// <param name="reason">Why.</param>
    internal void SetFailed(string name, string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(reason);

        // Copy-on-write by compare-exchange: rare (once per plugin and run), built outside any lock.
        while (true)
        {
            FrozenDictionary<string, string> current = Volatile.Read(ref _Failed);
            if (current.ContainsKey(name))
            {
                return;
            }

            Dictionary<string, string> next = new(current, StringComparer.Ordinal) { [name] = reason };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Failed, next.ToFrozenDictionary(StringComparer
                .Ordinal), current), current))
            {
                break;
            }
        }

        _RaiseChanged();
    }

    /// <summary>The containment, or a composition bug.</summary>
    /// <returns>The containment.</returns>
    private PluginContainment _ContainmentOrThrow()
    {
        PluginContainment? containment = Volatile.Read(ref _Containment);
        if (containment is null)
        {
            throw new InvalidOperationException("The plugin host has no containment yet.");
        }

        return containment;
    }

    /// <summary>Raises <see cref="Changed"/>, each handler in its own try.</summary>
    private void _RaiseChanged()
    {
        // The version moves before any handler runs, so a reader that sees the change also sees the new version.
        _ = Interlocked.Increment(ref _Version);
        if (_Messages is { } messages)
        {
            SafeEvents.Raise(Changed, this, messages, "plugins", "PluginHost.Changed");
        }
    }

    #endregion
}
