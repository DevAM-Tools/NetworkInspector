// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.UserSettings;

/// <summary>The state of one setting row, in the order <see cref="SettingsService.Read"/> decides it.</summary>
public enum SettingRowState : byte
{
    /// <summary>The value is the default.</summary>
    Default,

    /// <summary>A value other than the default is stored.</summary>
    Stored,

    /// <summary>A pending value waits for Apply.</summary>
    Edited,

    /// <summary>The last text typed for the key was refused; <see cref="SettingRow.Problem"/> says why.</summary>
    Invalid,

    /// <summary>Applied; takes effect after the instance is reset.</summary>
    WaitingForReset,

    /// <summary>Applied; takes effect after a restart.</summary>
    WaitingForRestart,

    /// <summary>The value comes from a <c>--set</c> of this run and is not saved.</summary>
    SetForThisRun,
}

/// <summary>When a changed setting takes effect, as a row shows it.</summary>
/// <remarks>JSON (<c>settings.read</c>): <c>immediate</c>, <c>reset</c>, <c>restart</c>.</remarks>
public enum SettingRowActivation : byte
{
    /// <summary>At once, when applied.</summary>
    Immediate,

    /// <summary>After the reset of its instance, or at the next reset for a scope without an instance.</summary>
    Reset,

    /// <summary>After a restart of the application.</summary>
    Restart,
}

/// <summary>One row of the Settings page and of <c>settings.read</c>. Texts a plugin declared or another client typed
/// are marked
/// untrusted.</summary>
/// <param name="Key">The setting key.</param>
/// <param name="UiName">The display name.</param>
/// <param name="Description">What the setting does.</param>
/// <param name="Group">The group name.</param>
/// <param name="GroupUiName">The display name of the group.</param>
/// <param name="Owner">Who declared it: <c>Base</c>, the application, or a plugin's UI name.</param>
/// <param name="Scope">The scope of the row.</param>
/// <param name="Type">The value type (<c>Bool</c>, <c>I64</c>, <c>Enum</c>, <c>Limit</c>, …).</param>
/// <param name="ValueText">The current value in the text form.</param>
/// <param name="DefaultText">The default in the text form.</param>
/// <param name="PendingText">The pending value when one waits for Apply, otherwise null; a refused text is never shown
/// here.</param>
/// <param name="State">The row state.</param>
/// <param name="Problem">The refusal of the last text typed for the key, or null.</param>
/// <param name="Choices">The values a closed set accepts, in their text form and declaration order: the names of an
/// enumeration, or
/// the language codes of <c>ui.language</c> (<c>en</c>, <c>de</c>); null for an open value.</param>
/// <param name="Limit">The facts of a limit, or null.</param>
public sealed record SettingRow(string Key, [property: UntrustedText] string UiName,
    [property: UntrustedText] string Description,
    [property: UntrustedText] string Group, string GroupUiName, [property: UntrustedText] string Owner,
        SettingScopeId Scope, string Type,
    [property: UntrustedText] string ValueText, [property: UntrustedText] string DefaultText,
        [property: UntrustedText] string? PendingText,
    SettingRowState State, [property: UntrustedText] string? Problem,
        [property: UntrustedText] IReadOnlyList<string>? Choices, LimitRowFacts? Limit)
{
    /// <summary>English display names of <see cref="Choices"/> in the same order, or null; a window shows them in its
    /// language.</summary>
    /// <remarks>The theme reads <c>Dark</c> and <c>Light</c>, the language its native name (<c>English</c>,
    /// <c>Deutsch</c>), any
    /// other enumeration its names. Init-only and not positional, so a caller that builds or deconstructs a row keeps
    /// working; an
    /// agent sends a value of <see cref="Choices"/>, never a label. Untrusted: an application's or a plugin's
    /// enumeration names
    /// pass through.</remarks>
    [UntrustedText]
    public IReadOnlyList<string>? ChoiceLabels { get; init; }

    /// <summary>When a change of this setting takes effect; read from its declaration.</summary>
    /// <remarks>Init-only and not positional, like <see cref="ChoiceLabels"/>. <see cref="SettingsService.Read"/> sets
    /// it from the
    /// setting's declared activation, so a row never states another activation than the one Apply sorts the key
    /// by.</remarks>
    public SettingRowActivation Activation { get; init; }

    /// <summary>The English description of the setting's group, or <see langword="null"/> when the group declared
    /// none.</summary>
    [UntrustedText]
    public string? GroupDescription { get; init; }

    /// <summary>What a path or path-list setting names, or <see langword="null"/> for every other setting
    /// type.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SettingPathKind? PathKind { get; init; }

    /// <summary>File filters (<c>*.ext</c>) of a path or path-list setting, or <see langword="null"/> for every other
    /// setting type.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PathFilters { get; init; }

    /// <summary>Whether a path or path-list setting accepts relative paths, or <see langword="null"/> for every other
    /// setting type.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AllowsRelativePath { get; init; }

    /// <summary>Optional one-line input hint shown while an editor is empty, or <see langword="null"/> when none was
    /// declared; never treated as a value.</summary>
    [UntrustedText]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Placeholder { get; init; }
}

/// <summary>The facts of a limit row.</summary>
/// <param name="Unit">The unit name.</param>
/// <param name="Range">The allowed range in the unit form.</param>
/// <param name="Default">The default in the unit form.</param>
/// <param name="AllowOff">Whether the limit can be turned off.</param>
/// <param name="OffEffect">What can happen when it is off.</param>
/// <param name="HelpTexts">Description, reason, benefit, smaller values, larger values; a plugin's limit carries the
/// plugin's texts.</param>
public sealed record LimitRowFacts(string Unit, string Range, string Default, bool AllowOff,
    [property: UntrustedText] string OffEffect,
    [property: UntrustedText] IReadOnlyList<string> HelpTexts);

/// <summary>What <see cref="SettingsService.Read"/> returns; every given member narrows, the members combine.</summary>
/// <param name="Scope">One scope, or null for every scope.</param>
/// <param name="Group">One group name (exact), or null.</param>
/// <param name="Key">One key (exact), or null.</param>
/// <param name="Search">A text found ignoring case in the key, UI name, description, or group UI name, or null.</param>
public sealed record SettingsQuery(SettingScopeId? Scope = null, string? Group = null, string? Key = null,
    string? Search = null);

/// <summary>What an apply did, by activation.</summary>
/// <param name="Applied">Keys in effect now.</param>
/// <param name="WaitingForReset">Keys in effect after the instance is reset.</param>
/// <param name="WaitingForRestart">Keys in effect after a restart.</param>
public sealed record ApplyResult(IReadOnlyList<string> Applied, IReadOnlyList<string> WaitingForReset,
    IReadOnlyList<string> WaitingForRestart);

/// <summary>
/// The one model of pending settings shared by every window and agent: rows with their state, pending values per scope
/// and their
/// count, apply, discard, restore default, the activation of waiting values at an instance's reset, and read-only
/// views. Scopes:
/// the application, the active profile, and one scope per live
/// target instance of a declared scope kind (in memory, or in a manager the application handed over).
/// </summary>
/// <remarks>Thread safety: values and pending values live in the settings library's immutable snapshots (lock-free
/// reads, one write
/// lock per setting). The refused texts and the waiting keys are concurrent dictionaries; the instance scopes are one
/// array, read
/// lock-free and replaced under one short lock together with the managers the application handed over
/// (<see cref="AddInstanceManager"/>); the profile manager is read once per call through
/// <see cref="ProfileService.Current"/>.
/// Every read and write of a scope finds its manager through one lookup (<c>_TryManager</c>). <see cref="Changed"/> and
/// <see cref="Applied"/> are raised through <see cref="SafeEvents"/>.
/// <para>Architecture: docs/architecture.md § BaseApp.Core (Flows: pending, apply, save per scope).</para></remarks>
/// <seealso cref="ProfileService"/>
/// <seealso cref="SettingsDeclarations"/>
public sealed class SettingsService
{
    #region State

    /// <summary>The source of every message of the service.</summary>
    private const string _Source = "settings";

    /// <summary>The application settings.</summary>
    private readonly SettingsManager _Application;

    /// <summary>The profiles; the profile manager is read through it.</summary>
    private readonly ProfileService _Profiles;

    /// <summary>The declarations (owners and scope kinds).</summary>
    private readonly SettingsDeclarations _Declarations;

    /// <summary>The run overrides (state SetForThisRun).</summary>
    private readonly RunOverrides _Overrides;

    /// <summary>The rules the library does not model.</summary>
    private readonly ValueRules _Rules;

    /// <summary>Where warnings and throwing handlers are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Live <c>settings.maxTextLength</c> of the application scope.</summary>
    private readonly Limit _MaxTextLength;

    /// <summary>The refusal sentence of the last refused text per scope and key.</summary>
    private readonly ConcurrentDictionary<(SettingScopeId Scope, string Key), string> _Refused = new();

    /// <summary>The applied keys that wait for a reset or a restart.</summary>
    private readonly ConcurrentDictionary<(SettingScopeId Scope, string Key), SettingRowState> _Waiting = new();

    /// <summary>The live instance scopes in the order they were added, with their managers; replaced as a whole under
    /// <see cref="_ScopesLock"/> and read lock-free (an instance starts or ends rarely; readers on every
    /// call).</summary>
    private (TargetInstanceId Id, SettingsManager Manager)[] _Instances = [];

    /// <summary>The managers the application handed over per instance (<see cref="AddInstanceManager"/>); written under
    /// <see cref="_ScopesLock"/> only.</summary>
    private readonly Dictionary<TargetInstanceId, SettingsManager> _Handed = [];

    // Thread safety: one Lock guards the writes of _Instances and _Handed, because a scope's manager depends on both (a
    // handed
    // manager wins over a base-built one), and an add, an end, and a hand-over may race. The section swaps an array or
    // a dictionary
    // entry and returns: no I/O, no callback, no application code (the declarations run on a base-built manager before
    // the lock).
    // Readers take no lock: they read _Instances with one volatile read. Rejected: the compare-exchange of _Instances
    // alone, which
    // cannot make the hand-over registry and the published scope change together, so a racing add could publish a
    // base-built
    // manager over the application's.

    /// <summary>Guards the writes of <see cref="_Instances"/> and <see cref="_Handed"/>.</summary>
    private readonly Lock _ScopesLock = new();

    /// <summary>The version; see <see cref="Version"/>.</summary>
    private long _Version;

    /// <summary>Creates the service and follows the target instances and the profile switches.</summary>
    /// <param name="application">The application settings manager.</param>
    /// <param name="profiles">The profiles.</param>
    /// <param name="declarations">The frozen declarations.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <param name="rules">The extra value rules.</param>
    /// <param name="targets">The target instances.</param>
    /// <param name="messages">The message sink.</param>
    internal SettingsService(SettingsManager application, ProfileService profiles, SettingsDeclarations declarations,
        RunOverrides overrides,
        ValueRules rules, TargetRegistry targets, IMessageSink messages)
    {
        _Application = application;
        _Profiles = profiles;
        _Declarations = declarations;
        _Overrides = overrides;
        _Rules = rules;
        _Messages = messages;
        _MaxTextLength = application.GetLiveLimit(SettingsLimits.MaxTextLength
            .Key)!; // Non-null: RegisterOwnLimits ran in BuildAsync.
        Targets = targets;
        targets.Added += _OnTargetAdded;
        targets.Removed += _OnTargetRemoved;
        targets.ResetDone += _OnTargetReset;
        profiles.ProfileChanged += _OnProfileChanged;
    }

    /// <summary>The target instances whose scopes the service follows.</summary>
    internal TargetRegistry Targets { get; }

    /// <summary>+1 on every pending change, refusal, apply, discard, restore, scope added or ended, and profile
    /// switch.</summary>
    public long Version => Interlocked.Read(ref _Version);

    /// <summary>Raised after each <see cref="Version"/> step, outside every lock; a throwing handler becomes one
    /// Error.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised once per apply or restore that changed values, with the changed keys; outside every
    /// lock.</summary>
    public event EventHandler<SettingsAppliedEventArgs>? Applied;

    #endregion

    #region Scopes

    /// <summary>The scopes that exist now: profile, application, then the live instances in the order they were added.
    /// The Settings
    /// page shows one tab per scope in this order and falls back to the first; <see cref="Read"/> without a scope reads
    /// in this
    /// order.</summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<SettingScopeId> Scopes()
    {
        // Profile first: it holds the appearance (theme, UI scale, language), the settings a person looks for first.
        List<SettingScopeId> scopes = [SettingScopeId.Profile, SettingScopeId.Application];
        foreach ((TargetInstanceId id, _) in Volatile.Read(ref _Instances))
        {
            scopes.Add(SettingScopeId.Of(id));
        }

        return scopes;
    }

    /// <summary>The read-only view of a scope's current manager; for the profile scope the active profile at this
    /// call.</summary>
    /// <param name="scope">An existing scope.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentException">The scope does not exist (check <see cref="Scopes"/>).</exception>
    public ReadOnlySettingsManagerView View(SettingScopeId scope)
    {
        if (!_TryManager(scope, out SettingsManager? manager))
        {
            throw new ArgumentException(_MissingScope(scope), nameof(scope));
        }

        return manager.AsReadOnlyView();
    }

    /// <summary>Whether a scope exists now.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="problem"><c>Scope {scope} does not exist (the instance has ended).</c></param>
    /// <returns><see langword="true"/> when it exists.</returns>
    internal bool Exists(SettingScopeId scope, [NotNullWhen(false)] out string? problem)
    {
        problem = _TryManager(scope, out _) ? null : _MissingScope(scope);
        return problem is null;
    }

    /// <summary>The manager of a scope now.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="manager">The manager when the scope exists.</param>
    /// <returns><see langword="true"/> when it exists.</returns>
    private bool _TryManager(SettingScopeId scope, [NotNullWhen(true)] out SettingsManager? manager)
    {
        if (scope == SettingScopeId.Application)
        {
            manager = _Application;
            return true;
        }

        if (scope == SettingScopeId.Profile)
        {
            manager = _Profiles.Current.Manager;
            return true;
        }

        manager = null;
        if (scope.Kind is null || scope.Instance is null)
        {
            return false;
        }

        TargetInstanceId wanted = new(scope.Kind, scope.Instance);
        foreach ((TargetInstanceId id, SettingsManager instance) in Volatile.Read(ref _Instances))
        {
            if (id == wanted)
            {
                manager = instance;
                return true;
            }
        }

        return false;
    }

    /// <summary>The sentence of a scope that does not exist.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The sentence.</returns>
    private static string _MissingScope(SettingScopeId scope) => Invariant($"Scope {scope} does not exist (the instance has ended).");

    /// <summary>Creates the scope of a new instance of a declared scope kind: with the manager the application handed
    /// over for it,
    /// else with a new in-memory manager of the base.</summary>
    /// <param name="id">The new instance.</param>
    private void _OnTargetAdded(TargetInstanceId id)
    {
        if (!_Declarations.IsScopeKind(id.Kind))
        {
            return;
        }

        // A base-built manager is built before the lock (the declarations are application and plugin code); it is
        // dropped unused
        // when the application handed over a manager for the instance meanwhile.
        SettingsManager? built = null;
        if (!_IsHanded(id))
        {
            built = new();
            _Declarations.RunOn(new SettingScopeId(id.Kind, null), built);

            // A --set of an instance key sets every instance of this run; the start checked the key, so a refusal is
            // one Warning.
            if (!_Overrides.TryApplyTo(built, out string? refused))
            {
                _Messages.Emit(MessageType.Warning, _Source, refused);
            }
        }

        lock (_ScopesLock)
        {
            if (_Handed.TryGetValue(id, out SettingsManager? handed))
            {
                _PublishLocked(id, handed);
            }
            else if (built is not null)
            {
                _PublishLocked(id, built);
            }
        }

        // Invariant: an ended instance has no scope. The instance may have ended before the publish, when the Removed
        // handler did
        // not see the entry yet; the registry removed it first, so this check sees that and withdraws the entry.
        if (!Targets.Exists(id))
        {
            _Withdraw(id, null);
        }

        _Step();
    }

    /// <summary>Whether the application handed over a manager for an instance.</summary>
    /// <param name="id">The instance.</param>
    /// <returns><see langword="true"/> when it did.</returns>
    private bool _IsHanded(TargetInstanceId id)
    {
        lock (_ScopesLock)
        {
            return _Handed.ContainsKey(id);
        }
    }

    /// <summary>Publishes the manager of an instance scope: replaces the entry of the instance, or appends one. Call
    /// under
    /// <see cref="_ScopesLock"/>.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="manager">Its manager.</param>
    private void _PublishLocked(TargetInstanceId id, SettingsManager manager)
    {
        (TargetInstanceId Id, SettingsManager Manager)[] current = _Instances;
        int index = Array.FindIndex(current, entry => entry.Id == id);
        (TargetInstanceId Id, SettingsManager Manager)[] next;
        if (index < 0)
        {
            next = [.. current, (id, manager)];
        }
        else
        {
            next = [.. current];
            next[index] = (id, manager);
        }

        Volatile.Write(ref _Instances, next);
    }

    /// <summary>Ends the scope of an instance: its manager, refused texts, and waiting keys go.</summary>
    /// <param name="id">The ended instance.</param>
    /// <remarks>The manager is not disposed: a view a reader holds stays valid; a base-built manager holds no file, and
    /// a handed
    /// manager belongs to the application.</remarks>
    private void _OnTargetRemoved(TargetInstanceId id)
    {
        if (_Withdraw(id, null))
        {
            _Step();
        }
    }

    /// <summary>Removes the scope of an instance with its refused texts and waiting keys; a manager the application
    /// handed over
    /// loses its pending values (one Info names how many), because the scope that showed them is gone.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="only">Remove only while the scope holds this manager, or null for any manager.</param>
    /// <returns><see langword="true"/> when the scope existed and was removed.</returns>
    private bool _Withdraw(TargetInstanceId id, SettingsManager? only)
    {
        SettingsManager removed;
        bool handed;
        lock (_ScopesLock)
        {
            (TargetInstanceId Id, SettingsManager Manager)[] current = _Instances;
            int index = Array.FindIndex(current, entry => entry.Id == id);
            if (index < 0 || (only is not null && !ReferenceEquals(current[index].Manager, only)))
            {
                return false;
            }

            removed = current[index].Manager;
            handed = _Handed.TryGetValue(id, out SettingsManager? registered) && ReferenceEquals(registered, removed);
            Volatile.Write(ref _Instances, [.. current[..index], .. current[(index + 1)..]]);
        }

        SettingScopeId scope = SettingScopeId.Of(id);
        _RemoveScope(_Refused, scope);
        _RemoveScope(_Waiting, scope);

        // The application keeps its manager: its pending values of this scope are dropped, its applied values stay.
        // Outside the
        // lock: the library raises its own events.
        if (handed)
        {
            int pending = removed.AllSettings.Count(static setting => setting.IsDirty);
            if (pending > 0)
            {
                removed.ResetChanges();
                _Messages.Emit(MessageType.Info, _Source, pending == 1
                    ? Invariant($"1 pending value of {scope} was dropped when its settings scope ended.")
                    : Invariant($"{pending} pending values of {scope} were dropped when its settings scope ended."));
            }
        }

        return true;
    }

    /// <summary>Lets the application keep the settings of one instance scope in a manager of its own: the Settings
    /// page, the
    /// pending set, apply, and the <c>settings.*</c> commands of the scope work on that manager, exactly as on a
    /// base-owned instance.
    /// </summary>
    /// <param name="scope">The instance scope, for example <c>counter:2</c>, of a declared scope kind. Its tab shows
    /// while the target
    /// instance exists; a hand-over before the instance is added is used when it is added.</param>
    /// <param name="manager">The application's manager; it holds every setting declared for the scope kind. The base
    /// never disposes
    /// it, never saves it into the base's settings files, and holds it only until the handle is disposed.</param>
    /// <returns>The handle: disposing it removes the scope (its pending values are dropped with one Info) and ends the
    /// hand-over;
    /// disposing twice does nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manager"/> is null.</exception>
    /// <exception cref="ArgumentException">The scope is not an instance scope of a declared scope kind, it has a handed
    /// manager
    /// already, or the manager lacks a declared setting (<c>The settings manager of counter:2 lacks the setting
    /// sample.counter.step
    /// declared for the scope kind counter.</c>).</exception>
    /// <remarks>Apply calls the manager's own apply (its <c>SettingsApplied</c> event fires); a later plugin
    /// declaration of the scope
    /// kind registers its settings on this manager too. A run override (<c>--set</c>) of an instance key is not written
    /// into it: the
    /// application owns its values. Thread safety: callable from any thread (see the remarks of the class).</remarks>
    /// <example>
    /// <code>
    /// SettingsManager own = new();                           // in memory, or the application's own storage
    /// SampleInstances.RegisterCounterScope(new SettingsRegistrar(own));
    /// using IDisposable handed = core.Settings.AddInstanceManager(new SettingScopeId("counter", "2"), own);
    /// core.Targets.TryAdd(new TargetInstanceId("counter", "2"), new InstanceFace("Workshop", 7), out _);
    /// </code>
    /// </example>
    public IDisposable AddInstanceManager(SettingScopeId scope, SettingsManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        if (scope.Kind is null || scope.Instance is null || !_Declarations.IsScopeKind(scope.Kind)
            || !TargetInstanceId.TryParse(scope.ToString(), out TargetInstanceId id, out _))
        {
            throw new ArgumentException(Invariant($"{scope} is no instance scope of a declared scope kind."), nameof(scope));
        }

        // Every declared setting of the kind must be in the manager, or the page and agents would miss keys the base
        // owns. The
        // declarations run on a scratch manager here, outside the lock (they are application and plugin code).
        using (SettingsManager declared = new())
        {
            _Declarations.RunOn(new SettingScopeId(scope.Kind, null), declared);
            foreach (Setting setting in declared.AllSettings)
            {
                if (manager.GetSetting(setting.Name) is null)
                {
                    throw new ArgumentException(Invariant(
                        $"The settings manager of {scope} lacks the setting {setting.Name} declared for the scope kind {scope.Kind}."), nameof(manager));
                }
            }
        }

        lock (_ScopesLock)
        {
            if (!_Handed.TryAdd(id, manager))
            {
                throw new ArgumentException(Invariant($"Scope {scope} has a settings manager of the application already."), nameof(scope));
            }

            if (Targets.Exists(id))
            {
                _PublishLocked(id, manager);
            }
        }

        // A base-built manager the hand-over replaced takes its refused texts and waiting keys with it.
        _RemoveScope(_Refused, scope);
        _RemoveScope(_Waiting, scope);
        _Step();
        return new InstanceManagerHandle(this, id, manager);
    }

    /// <summary>Ends a hand-over: the scope goes when it shows this manager, and the registration goes.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="manager">The handed manager.</param>
    private void _EndHandOver(TargetInstanceId id, SettingsManager manager)
    {
        bool withdrawn = _Withdraw(id, manager);
        lock (_ScopesLock)
        {
            if (_Handed.TryGetValue(id, out SettingsManager? registered) && ReferenceEquals(registered, manager))
            {
                _ = _Handed.Remove(id);
            }
        }

        if (withdrawn)
        {
            _Step();
        }
    }

    /// <summary>The handle of one hand-over (<see cref="AddInstanceManager"/>). Thread-safe: the first dispose
    /// wins.</summary>
    /// <param name="service">The service.</param>
    /// <param name="id">The instance.</param>
    /// <param name="manager">The handed manager.</param>
    private sealed class InstanceManagerHandle(SettingsService service, TargetInstanceId id, SettingsManager manager)
        : IDisposable
    {
        /// <summary>1 after the first dispose.</summary>
        private int _Disposed;

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _Disposed, 1) == 0)
            {
                service._EndHandOver(id, manager);
            }
        }
    }

    /// <summary>Drops the refused texts of the profile scope: the pending values of the old profile were discarded with
    /// it.</summary>
    /// <param name="sender">The profile service.</param>
    /// <param name="args">The switch.</param>
    private void _OnProfileChanged(object? sender, ProfileChangedEventArgs args)
    {
        _RemoveScope(_Refused, SettingScopeId.Profile);
        _RemoveScope(_Waiting, SettingScopeId.Profile);
        _Step();
    }

    /// <summary>Removes every entry of one scope.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="entries">The dictionary.</param>
    /// <param name="scope">The scope.</param>
    private static void _RemoveScope<T>(ConcurrentDictionary<(SettingScopeId Scope, string Key), T> entries,
        SettingScopeId scope)
    {
        foreach (KeyValuePair<(SettingScopeId Scope, string Key), T> entry in entries)
        {
            if (entry.Key.Scope == scope)
            {
                _ = entries.TryRemove(entry.Key, out _);
            }
        }
    }

    #endregion

    #region Read

    /// <summary>The rows of the query, per scope in <see cref="Scopes"/> order and per scope in registration
    /// order.</summary>
    /// <param name="query">The narrowing.</param>
    /// <returns>The rows; empty when the query's scope does not exist.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    /// <remarks>Cost: O(settings) per scope; a cold path (pages and agents).</remarks>
    public IReadOnlyList<SettingRow> Read(SettingsQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        IReadOnlyList<SettingScopeId> scopes = query.Scope is { } one
            ? [one]
            : Scopes();
        List<SettingRow> rows = [];
        foreach (SettingScopeId scope in scopes)
        {
            // The manager is taken once per scope, so one read never mixes two profiles.
            if (!_TryManager(scope, out SettingsManager? manager))
            {
                continue;
            }

            foreach (Setting setting in manager.AllSettings)
            {
                SettingGroup? group = manager.GetGroup(setting.GroupName);
                string groupUiName = group?.UiName ?? setting.GroupName;
                string? groupDescription = string.IsNullOrWhiteSpace(group?.Description)
                    ? null
                    : group.Description;
                if (_Matches(query, setting, groupUiName))
                {
                    rows.Add(_Row(scope, setting, groupUiName, groupDescription));
                }
            }
        }

        return rows;
    }

    /// <summary>Whether a setting passes every narrowing of the query.</summary>
    /// <param name="query">The query.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="groupUiName">The UI name of its group.</param>
    /// <returns><see langword="true"/> when it passes.</returns>
    private static bool _Matches(SettingsQuery query, Setting setting, string groupUiName)
    {
        if (query.Group is { } group && !string.Equals(setting.GroupName, group, StringComparison.Ordinal))
        {
            return false;
        }

        if (query.Key is { } key && !string.Equals(setting.Name, key, StringComparison.Ordinal))
        {
            return false;
        }

        if (query.Search is not { Length: > 0 } search)
        {
            return true;
        }

        return setting.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || setting.UiName.Contains(search,
            StringComparison.OrdinalIgnoreCase)
            || (setting.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || groupUiName.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Builds one row; the state in the order refused, edited, waiting, set for this run, stored,
    /// default.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="groupUiName">The UI name of its group.</param>
    /// <param name="groupDescription">The description of its group, or null.</param>
    /// <returns>The row.</returns>
    private SettingRow _Row(SettingScopeId scope, Setting setting, string groupUiName, string? groupDescription = null)
    {
        string key = setting.Name;
        _ = _Refused.TryGetValue((scope, key), out string? refused);
        bool isWaiting = _Waiting.TryGetValue((scope, key), out SettingRowState waiting);

        // One snapshot of value and pending value: a concurrent edit is seen whole or not at all.
        SettingValue value = setting.Value;
        SettingValue pending = setting.PendingValue;
        bool dirty = pending != value;
        SettingRowState state = refused is not null ? SettingRowState.Invalid
            : dirty ? SettingRowState.Edited
            : isWaiting ? waiting
            : scope == SettingScopeId.Profile || scope == SettingScopeId.Application
                ? _OverrideOrStored(key, value, setting.DefaultValue)
                : value != setting.DefaultValue ? SettingRowState.Stored : SettingRowState.Default;
        // A closed set is a list for every client: an enumeration by its names, a key whose rule names the allowed
        // values (the
        // language codes) by those values.
        string[]? choices = setting.EnumMetadata is { } metadata
            ? [.. metadata.AllowedValues.Select(static allowed => allowed.Name)]
            : _Rules.ChoicesOf(key);
        bool isPath = setting.Type is SettingType.Path or SettingType.PathArray;
        return new SettingRow(key, setting.UiName, setting.Description ?? string.Empty, setting.GroupName, groupUiName,
            _Declarations.OwnerOf(scope, key), scope, setting.Type.ToString(), SettingValueText.Format(setting, value),
            SettingValueText.Format(setting, setting.DefaultValue), dirty
                ? SettingValueText.Format(setting, pending)
                : null, state, refused, choices,
            setting.LimitDefinition is { } definition ? _LimitFacts(definition) : null)
        {
            ChoiceLabels = _ChoiceLabelsOf(key, choices),
            Activation = _ActivationOf(setting.Activation),
            GroupDescription = groupDescription,
            PathKind = isPath ? setting.PathKind : null,
            PathFilters = isPath ? setting.PathFilters : null,
            AllowsRelativePath = isPath ? setting.AllowsRelativePath : null,
            Placeholder = setting.Placeholder,
        };
    }

    /// <summary>The activation a row shows for a declared one: an instance reset and a session restart are one kind for
    /// a row.</summary>
    /// <param name="activation">The declared activation.</param>
    /// <returns>The row activation; an unknown value counts as at once, the declaration's own default.</returns>
    /// <remarks>
    /// Sync: the switch over <see cref="SettingActivation"/> in <see cref="_ApplyAsync"/>, which sorts the applied
    /// keys by
    /// the same declaration.</remarks>
    private static SettingRowActivation _ActivationOf(SettingActivation activation) => activation switch
    {
        SettingActivation.SessionReset => SettingRowActivation.Reset,
        SettingActivation.Restart => SettingRowActivation.Restart,
        _ => SettingRowActivation.Immediate,
    };

    /// <summary>The English display names of a row's choices, in their order: <see cref="BaseTexts.ThemeDark"/> and
    /// <see cref="BaseTexts.ThemeLight"/> for the theme, the native name of each language
    /// (<see cref="ValueRules.NativeNameOf"/>) for
    /// <c>ui.language</c>, and the choice itself for any other key.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="choices">The row's choices, or null.</param>
    /// <returns>One label per choice, or null when <paramref name="choices"/> is null.</returns>
    /// <remarks>English only: the core does not know a window's language; the web package resolves the labels of the
    /// window
    /// language from the same values. A theme name the base does not know keeps its name as its label.
    /// Sync: <c>SettingChoiceLabels.Label</c> in NetworkInspector.BaseApp (the same rules in the window language).
    /// </remarks>
    private string[]? _ChoiceLabelsOf(string key, string[]? choices)
    {
        if (choices is null)
        {
            return null;
        }

        string[] labels = new string[choices.Length];
        for (int index = 0; index < choices.Length; index++)
        {
            string choice = choices[index];
            labels[index] = key switch
            {
                BaseSettings.Theme => _ThemeLabel(choice),
                ValueRules.Language => _Rules.NativeNameOf(choice),
                _ => choice,
            };
        }

        return labels;
    }

    /// <summary>The English base texts: the source of the theme labels a row carries.</summary>
    private static readonly BaseTexts _English = new();

    /// <summary>The English name of a theme: <c>Dark</c> for <c>dark</c>, <c>Light</c> for <c>light</c>, else the name
    /// itself.</summary>
    /// <param name="name">The theme's choice name.</param>
    /// <returns>The label.</returns>
    /// <remarks>
    /// Sync: the theme names of <c>BaseSettings</c> (private there) and <c>SettingChoiceLabels</c> in
    /// NetworkInspector.BaseApp.
    /// </remarks>
    private static string _ThemeLabel(string name) => name switch
    {
        "dark" => _English.ThemeDark,
        "light" => _English.ThemeLight,
        _ => name,
    };

    /// <summary>The state of a persisted scope's clean row: set for this run, stored, or default.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The current value.</param>
    /// <param name="defaultValue">The default.</param>
    /// <returns>The state.</returns>
    private SettingRowState _OverrideOrStored(string key, SettingValue value, SettingValue defaultValue)
    {
        if (_Overrides.IsSetForThisRun(key))
        {
            return SettingRowState.SetForThisRun;
        }

        // The files are sparse (a value equal to its default is removed), so "differs from the default" equals
        // "stored".
        return value != defaultValue
            ? SettingRowState.Stored
            : SettingRowState.Default;
    }

    /// <summary>The facts of a limit row.</summary>
    /// <param name="definition">The limit.</param>
    /// <returns>The facts.</returns>
    private static LimitRowFacts _LimitFacts(LimitDefinition definition)
    {
        LimitTexts texts = definition.Texts;
        string unit = definition.Unit is TableUnit table
            ? table.Name
            : definition.Unit.Example;
        return new LimitRowFacts(unit, definition.FormatRange(), definition.Format(definition.DefaultValue), definition
            .AllowOff, texts.OffEffect,
            [texts.Description, texts.Reason, texts.Benefit, texts.SmallerValues, texts.LargerValues]);
    }

    #endregion

    #region Edit

    /// <summary>Parses a text and makes it the pending value of a key, shared by every window and agent; nothing is
    /// saved.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The setting key.</param>
    /// <param name="valueText">The value in the text form.</param>
    /// <param name="problem">One sentence: a missing scope, an unknown key with a suggestion, or
    /// <c>{key}: '{text}' is refused: {rule}.</c>
    /// (the refusal is kept and shown as state Invalid until the key is discarded or set again).</param>
    /// <returns><see langword="true"/> when the value is pending (or equals the pending value).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="valueText"/> is
    /// null.</exception>
    public bool TrySetPending(SettingScopeId scope, string key, string valueText, [NotNullWhen(
        false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(valueText);
        if (!_TryManager(scope, out SettingsManager? manager))
        {
            problem = _MissingScope(scope);
            return false;
        }

        Setting? setting = manager.GetSetting(key);
        if (setting is null)
        {
            problem = UnknownKey(key, manager.FindSimilar(key, 1));
            return false;
        }

        // The library parses and validates type, bounds, and choices; the extra rules follow; only a value both accept
        // is pending.
        string? refusal = null;
        if (!SettingValueText.TryParse(setting, valueText, _MaxTextLength.Value, out SettingValue value,
            out SettingProblem? parseProblem))
        {
            refusal = RefusalOf(setting, valueText, parseProblem);
        }
        else if (!_Rules.TryCheck(key, value, out string? ruleProblem))
        {
            refusal = ruleProblem;
        }
        else if (!setting.TrySetPendingValue(value, out SettingProblem? setProblem))
        {
            refusal = RefusalOf(setting, valueText, setProblem);
        }

        if (refusal is null)
        {
            _ = _Refused.TryRemove((scope, key), out _);
        }
        else
        {
            _Refused[(scope, key)] = refusal;
        }

        _Step();
        problem = refusal;
        return refusal is null;
    }

    /// <summary>The sentence of an unknown key: <c>Unknown setting {key}. Did you mean {name}?</c> or
    /// <c>Unknown setting {key}.</c></summary>
    /// <param name="key">The unknown key.</param>
    /// <param name="similar">Similar keys, best first.</param>
    /// <returns>The sentence.</returns>
    internal static string UnknownKey(string key, IReadOnlyList<string> similar) => similar.Count > 0
        ? Invariant($"Unknown setting {StrictParameters.Clip(key)}. Did you mean {similar[0]}?")
        : Invariant($"Unknown setting {StrictParameters.Clip(key)}.");

    /// <summary>The refusal sentence of a text the library refused, with the rule of number ranges and
    /// choices.</summary>
    /// <param name="setting">The setting.</param>
    /// <param name="text">The text.</param>
    /// <param name="problem">The library's problem.</param>
    /// <returns><c>{key}: '{text}' is refused: {rule}.</c></returns>
    internal static string RefusalOf(Setting setting, string text, SettingProblem problem)
    {
        string clipped = StrictParameters.Clip(text);
        if (problem.Kind != SettingProblemKind.TextTooLong)
        {
            // A whole number with both bounds and an enumeration have a rule a person can act on; other problems keep
            // the library's sentence.
            if (setting.Type is SettingType.I64 or SettingType.U64 && setting.MinValue is { } min && setting
                .MaxValue is { } max)
            {
                return Invariant(
                    $"{setting.Name}: '{clipped}' is refused: a whole number from "
                    + $"{SettingValueText.Format(setting, min)} to {SettingValueText.Format(setting, max)}.");
            }

            if (setting.EnumMetadata is { } metadata)
            {
                string names = string.Join(", ", metadata.AllowedValues.Select(static allowed => allowed.Name));
                return Invariant($"{setting.Name}: '{clipped}' is refused: the choices are {names}.");
            }
        }

        return Invariant($"{setting.Name}: '{clipped}' is refused: {problem.Message}");
    }

    /// <summary>Applies every pending value of a scope; saves the applied keys of a persisted scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The keys by activation; empty lists when nothing was pending or the scope does not exist.</returns>
    /// <remarks>
    /// A save that fails leaves the values applied for this run and gives one Warning <c>Settings applied for this run
    /// but
    /// not saved: {message}</c>. Only the applied keys are saved (<c>SaveChangedAsync</c>), so a run override is never
    /// written. Perf:
    /// the save waits for the folder lock without blocking a thread (up to <c>settings.folderLockTimeout</c>); it takes
    /// no cancel, so
    /// applied values and their events never part.</remarks>
    public ValueTask<ApplyResult> ApplyAsync(SettingScopeId scope) => _ApplyAsync(scope, null);

    /// <summary>Applies the pending value of one key only (the other pending values of the scope stay
    /// pending).</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns>The key by activation, or empty lists.</returns>
    internal ValueTask<ApplyResult> ApplyAsync(SettingScopeId scope, string key) => _ApplyAsync(scope, key);

    /// <summary>Applies every pending value of a scope, or of one key.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="onlyKey">The one key, or null for every key.</param>
    /// <returns>The keys by activation.</returns>
    private async ValueTask<ApplyResult> _ApplyAsync(SettingScopeId scope, string? onlyKey)
    {
        if (!_TryManager(scope, out SettingsManager? manager))
        {
            return new ApplyResult([], [], []);
        }

        List<string> dirty = [.. manager.AllSettings.Where(setting => setting.IsDirty && (onlyKey is null || setting
            .Name == onlyKey))
            .Select(static setting => setting.Name)];
        if (dirty.Count == 0)
        {
            return new ApplyResult([], [], []);
        }

        IReadOnlyList<string> changed = manager.ApplyChanges(dirty);
        if (scope.IsPersisted && changed.Count > 0)
        {
            await _SaveAsync(manager, [.. changed]).ConfigureAwait(false);
        }

        // Sort by activation; the waiting keys are remembered for the rows.
        // Sync: _ActivationOf (a row shows the same activation
        // before any edit).
        List<string> applied = [];
        List<string> reset = [];
        List<string> restart = [];
        foreach (string key in changed)
        {
            SettingActivation activation = manager.GetSetting(key)?.Activation ?? SettingActivation.Immediate;
            switch (activation)
            {
                case SettingActivation.SessionReset:
                    reset.Add(key);
                    _Waiting[(scope, key)] = SettingRowState.WaitingForReset;
                    break;
                case SettingActivation.Restart:
                    restart.Add(key);
                    _Waiting[(scope, key)] = SettingRowState.WaitingForRestart;
                    break;
                default:
                    applied.Add(key);
                    break;
            }
        }

        _Step();
        if (changed.Count > 0)
        {
            SafeEvents.Raise(Applied, this, new SettingsAppliedEventArgs(changed), _Messages, _Source, "SettingsService.Applied");
        }

        return new ApplyResult(applied, reset, restart);
    }

    /// <summary>Puts the values of a scope that wait for a reset into effect: their rows leave the state
    /// <see cref="SettingRowState.WaitingForReset"/> (and show <see cref="SettingRowState.Stored"/> or
    /// <see cref="SettingRowState.Default"/>); values that wait for a restart stay waiting.</summary>
    /// <param name="scope">The scope that was reset, for example <c>counter:1</c>; a scope without waiting values, or
    /// one that does
    /// not exist, activates nothing.</param>
    /// <returns>How many values took effect; 0 changes nothing and raises no event.</returns>
    /// <remarks>The settings library applies every change at once and only records how it takes effect
    /// (<see cref="SettingActivation"/>): the applied value is already the setting's value, and the reset command reads
    /// it from the
    /// scope. So the activation is the base's own mark: the keys <see cref="ApplyAsync(SettingScopeId)"/> remembered as
    /// waiting for a
    /// reset are released, and <see cref="Changed"/> is raised once when any was. Called by the pipeline (through
    /// <see cref="TargetRegistry.ResetDone"/>) after the reset command the instance's kind declares answered ok.
    /// <para>Thread safety: each mark is removed only while it still says waiting for a reset (an atomic
    /// compare-and-remove), so a
    /// concurrent apply that marks a key again is never lost. Residual risk: a value applied while the reset command
    /// runs is
    /// released with that reset although the command may have read the older value; the next reset uses the new
    /// one.</para></remarks>
    internal int ActivateReset(SettingScopeId scope)
    {
        int activated = 0;
        foreach (KeyValuePair<(SettingScopeId Scope, string Key), SettingRowState> entry in _Waiting)
        {
            if (entry.Key.Scope == scope && entry.Value == SettingRowState.WaitingForReset
                && _Waiting.TryRemove(new KeyValuePair<(SettingScopeId Scope, string Key), SettingRowState>(entry.Key,
                    SettingRowState.WaitingForReset)))
            {
                activated++;
            }
        }

        if (activated > 0)
        {
            _Step();
        }

        return activated;
    }

    /// <summary>Activates the waiting values of an instance whose reset command answered ok.</summary>
    /// <param name="sender">The target registry.</param>
    /// <param name="id">The instance that was reset.</param>
    private void _OnTargetReset(object? sender, TargetInstanceId id) => _ = ActivateReset(SettingScopeId.Of(id));

    /// <summary>How many values of a scope wait for Apply now: the pending values every window and agent shares, so a
    /// tab mark reads
    /// the same count in every window.</summary>
    /// <param name="scope">The scope, for example <c>profile</c> or <c>counter:1</c>.</param>
    /// <returns>The count of settings whose pending value differs from their value; 0 for a scope that does not exist.
    /// A refused text
    /// is no pending value and does not count.</returns>
    /// <remarks>Thread safety: reads the settings library's snapshots without a lock, like <see cref="Read"/>; an edit
    /// that races the
    /// count is counted or not, never torn. Cost: O(settings of the scope), no allocation beyond the scope lookup; a
    /// page calls it per
    /// tab on the <see cref="Changed"/> event.</remarks>
    public int EditedCount(SettingScopeId scope)
    {
        if (!_TryManager(scope, out SettingsManager? manager))
        {
            return 0;
        }

        int edited = 0;
        foreach (Setting setting in manager.AllSettings)
        {
            if (setting.IsDirty)
            {
                edited++;
            }
        }

        return edited;
    }

    /// <summary>Drops every pending value and every refused text of a scope.</summary>
    /// <param name="scope">The scope; a scope that does not exist has nothing to drop.</param>
    public void Discard(SettingScopeId scope)
    {
        if (!_TryManager(scope, out SettingsManager? manager))
        {
            return;
        }

        manager.ResetChanges();
        _RemoveScope(_Refused, scope);
        _Step();
    }

    /// <summary>Returns a key to its default, current and pending; a persisted scope drops the key from its
    /// file.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The setting key.</param>
    /// <returns>Null when the key is at its default now; else the sentence of a missing scope or an unknown
    /// key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <remarks>Raises <see cref="Applied"/> with the key: the library raises no event for a reset to the
    /// default.</remarks>
    public async ValueTask<string?> RestoreDefaultAsync(SettingScopeId scope, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!_TryManager(scope, out SettingsManager? manager))
        {
            return _MissingScope(scope);
        }

        Setting? setting = manager.GetSetting(key);
        if (setting is null)
        {
            return UnknownKey(key, manager.FindSimilar(key, 1));
        }

        setting.ResetToDefault();
        if (scope.IsPersisted)
        {
            await _SaveAsync(manager, [key]).ConfigureAwait(false);
        }

        _ = _Refused.TryRemove((scope, key), out _);
        _Step();
        SafeEvents.Raise(Applied, this, new SettingsAppliedEventArgs([key]), _Messages, _Source, "SettingsService.Applied");
        return null;
    }

    /// <summary>Saves keys of a persisted scope; a failure is one Warning, the values stay applied for this
    /// run.</summary>
    /// <param name="manager">The manager.</param>
    /// <param name="keys">The keys.</param>
    /// <returns>A task that ends when the keys are saved or the failure is reported; it never throws for a save
    /// failure.</returns>
    private async ValueTask _SaveAsync(SettingsManager manager, string[] keys)
    {
        try
        {
            await manager.SaveChangedAsync(keys).ConfigureAwait(false);
        }
        catch (PersistenceSettingsException exception)
        {
            _Messages.Emit(MessageType.Warning, _Source, Invariant($"Settings applied for this run but not saved: {exception.Message}"));
        }
    }

    #endregion

    #region Plugin declarations

    /// <summary>Checks a plugin's declaration before anything of the plugin is published: it registers on a scratch
    /// manager and
    /// none of its groups or keys exists in the scope already.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <param name="register">The plugin's registration.</param>
    /// <param name="owner">The plugin's UI name.</param>
    /// <returns>Why the declaration is refused, or null.</returns>
    internal string? CheckLate(SettingScopeId scopeKind, Action<SettingsRegistrar> register, string owner)
    {
        if (!_Declarations.IsDeclaredScopeKind(scopeKind))
        {
            return Invariant($"The setting scope kind {scopeKind} of {owner} is not declared; use application, profile, or a scope kind of the application.");
        }

        using SettingsManager scratch = new();
        try
        {
            register(new SettingsRegistrar(scratch));
        }
        catch (Exception exception)
        {
            // Plugin code: any exception refuses the commit, so nothing of the plugin is published.
            return Invariant($"The settings of {owner} cannot be registered: {SafeExceptionText.Message(exception)}");
        }

        SettingsManager? real = _ManagerOfKind(scopeKind);
        if (real is null)
        {
            return null;
        }

        // A plugin's settings sit in groups of their own and never replace a key of another owner.
        foreach (string group in scratch.AllGroups)
        {
            if (group.Length > 0 && real.GetGroup(group) is not null)
            {
                return Invariant($"The settings group {group} of {owner} exists already.");
            }
        }

        foreach (Setting setting in scratch.AllSettings)
        {
            if (real.GetSetting(setting.Name) is not null)
            {
                return Invariant($"The setting {setting.Name} of {owner} is declared already by {_Declarations.OwnerOf(scopeKind, setting.Name)}.");
            }
        }

        return null;
    }

    /// <summary>Adds a checked plugin declaration and runs it on the managers of its scope now; later managers run it
    /// too. The run
    /// overrides of the new keys are applied (a refusal is one Warning: the start is over).</summary>
    /// <param name="declaration">The declaration (checked with <see cref="CheckLate"/>).</param>
    internal void AddLate(SettingsDeclaration declaration)
    {
        _Declarations.AddLate(declaration);
        SettingScopeId kind = declaration.ScopeKind;
        List<SettingsManager> managers = [];
        if (kind == SettingScopeId.Application)
        {
            managers.Add(_Application);
        }
        else if (kind == SettingScopeId.Profile)
        {
            managers.Add(_Profiles.Current.Manager);
        }
        else
        {
            foreach ((TargetInstanceId id, SettingsManager instance) in Volatile.Read(ref _Instances))
            {
                if (id.Kind == kind.Kind)
                {
                    managers.Add(instance);
                }
            }
        }

        foreach (SettingsManager manager in managers)
        {
            _Declarations.RunOne(declaration, manager, new SettingsRegistrar(manager));
            if (kind.IsPersisted && !_Overrides.TryApplyTo(manager, out string? refused))
            {
                _Messages.Emit(MessageType.Warning, _Source, refused);
            }
        }

        _Step();
    }

    /// <summary>The keys the instance scopes hold, for the check of unknown run overrides.</summary>
    /// <returns>The keys.</returns>
    internal HashSet<string> InstanceKeys() => _Declarations.InstanceKeys();

    /// <summary>A manager of a scope kind now: the application, the active profile, or the first live instance of the
    /// kind.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <returns>The manager, or null when no instance of the kind lives.</returns>
    private SettingsManager? _ManagerOfKind(SettingScopeId scopeKind)
    {
        if (scopeKind == SettingScopeId.Application)
        {
            return _Application;
        }

        if (scopeKind == SettingScopeId.Profile)
        {
            return _Profiles.Current.Manager;
        }

        foreach ((TargetInstanceId id, SettingsManager instance) in Volatile.Read(ref _Instances))
        {
            if (id.Kind == scopeKind.Kind)
            {
                return instance;
            }
        }

        return null;
    }

    #endregion

    #region Version

    /// <summary>Steps the version and raises <see cref="Changed"/>; called outside every lock.</summary>
    private void _Step()
    {
        _ = Interlocked.Increment(ref _Version);
        SafeEvents.Raise(Changed, this, _Messages, _Source, "SettingsService.Changed");
    }

    #endregion
}
