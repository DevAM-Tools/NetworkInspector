// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.UserSettings;

/// <summary>
/// The settings an application declares, per scope kind: the application scope, the profile scope, and the scope kinds
/// of target
/// instances. A declaration is an action that registers settings on a <see cref="SettingsRegistrar"/>; it runs once per
/// settings
/// manager of its scope, so a profile switch and each new target instance run it again (a <see cref="Setting"/> binds
/// to one
/// manager). Filled from <c>Main</c> before <see cref="CoreBuilder.BuildAsync"/> and frozen by it; plugins add theirs
/// later through
/// <see cref="BasePluginBuilder.AddSettings"/>.
/// </summary>
/// <remarks>Thread safety: the public members run on the build thread before the build. After it, the declarations are
/// read from
/// any thread and a plugin commit appends one by compare-exchange; readers take a snapshot array, no lock is held.
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para></remarks>
/// <seealso cref="SettingsService"/>
public sealed class SettingsDeclarations
{
    #region State

    /// <summary>The owner text of every setting the base registers.</summary>
    internal const string BaseOwner = BaseCommandSet.Owner;

    /// <summary>The declarations in the order they were added; replaced as a whole by compare-exchange, so a reader
    /// takes a
    /// snapshot without a lock and a plugin commit appends without blocking one.</summary>
    private SettingsDeclaration[] _Items = [];

    /// <summary>The limit definitions of the application scope with their owners; filled before the build
    /// only.</summary>
    private readonly List<(LimitDefinition Definition, string Owner)> _Limits = [];

    /// <summary>The scope kinds of target instances with their owners (ordinal); filled before the build, read-only
    /// after it.</summary>
    private readonly Dictionary<string, string> _ScopeKinds = new(StringComparer.Ordinal);

    /// <summary>The owner of every key a declaration registered, by scope kind and key.</summary>
    private readonly ConcurrentDictionary<(string ScopeKind, string Key), string> _Owners = new();

    /// <summary>1 after the build; later additions come from plugins only. Published with a volatile write by the build
    /// thread.</summary>
    private volatile bool _Frozen;

    /// <summary>Creates the empty declarations of one builder.</summary>
    internal SettingsDeclarations()
    {
    }

    #endregion

    #region Add

    /// <summary>Declares settings of one scope kind.</summary>
    /// <param name="scopeKind"><see cref="SettingScopeId.Application"/>, <see cref="SettingScopeId.Profile"/>, or
    /// <c>(kind, null)</c>
    /// of a kind added with <see cref="AddScopeKind"/>.</param>
    /// <param name="owner">Who declares them (the UI name of the application or plugin); shown on every row.</param>
    /// <param name="register">Registers groups and settings; runs once per manager of the scope.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The scope kind is an instance or a kind that was not added.</exception>
    /// <exception cref="InvalidOperationException">Called after the build.</exception>
    public void Add(SettingScopeId scopeKind, string owner, Action<SettingsRegistrar> register)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentNullException.ThrowIfNull(register);
        _ThrowIfFrozen();
        _CheckScopeKind(scopeKind);
        _Append(new SettingsDeclaration(scopeKind, owner, register, null));
    }

    /// <summary>Declares limits of the application scope; each is registered with activation at once.</summary>
    /// <param name="limits">The definitions.</param>
    /// <param name="owner">Who declares them.</param>
    /// <exception cref="ArgumentNullException">An argument or a definition is null.</exception>
    /// <exception cref="InvalidOperationException">Called after the build.</exception>
    public void AddLimits(IReadOnlyList<LimitDefinition> limits, string owner)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        _ThrowIfFrozen();
        foreach (LimitDefinition definition in limits)
        {
            ArgumentNullException.ThrowIfNull(definition);
            _Limits.Add((definition, owner));
        }
    }

    /// <summary>Adds a scope kind: every live target instance of that kind gets its own in-memory settings.</summary>
    /// <param name="kind">A target kind (added with <c>Commands.AddTargetKind</c>; checked at build).</param>
    /// <param name="owner">Who adds it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The kind is added twice or is <c>application</c> or
    /// <c>profile</c>.</exception>
    /// <exception cref="InvalidOperationException">Called after the build.</exception>
    public void AddScopeKind(string kind, string owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        if (kind == SettingScopeId.Application.Kind || kind == SettingScopeId.Profile.Kind)
        {
            throw new ArgumentException(Invariant($"The setting scope kind {kind} is reserved."), nameof(kind));
        }

        _ThrowIfFrozen();
        if (!_ScopeKinds.TryAdd(kind, owner))
        {
            throw new ArgumentException(Invariant($"The setting scope kind {kind} is added already by {_ScopeKinds[kind]}."), nameof(kind));
        }
    }

    /// <summary>Appends a plugin's declaration after the build; the caller runs it on the current managers.</summary>
    /// <param name="declaration">The declaration with its plugin side.</param>
    /// <exception cref="ArgumentException">The scope kind is unknown.</exception>
    internal void AddLate(SettingsDeclaration declaration)
    {
        _CheckScopeKind(declaration.ScopeKind);
        _Append(declaration);
    }

    /// <summary>Appends one declaration by compare-exchange.</summary>
    /// <param name="declaration">The declaration.</param>
    private void _Append(SettingsDeclaration declaration)
    {
        while (true)
        {
            SettingsDeclaration[] current = Volatile.Read(ref _Items);
            SettingsDeclaration[] next = [.. current, declaration];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Items, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>Refuses a change after the build.</summary>
    private void _ThrowIfFrozen()
    {
        if (_Frozen)
        {
            throw new InvalidOperationException("The settings declarations are frozen by BuildAsync; plugins add theirs with AddSettings.");
        }
    }

    /// <summary>Refuses a scope kind that is no declared kind.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <exception cref="ArgumentException">An instance, or a kind that was not added.</exception>
    private void _CheckScopeKind(SettingScopeId scopeKind)
    {
        if (!IsDeclaredScopeKind(scopeKind))
        {
            throw new ArgumentException(Invariant($"The setting scope kind {scopeKind} is not declared; use application, profile, or a kind added with AddScopeKind."),
                nameof(scopeKind));
        }
    }

    #endregion

    #region Build

    /// <summary>Freezes the declarations and checks that every scope kind is a target kind.</summary>
    /// <param name="targetKinds">The target kinds of the command registry.</param>
    /// <param name="problem">
    /// <c>The setting scope kind {kind} is no target kind; add it with Commands.AddTargetKind.</c>
    /// </param>
    /// <returns><see langword="false"/> when a scope kind is no target kind.</returns>
    internal bool TryFreeze(IReadOnlyCollection<string> targetKinds, [NotNullWhen(false)] out string? problem)
    {
        _Frozen = true;
        foreach (string kind in _ScopeKinds.Keys)
        {
            if (!targetKinds.Contains(kind))
            {
                problem = Invariant($"The setting scope kind {kind} is no target kind; add it with Commands.AddTargetKind.");
                return false;
            }
        }

        problem = null;
        return true;
    }

    /// <summary>Whether <paramref name="kind"/> is a scope kind of target instances.</summary>
    /// <param name="kind">The target kind.</param>
    /// <returns><see langword="true"/> when instances of the kind get settings.</returns>
    /// <remarks>Lock-free: the dictionary is read-only once the build froze it.</remarks>
    internal bool IsScopeKind(string kind) => _ScopeKinds.ContainsKey(kind);

    /// <summary>The limits of the application scope with their owners; read once by the build.</summary>
    internal IReadOnlyList<(LimitDefinition Definition, string Owner)> Limits => _Limits;

    /// <summary>The declarations of one scope kind, in the order they were added.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <returns>A snapshot.</returns>
    internal SettingsDeclaration[] Of(SettingScopeId scopeKind) => Array.FindAll(Volatile.Read(ref _Items), item => item
        .ScopeKind == scopeKind);

    #endregion

    #region Owners

    /// <summary>Records the owner of every setting <paramref name="manager"/> holds now that has none yet.</summary>
    /// <param name="scopeKind">The scope kind of the manager.</param>
    /// <param name="manager">The manager after a declaration ran.</param>
    /// <param name="owner">The owner of the declaration.</param>
    internal void RecordOwners(SettingScopeId scopeKind, SettingsManager manager, string owner)
    {
        string kind = scopeKind.Kind;
        foreach (Setting setting in manager.AllSettings)
        {
            _ = _Owners.TryAdd((kind, setting.Name), owner);
        }
    }

    /// <summary>Records the owner of one key when it has none yet.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <param name="key">The setting key.</param>
    /// <param name="owner">The owner.</param>
    internal void RecordOwner(SettingScopeId scopeKind, string key, string owner) => _ = _Owners.TryAdd((scopeKind.Kind,
        key), owner);

    /// <summary>The owner of a key; the base when no declaration registered it.</summary>
    /// <param name="scope">The scope (its kind is used).</param>
    /// <param name="key">The setting key.</param>
    /// <returns>The owner text.</returns>
    internal string OwnerOf(SettingScopeId scope, string key) => _Owners.TryGetValue((scope.Kind, key),
        out string? owner)
        ? owner
        : BaseOwner;

    /// <summary>Records the base keys of a manager before any declaration ran, so a declaration never claims
    /// them.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <param name="manager">The manager with the base settings only.</param>
    internal void RecordBase(SettingScopeId scopeKind, SettingsManager manager) => RecordOwners(scopeKind, manager,
        BaseOwner);

    #endregion

    #region Run

    /// <summary>Runs every declaration of a scope kind on a manager, in order, and records the owners. A plugin
    /// declaration that
    /// throws disables that plugin and the next declaration still runs; an application declaration that throws is a bug
    /// of the
    /// application and propagates.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <param name="manager">A new manager of that scope.</param>
    /// <exception cref="Exception">An application declaration threw.</exception>
    internal void RunOn(SettingScopeId scopeKind, SettingsManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        SettingsRegistrar registrar = new(manager);
        foreach (SettingsDeclaration declaration in Of(scopeKind))
        {
            RunOne(declaration, manager, registrar);
        }
    }

    /// <summary>Runs one declaration on a manager and records the owners; a plugin's throw disables that
    /// plugin.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="manager">The manager of its scope.</param>
    /// <param name="registrar">The registrar of <paramref name="manager"/>.</param>
    /// <exception cref="Exception">An application declaration threw.</exception>
    /// <remarks>Security: a plugin's registration runs inline, contained against exceptions only, not bounded in time.
    /// Threat: a
    /// registration that never returns blocks the thread that runs it (queue <c>app</c> for a profile switch).
    /// Mitigation: the plugin
    /// guide requires a prompt return. Rejected: abandoning it at <c>plugins.callTimeout</c> on a pool thread, because
    /// the abandoned
    /// call would keep writing into this live manager, a data race in the settings. Residual risk: a hanging
    /// registration blocks
    /// that thread (an owner decision; the plugin guide § 10 states it).</remarks>
    internal void RunOne(SettingsDeclaration declaration, SettingsManager manager, SettingsRegistrar registrar)
    {
        if (declaration.Plugin is not { } plugin)
        {
            declaration.Register(registrar);
            RecordOwners(declaration.ScopeKind, manager, declaration.Owner);
            return;
        }

        // Plugin code: a throw is contained; the plugin is disabled with the reason, the other declarations still run.
        if (plugin.IsDisabled())
        {
            return;
        }

        try
        {
            declaration.Register(registrar);
            RecordOwners(declaration.ScopeKind, manager, declaration.Owner);
        }
        catch (Exception exception)
        {
            plugin.Disable(Invariant($"its settings could not be registered: {SafeExceptionText.Message(exception)}"));
        }
    }

    /// <summary>The keys the instance scopes hold: every declaration of every scope kind run on a scratch manager.
    /// Plugin
    /// declarations run contained (a throw disables the plugin).</summary>
    /// <returns>The keys (ordinal).</returns>
    /// <remarks>Cost: one scratch manager per scope kind; called on the start and after the plugin load only.</remarks>
    internal HashSet<string> InstanceKeys()
    {
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (string kind in _ScopeKinds.Keys)
        {
            using SettingsManager scratch = new();
            RunOn(new SettingScopeId(kind, null), scratch);
            foreach (Setting setting in scratch.AllSettings)
            {
                _ = keys.Add(setting.Name);
            }
        }

        return keys;
    }

    /// <summary>Whether a scope kind can carry declarations: application, profile, or an added kind.</summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <returns><see langword="true"/> when declared.</returns>
    internal bool IsDeclaredScopeKind(SettingScopeId scopeKind) => scopeKind == SettingScopeId.Application || scopeKind
        == SettingScopeId.Profile
        || (scopeKind.Instance is null && scopeKind.Kind is not null && IsScopeKind(scopeKind.Kind));

    #endregion
}

/// <summary>The plugin side of a plugin's declaration: whether it is disabled and how to disable it.</summary>
/// <param name="IsDisabled">Whether the containment disabled the plugin.</param>
/// <param name="Disable">Disables the plugin with a reason.</param>
internal sealed record SettingsDeclarationPlugin(Func<bool> IsDisabled, Action<string> Disable);

/// <summary>One declaration. Immutable.</summary>
/// <param name="ScopeKind">The scope kind.</param>
/// <param name="Owner">The owner text.</param>
/// <param name="Register">The registration.</param>
/// <param name="Plugin">The plugin side, or null for a declaration of the application.</param>
internal sealed record SettingsDeclaration(SettingScopeId ScopeKind, string Owner, Action<SettingsRegistrar> Register,
    SettingsDeclarationPlugin? Plugin);