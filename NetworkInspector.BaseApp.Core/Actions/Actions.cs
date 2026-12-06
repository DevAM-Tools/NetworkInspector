// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Actions;

/// <summary>What an element stands for when a person points at it: a subject kind and a value, for example
/// <c>counter:1</c>.</summary>
/// <param name="Kind">The subject kind: a base kind (<c>message</c>, <c>job</c>, <c>command</c>, <c>plugin</c>,
/// <c>widget</c>), a target
/// kind, or a kind the application or a plugin declared.</param>
/// <param name="Value">The value within the kind, for example the instance text <c>1</c> of a counter.</param>
/// <remarks>Security: the value is data, never trusted by an action: the action turns it into the parameters of its
/// command, which the
/// command pipeline reads strictly and validates like any other call.</remarks>
/// <seealso cref="ActionDefinition"/>
public readonly record struct Subject(string Kind, string Value)
{
    /// <summary>The text form <c>kind:value</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Kind + ":" + Value;
}

/// <summary>Whether an action can run for one subject now, and why not.</summary>
/// <remarks>Invariant: a disabled state carries a reason, a sentence for the person that each window resolves in its
/// own language
/// (<c>Already 0</c>, <c>Bereits 0</c>): the constructor refuses a disabled state without one, so a person always
/// learns why an action
/// does nothing. <c>new ActionState()</c> is enabled (the explicit parameterless constructor; a struct's own would zero
/// it).
/// <c>default(ActionState)</c> still reads disabled without a reason: the menus treat it as a broken check (left out,
/// one Error).
/// Two states are equal only with the same <see cref="LocalText"/> instance as reason (a text compares by
/// reference).</remarks>
/// <seealso cref="ActionDefinition"/>
public readonly record struct ActionState
{
    /// <summary>An enabled state without a reason.</summary>
    public ActionState()
        : this(true, null)
    {
    }

    /// <summary>Creates a state.</summary>
    /// <param name="enabled">Whether the action can run.</param>
    /// <param name="reason">Why it cannot run; required while <paramref name="enabled"/> is false, ignored as null
    /// while enabled.</param>
    /// <exception cref="ArgumentException"><paramref name="enabled"/> is false and <paramref name="reason"/> is
    /// null.</exception>
    public ActionState(bool enabled = true, LocalText? reason = null)
    {
        if (!enabled && reason is null)
        {
            throw new ArgumentException("A disabled action state needs a reason: the person must learn why the action does nothing.", nameof(reason));
        }

        Enabled = enabled;
        Reason = reason;
    }

    /// <summary>Whether the action can run.</summary>
    public bool Enabled { get; }

    /// <summary>Why it cannot run, or null while it can.</summary>
    public LocalText? Reason { get; }

    /// <summary>Whether the state keeps its invariant: <see langword="default"/> is the one state that does
    /// not.</summary>
    internal bool IsValid => Enabled || Reason is not null;
}

/// <summary>One thing a person can do with a subject of one kind: label, icon, tooltip, the command it runs with
/// parameters taken from
/// the subject, and a check that answers enabled or disabled with a reason.</summary>
/// <param name="Id">The unique action id: two or more dot-separated parts of a lower-case letter followed by letters
/// and digits, at most
/// 128 characters (the rule of a command name), for example <c>sample.counter.reset</c>.</param>
/// <param name="Label">What a menu entry or a tool reads, in the window language.</param>
/// <param name="Icon">The icon name (1 to 64 lower-case letters, digits, and dashes in parts joined by dots, for
/// example
/// <c>refresh-cw</c> or an application icon <c>sample.flask</c>), or <see langword="null"/> for none.</param>
/// <param name="Tooltip">What the action does, in the window language.</param>
/// <param name="SubjectKind">The subject kind the action applies to, or <see langword="null"/> for an action without a
/// subject.</param>
/// <param name="CommandName">The command the action runs; it must exist when the action is published.</param>
/// <param name="Parameters">Builds the JSON parameters of the command from the subject. Build them with a JSON writer,
/// never by pasting
/// the subject's value into a text: the value is data.</param>
/// <param name="Check">Answers whether the action can run for a subject now, or <see langword="null"/> for
/// always.</param>
/// <remarks>Immutable as a record; the delegates must be thread-safe and cheap, because a menu calls them each time it
/// opens.</remarks>
/// <example>
/// <code>
/// builder.Actions.AddAction(new ActionDefinition("sample.counter.reset", LocalText.Of&lt;SampleTexts&gt;(static t
/// =&gt; t.ResetToZero),
/// Icons.Rotate, LocalText.Of&lt;SampleTexts&gt;(static t =&gt; t.ResetThisCounterTip), "counter",
/// "sample.counter.reset",
///     static subject =&gt; JsonSerializer.Serialize(new CounterResetParameters(subject.Value), BaseJson.Options),
/// subject =&gt; counter.Read() == 0 ? new ActionState(false, LocalText.Of&lt;SampleTexts&gt;(static t =&gt;
/// t.AlreadyZero)) : new ActionState()));
/// </code>
/// </example>
/// <seealso cref="ActionRegistry"/>
/// <seealso cref="Subject"/>
/// <seealso cref="ActionState"/>
public sealed record ActionDefinition(string Id, LocalText Label, string? Icon, LocalText Tooltip, string? SubjectKind,
    string CommandName,
    Func<Subject, string> Parameters, Func<Subject, ActionState>? Check = null);

/// <summary>One published action with who defined it.</summary>
/// <param name="Definition">The definition.</param>
/// <param name="Owner">Who defined it: <c>Base</c>, the application's display name, or a plugin's UI name.</param>
/// <param name="PluginName">The unique name of the plugin that defined it, or <see langword="null"/> for the base and
/// the application;
/// its delegates run through the plugin containment by this name.</param>
internal sealed record ActionEntry(ActionDefinition Definition, string Owner, string? PluginName);

/// <summary>One declared subject kind with who declared it.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="UiName">The name a person reads for the kind, or <see langword="null"/> for the base kinds, which carry
/// no UI name
/// (no surface shows the name of a subject kind).</param>
/// <param name="Owner">Who declared it.</param>
internal readonly record struct SubjectKindEntry(string Kind, LocalText? UiName, string Owner);

/// <summary>One action evaluated for one subject: what a menu entry needs to show and run it.</summary>
/// <param name="Definition">The action.</param>
/// <param name="Owner">Who defined it: <c>Base</c>, the application's display name, or a plugin's UI name.</param>
/// <param name="PluginUiName">The UI name of the plugin that defined it (the name of its submenu), or
/// <see langword="null"/> for the
/// base and the application.</param>
/// <param name="State">Whether it can run for the subject now, as its check answered at the read.</param>
/// <param name="Parameters">The JSON parameters its command runs with for the subject.</param>
/// <param name="Target">The target instance its command runs on (<c>counter:1</c>): the subject itself when the command
/// declares the
/// subject's kind as its target kind, else <see langword="null"/>.</param>
/// <remarks>Immutable; a snapshot of one read: read again when the menu opens again.</remarks>
/// <seealso cref="ActionRegistry.ForSubject"/>
public sealed record SubjectAction(ActionDefinition Definition, string Owner, string? PluginUiName, ActionState State,
    string Parameters,
    string? Target = null);

/// <summary>
/// The actions and subject kinds of an application: the base kinds, every target kind, and the kinds and actions the
/// application adds
/// before the start; frozen by the start (every declaration checked), extended later only by plugins as a whole (all or
/// nothing).
/// </summary>
/// <remarks>
/// Thread safety: reads take a published immutable snapshot with a volatile read; writes (the application's adds, the
/// freeze, a plugin's
/// add) take one <see cref="Lock"/>, because the duplicate check and the publish must be one step. The section checks
/// and publishes:
/// no I/O, no callback, no plugin code. Rejected: a compare-exchange loop, which would repeat every check on each
/// retry. A plugin's
/// add runs on the loader's one thread anyway, so the lock is never contended in practice.
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para>
/// </remarks>
/// <seealso cref="ActionDefinition"/>
/// <seealso cref="CommandRegistry"/>
public sealed class ActionRegistry
{
    #region State

    /// <summary>Longest icon name.</summary>
    private const int _MaxIconLength = 64;

    /// <summary>The source of the messages of the registry.</summary>
    private const string _Source = "actions";

    /// <summary>The subject kinds of the base, owner <c>Base</c>.</summary>
    /// <remarks>Sync: NetworkInspector.BaseApp/README.md § Actions (the base kinds).</remarks>
    internal static readonly string[] BaseKinds = ["message", "job", "command", "plugin", "widget"];

    /// <summary>Guards the write state.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The owner of what the application adds: its display name.</summary>
    private readonly string _ApplicationOwner;

    /// <summary>The kinds of the base and the application until the freeze, by kind.</summary>
    private readonly Dictionary<string, SubjectKindEntry> _PendingKinds = new(StringComparer.Ordinal);

    /// <summary>The actions of the base and the application in registration order until the freeze.</summary>
    private readonly List<ActionEntry> _PendingActions = [];

    /// <summary>The kinds an element named that nobody declared, each reported once.</summary>
    /// <remarks>The kinds come from the code of the application and its plugins (an element declares its subject kind),
    /// so the set
    /// holds at most the kinds that code names wrongly.</remarks>
    private readonly ConcurrentDictionary<string, byte> _Warned = new(StringComparer.Ordinal);

    /// <summary>The published snapshot.</summary>
    private Snapshot _Published = new(FrozenDictionary<string, SubjectKindEntry>.Empty, [], 0);

    /// <summary>Whether the registry was frozen.</summary>
    private bool _Frozen;

    /// <summary>The plugin seam, once attached.</summary>
    private PluginContainment? _Containment;

    /// <summary>The frozen command registry, once frozen: an action's command decides whether the subject is the call's
    /// target.</summary>
    private CommandRegistry? _Commands;

    /// <summary>The actions of the base and the application whose functions failed, each reported once per
    /// run.</summary>
    private readonly ConcurrentDictionary<string, byte> _Failed = new(StringComparer.Ordinal);

    /// <summary>The message hub, once attached.</summary>
    private IMessageSink? _Messages;

    /// <summary>Creates the registry of one application run with the base kinds; <see cref="CoreBuilder.Actions"/>
    /// holds it.</summary>
    /// <param name="applicationOwner">The owner of what the application adds: its display name.</param>
    /// <remarks>The owner is not checked here: an invalid identity refuses the start before anything is
    /// published.</remarks>
    internal ActionRegistry(string applicationOwner)
    {
        ArgumentNullException.ThrowIfNull(applicationOwner);
        _ApplicationOwner = applicationOwner;
        foreach (string kind in BaseKinds)
        {
            _PendingKinds.Add(kind, new SubjectKindEntry(kind, null, BaseCommandSet.Owner));
        }
    }

    /// <summary>The kinds, the actions in order, and the version of one publish. Immutable.</summary>
    /// <param name="Kinds">Every declared kind.</param>
    /// <param name="Actions">Every action: the base's and the application's in registration order, then each plugin's
    /// in load order.</param>
    /// <param name="Version">Counts the publishes, so a cursor of an older list is refused.</param>
    private sealed record Snapshot(FrozenDictionary<string, SubjectKindEntry> Kinds, IReadOnlyList<ActionEntry> Actions,
        long Version);

    #endregion

    #region Registration

    /// <summary>Declares a subject kind of the application, so its actions and elements may name it.</summary>
    /// <param name="kind">The kind: <c>[a-z][a-z0-9]*</c>, at most 64 characters.</param>
    /// <param name="uiName">The name a person reads for the kind, for example <c>Packet</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="kind"/> or <paramref name="uiName"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException">The kind breaks its rule or is declared already (the sentence names both
    /// owners).</exception>
    /// <exception cref="InvalidOperationException">The application started: only plugins add later.</exception>
    /// <remarks>Every target kind is a subject kind already; declaring it again is refused at the start, naming both
    /// owners.</remarks>
    /// <example><code>
    /// builder.Actions.AddSubjectKind("packet", LocalText.Of&lt;MyTexts&gt;(static t =&gt; t.PacketKind));
    /// </code></example>
    public void AddSubjectKind(string kind, LocalText uiName) => AddKind(kind, uiName, _ApplicationOwner);

    /// <summary>Adds an action of the application; its subject kind and its command are checked at the start, when
    /// every kind and
    /// command is known.</summary>
    /// <param name="action">The action.</param>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is null.</exception>
    /// <exception cref="ArgumentException">The action breaks a rule of <see cref="ActionDefinition"/>, or its id is
    /// defined already
    /// (the sentence names the id and both owners).</exception>
    /// <exception cref="InvalidOperationException">The application started: only plugins add later.</exception>
    /// <remarks>At the start an undeclared subject kind refuses the start with
    /// <c>Subject kind {kind} is not declared.</c>, and a
    /// command that does not exist with a sentence naming it.</remarks>
    public void AddAction(ActionDefinition action) => Add(action, _ApplicationOwner, null);

    /// <summary>Declares a subject kind before the start.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="uiName">The UI name.</param>
    /// <param name="owner">Who declares it, 1 to 200 characters.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The kind breaks its rule or is declared already, or the owner breaks its
    /// rule.</exception>
    /// <exception cref="InvalidOperationException">The registry is frozen.</exception>
    internal void AddKind(string kind, LocalText uiName, string owner)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(uiName);
        CommandRegistry.CheckOwner(owner);
        if (KindProblem(kind) is { } problem)
        {
            throw new ArgumentException(problem, nameof(kind));
        }

        lock (_Lock)
        {
            if (_Frozen)
            {
                throw new InvalidOperationException(Invariant($"The subject kind {kind} is declared after the start; plugins declare theirs as a whole."));
            }

            if (_PendingKinds.TryGetValue(kind, out SubjectKindEntry existing))
            {
                throw new ArgumentException(KindTaken(kind, owner, existing.Owner), nameof(kind));
            }

            _PendingKinds.Add(kind, new SubjectKindEntry(kind, uiName, owner));
        }
    }

    /// <summary>Adds an action of the base or the application before the start.</summary>
    /// <param name="action">The action.</param>
    /// <param name="owner">Who defines it, 1 to 200 characters.</param>
    /// <param name="pluginName">The unique plugin name, or <see langword="null"/>; only tests pass a plugin name
    /// here.</param>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> or <paramref name="owner"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException">The action breaks a rule or its id is defined already, or the owner breaks
    /// its rule.</exception>
    /// <exception cref="InvalidOperationException">The registry is frozen.</exception>
    internal void Add(ActionDefinition action, string owner, string? pluginName)
    {
        ArgumentNullException.ThrowIfNull(action);
        CommandRegistry.CheckOwner(owner);
        if (ShapeProblem(action) is { } problem)
        {
            throw new ArgumentException(problem, nameof(action));
        }

        lock (_Lock)
        {
            if (_Frozen)
            {
                throw new InvalidOperationException(Invariant($"The action {action.Id} is added after the start; plugins add theirs as a whole."));
            }

            ActionEntry? existing = _PendingActions.Find(entry => string.Equals(entry.Definition.Id, action.Id,
                StringComparison.Ordinal));
            if (existing is not null)
            {
                throw new ArgumentException(IdTaken(action.Id, owner, existing.Owner), nameof(action));
            }

            _PendingActions.Add(new ActionEntry(action, owner, pluginName));
        }
    }

    /// <summary>The first rule an action breaks, checked without the other declarations.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The sentence, or <see langword="null"/> when the action keeps every rule.</returns>
    /// <remarks>A positional record lets a caller pass null for a member its type declares non-null, so each one is
    /// checked here.</remarks>
    internal static string? ShapeProblem(ActionDefinition action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Id is null || !CommandDefinition.IsValidName(action.Id))
        {
            return Invariant($"The action id '{StrictParameters.Clip(action.Id ?? string.Empty)}' is not 2 or more dot-separated parts of a lower-case letter followed by letters and digits, at most 128 characters.");
        }

        if (action.Label is null || action.Tooltip is null || action.Parameters is null)
        {
            return Invariant($"The action {action.Id} needs a label, a tooltip, and a parameters function.");
        }

        if (action.Icon is not null && !_IsValidIcon(action.Icon))
        {
            return Invariant($"The icon of the action {action.Id} is not 1 to {_MaxIconLength} lower-case letters, digits, dashes, and dots.");
        }

        if (action.SubjectKind is { } kind && KindProblem(kind) is { } kindProblem)
        {
            return Invariant($"The action {action.Id}: {kindProblem}");
        }

        return action.CommandName is null || !CommandDefinition.IsValidName(action.CommandName)
            ? Invariant($"The command name '{StrictParameters.Clip(action.CommandName ?? string.Empty)}' of the action {action.Id} is not a command name.")
            : null;
    }

    /// <summary>The sentence of a kind text that breaks the kind rule.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The sentence, or <see langword="null"/> for a valid kind.</returns>
    internal static string? KindProblem(string kind) => CommandDefinition.IsValidKind(kind)
        ? null
        : Invariant($"The subject kind '{StrictParameters.Clip(kind)}' is not a lower-case letter followed by lower-case letters and digits, at most {CommandDefinition.MaxKindLength} characters.");

    /// <summary>Whether an icon name is 1 to 64 lower-case letters, digits, and dashes in parts joined by single dots
    /// (a bundled name
    /// such as <c>refresh-cw</c>, or an application icon such as <c>sample.flask</c>).</summary>
    /// <param name="icon">The icon name.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    /// <remarks>
    /// Sync: the icon name rule of NetworkInspector.BaseApp <c>IconCatalog.IsValidName</c> and of <c>PageRegistry</c>
    /// here
    /// (the same rule, written out because this package cannot see the web package).</remarks>
    private static bool _IsValidIcon(string icon)
    {
        if (icon.Length is 0 or > _MaxIconLength)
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

    /// <summary>The sentence of a subject kind declared a second time.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="owner">Who declares it now.</param>
    /// <param name="existing">Who declared it first.</param>
    /// <returns>The sentence.</returns>
    internal static string KindTaken(string kind, string owner, string existing) =>
        Invariant($"The subject kind {kind} of {owner} is declared already by {existing}.");

    /// <summary>The sentence of an action id defined a second time.</summary>
    /// <param name="id">The id.</param>
    /// <param name="owner">Who defines it now.</param>
    /// <param name="existing">Who defined it first.</param>
    /// <returns>The sentence.</returns>
    internal static string IdTaken(string id, string owner, string existing) => Invariant($"The action {id} of {owner} is defined already by {existing}.");

    /// <summary>The sentence of a subject kind nobody declared.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The sentence.</returns>
    internal static string KindNotDeclared(string kind) => Invariant($"Subject kind {StrictParameters.Clip(kind)} is not declared.");

    #endregion

    #region Freeze and plugins

    /// <summary>Adds every target kind as a subject kind, checks every action (its kind is declared, its command
    /// exists), and publishes
    /// the snapshot; the start calls it once, after the commands are frozen.</summary>
    /// <param name="commands">The frozen command registry: its target kinds and its commands.</param>
    /// <param name="problem">The first problem: a target kind that is declared as a subject kind already, an undeclared
    /// subject kind,
    /// or a command that does not exist.</param>
    /// <returns><see langword="true"/> when every declaration passed.</returns>
    internal bool TryFreeze(CommandRegistry commands, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(commands);
        lock (_Lock)
        {
            // Every target kind is a subject kind: a kind declared both ways would have two owners.
            Dictionary<string, SubjectKindEntry> kinds = new(_PendingKinds, StringComparer.Ordinal);
            foreach ((string kind, string owner, LocalText uiName) in commands.TargetKindEntries)
            {
                if (kinds.TryGetValue(kind, out SubjectKindEntry existing))
                {
                    problem = KindTaken(kind, owner, existing.Owner);
                    return false;
                }

                kinds.Add(kind, new SubjectKindEntry(kind, uiName, owner));
            }

            // Each action in registration order, so the first problem is the first one the application wrote.
            foreach (ActionEntry entry in _PendingActions)
            {
                problem = _ReferenceProblem(entry, kinds, name => commands.TryGet(name, out _));
                if (problem is not null)
                {
                    return false;
                }
            }

            _Frozen = true;
            Volatile.Write(ref _Commands, commands);
            Volatile.Write(ref _Published, new Snapshot(kinds.ToFrozenDictionary(StringComparer.Ordinal), [
                .. _PendingActions], 1));
        }

        problem = null;
        return true;
    }

    /// <summary>Checks what one plugin stages, without publishing: the plugin's commit calls it before it publishes
    /// anything.</summary>
    /// <param name="kinds">The plugin's subject kinds.</param>
    /// <param name="actions">The plugin's actions.</param>
    /// <param name="commandExists">Whether a command exists: published, or staged by the same plugin.</param>
    /// <returns>The first problem, or <see langword="null"/>.</returns>
    internal string? CheckLate(IReadOnlyList<SubjectKindEntry> kinds, IReadOnlyList<ActionEntry> actions, Func<string,
        bool> commandExists)
    {
        lock (_Lock)
        {
            return _LateProblem(kinds, actions, commandExists, out _);
        }
    }

    /// <summary>Adds the kinds and actions of one plugin after the start: the same checks as <see cref="CheckLate"/>,
    /// all or nothing.</summary>
    /// <param name="kinds">The plugin's subject kinds.</param>
    /// <param name="actions">The plugin's actions, appended after every published action.</param>
    /// <param name="commandExists">Whether a command exists.</param>
    /// <param name="problem">The first problem.</param>
    /// <returns><see langword="true"/> when everything was added.</returns>
    internal bool TryAddLate(IReadOnlyList<SubjectKindEntry> kinds, IReadOnlyList<ActionEntry> actions, Func<string,
        bool> commandExists,
        [NotNullWhen(false)] out string? problem)
    {
        lock (_Lock)
        {
            problem = _LateProblem(kinds, actions, commandExists, out Dictionary<string, SubjectKindEntry>? merged);
            if (problem is not null)
            {
                return false;
            }

            // The plugin's actions follow every published one, so the order stays the load order of the plugins.
            Snapshot published = _Published;
            FrozenDictionary<string, SubjectKindEntry> kindsNow = merged!.ToFrozenDictionary(StringComparer
                .Ordinal); // Non-null: no problem above.
            Volatile.Write(ref _Published, new Snapshot(kindsNow, [.. published.Actions, .. actions], published.Version
                + 1));
        }

        return true;
    }

    /// <summary>The first problem of a plugin's kinds and actions against the published snapshot; runs inside the
    /// lock.</summary>
    /// <param name="kinds">The plugin's kinds.</param>
    /// <param name="actions">The plugin's actions.</param>
    /// <param name="commandExists">Whether a command exists.</param>
    /// <param name="merged">The published kinds plus the plugin's, when there is no problem.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private string? _LateProblem(IReadOnlyList<SubjectKindEntry> kinds, IReadOnlyList<ActionEntry> actions, Func<string,
        bool> commandExists,
        out Dictionary<string, SubjectKindEntry>? merged)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(commandExists);
        merged = null;
        if (!_Frozen)
        {
            return "Plugins add actions after the start.";
        }

        // Kinds: none may exist already, in the snapshot or earlier in the plugin's own list.
        Snapshot published = _Published;
        Dictionary<string, SubjectKindEntry> all = new(published.Kinds, StringComparer.Ordinal);
        foreach (SubjectKindEntry kind in kinds)
        {
            if (all.TryGetValue(kind.Kind, out SubjectKindEntry existing))
            {
                return KindTaken(kind.Kind, kind.Owner, existing.Owner);
            }

            all.Add(kind.Kind, kind);
        }

        // Actions: a free id, then a declared kind and an existing command.
        Dictionary<string, string> owners = new(StringComparer.Ordinal);
        foreach (ActionEntry entry in published.Actions)
        {
            owners.Add(entry.Definition.Id, entry.Owner);
        }

        foreach (ActionEntry entry in actions)
        {
            if (!owners.TryAdd(entry.Definition.Id, entry.Owner))
            {
                return IdTaken(entry.Definition.Id, entry.Owner, owners[entry.Definition.Id]);
            }

            if (_ReferenceProblem(entry, all, commandExists) is { } problem)
            {
                return problem;
            }
        }

        merged = all;
        return null;
    }

    /// <summary>The problem of an action whose subject kind is not declared or whose command does not exist.</summary>
    /// <param name="entry">The action.</param>
    /// <param name="kinds">The declared kinds.</param>
    /// <param name="commandExists">Whether a command exists.</param>
    /// <returns>The sentence, or <see langword="null"/>.</returns>
    private static string? _ReferenceProblem(ActionEntry entry, Dictionary<string, SubjectKindEntry> kinds, Func<string,
        bool> commandExists)
    {
        ActionDefinition action = entry.Definition;
        if (action.SubjectKind is { } kind && !kinds.ContainsKey(kind))
        {
            return KindNotDeclared(kind);
        }

        return commandExists(action.CommandName)
            ? null
            : Invariant($"The action {action.Id} of {entry.Owner} names the command {action.CommandName}, which does not exist.");
    }

    /// <summary>Binds the plugin seam that runs plugin delegates and the hub that hears an undeclared kind; once, at
    /// the start.</summary>
    /// <param name="containment">The plugin seam.</param>
    /// <param name="messages">The hub.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">Attached twice.</exception>
    internal void Attach(PluginContainment containment, IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(containment);
        ArgumentNullException.ThrowIfNull(messages);
        if (Interlocked.CompareExchange(ref _Containment, containment, null) is not null)
        {
            throw new InvalidOperationException("The action registry is attached already.");
        }

        Volatile.Write(ref _Messages, messages);
    }

    #endregion

    #region Reads

    /// <summary>Counts the publishes; a read of the list takes it before the snapshot, so a later publish makes its
    /// cursor stale.</summary>
    internal long Version => Volatile.Read(ref _Published).Version;

    /// <summary>Whether a subject kind is declared: a base kind, a target kind, or a kind of the application or a
    /// plugin.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when declared; always <see langword="false"/> before the start.</returns>
    internal bool IsDeclared(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return Volatile.Read(ref _Published).Kinds.ContainsKey(kind);
    }

    /// <summary>The published actions of one subject kind, or every action, in their order: the base's and the
    /// application's in
    /// registration order, then each plugin's in load order.</summary>
    /// <param name="kind">The subject kind, or <see langword="null"/> for every action (those without a kind
    /// included).</param>
    /// <returns>A new list; empty for an undeclared kind and before the start.</returns>
    internal IReadOnlyList<ActionEntry> Read(string? kind)
    {
        IReadOnlyList<ActionEntry> actions = Volatile.Read(ref _Published).Actions;
        if (kind is null)
        {
            return actions;
        }

        List<ActionEntry> matching = [];
        foreach (ActionEntry entry in actions)
        {
            if (string.Equals(entry.Definition.SubjectKind, kind, StringComparison.Ordinal))
            {
                matching.Add(entry);
            }
        }

        return matching;
    }

    /// <summary>The published definition of an action.</summary>
    /// <param name="id">The action id.</param>
    /// <returns>The definition, or <see langword="null"/> for an id nobody defined (and before the start).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <remarks>Runs no plugin code. Cost: one pass over the published actions.</remarks>
    public ActionDefinition? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        foreach (ActionEntry entry in Volatile.Read(ref _Published).Actions)
        {
            if (string.Equals(entry.Definition.Id, id, StringComparison.Ordinal))
            {
                return entry.Definition;
            }
        }

        return null;
    }

    /// <summary>The actions of a subject's kind, each with the parameters of its command for the subject and its state
    /// now, in their
    /// order: the base's and the application's, then each plugin's in load order.</summary>
    /// <param name="subject">The subject an element stands for.</param>
    /// <returns>The actions; empty for a kind nobody declared, which writes one Warning per kind and run.</returns>
    /// <exception cref="ArgumentException">The subject's kind or value is null.</exception>
    /// <remarks>This read runs plugin code: each plugin action's parameters and check functions, guarded by the plugin
    /// containment on the
    /// caller's thread (an exception leaves that action out and is reported once; the call is not bounded in time). A
    /// function of
    /// the base or the application that throws is left out with one Error too. Thread-safe; cost: one call of each
    /// function per action of the kind, so a menu reads it when it opens, never per frame.</remarks>
    public IReadOnlyList<SubjectAction> ForSubject(Subject subject)
    {
        if (subject.Kind is null || subject.Value is null)
        {
            throw new ArgumentException("A subject needs a kind and a value.", nameof(subject));
        }

        // An undeclared kind: a typo in the element's code would hide every action silently, so the first one says so.
        Snapshot published = Volatile.Read(ref _Published);
        if (!published.Kinds.ContainsKey(subject.Kind))
        {
            if (_Warned.TryAdd(subject.Kind, 0))
            {
                Volatile.Read(ref _Messages)?.Emit(MessageType.Warning, _Source,
                    Invariant($"{KindNotDeclared(subject.Kind)} An element that names it shows no actions."));
            }

            return [];
        }

        List<SubjectAction> evaluated = [];
        foreach (ActionEntry entry in published.Actions)
        {
            if (string.Equals(entry.Definition.SubjectKind, subject.Kind, StringComparison.Ordinal) && _TryEvaluate(
                entry, subject) is { } action)
            {
                evaluated.Add(action);
            }
        }

        return evaluated;
    }

    /// <summary>One action evaluated for a menu entry or a tool that names it: its parameters, state, and target for
    /// the subject.</summary>
    /// <param name="id">The action id.</param>
    /// <param name="subject">The subject the entry or tool stands for, or null for an action without a subject
    /// kind.</param>
    /// <returns>The action, or <see langword="null"/> when the id is unknown, the subject's kind is not the action's,
    /// or a function of
    /// the action failed (reported once, as for <see cref="ForSubject"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <remarks>Runs the action's functions like <see cref="ForSubject"/> does (plugin code guarded). An action without
    /// a subject kind
    /// gets a subject with empty kind and value.</remarks>
    public SubjectAction? ForAction(string id, Subject? subject)
    {
        ArgumentNullException.ThrowIfNull(id);
        foreach (ActionEntry entry in Volatile.Read(ref _Published).Actions)
        {
            if (!string.Equals(entry.Definition.Id, id, StringComparison.Ordinal))
            {
                continue;
            }

            // The subject must be of the action's kind; an action without a kind takes no subject of its own.
            string? kind = entry.Definition.SubjectKind;
            if (kind is not null && (subject is not { } given || !string.Equals(given.Kind, kind, StringComparison
                .Ordinal) || given.Value is null))
            {
                return null;
            }

            return _TryEvaluate(entry, kind is null
                ? new Subject(string.Empty, string.Empty)
                : subject!.Value); // Non-null: checked above for an action with a kind.
        }

        return null;
    }

    /// <summary>The sentence of a menu entry or tool whose action reference cannot hold: an unknown id, or a subject of
    /// another kind.</summary>
    /// <param name="id">The action id.</param>
    /// <param name="subjectKind">The kind of the referrer's subject, or null for none.</param>
    /// <param name="referrer">Who names the action, for example
    /// <c>The app menu entry Sample/Reset counter 1</c>.</param>
    /// <returns>The sentence, or <see langword="null"/> when the reference holds.</returns>
    public string? ReferenceProblem(string id, string? subjectKind, string referrer)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(referrer);
        if (Find(id) is not { } action)
        {
            return Invariant($"{referrer} names the action {StrictParameters.Clip(id)}, which does not exist.");
        }

        return string.Equals(action.SubjectKind, subjectKind, StringComparison.Ordinal) || action.SubjectKind is null
            ? null
            : Invariant($"{referrer} names the action {id} of the subject kind {action.SubjectKind} with a subject of the kind {subjectKind ?? "none"}.");
    }

    /// <summary>Builds the parameters, reads the state, and finds the target of one action for one subject. A function
    /// that throws, or a
    /// check that answers a state without its invariant, leaves the action out with one Error per action and
    /// run.</summary>
    /// <param name="entry">The action.</param>
    /// <param name="subject">The subject.</param>
    /// <returns>The evaluated action, or <see langword="null"/> when it is left out (also while its plugin is
    /// disabled).</returns>
    /// <remarks>Security: a plugin's functions run through <see cref="PluginContainment.TryRead"/>, which reports its
    /// own fault once per
    /// contributor. Threat: a throwing parameters or check function would break the menu of every window. Rejected:
    /// calling the plugin's
    /// functions raw. Residual risk: the call is not bounded in time (a menu cannot await it). The functions of the
    /// base and the
    /// application are caught too, so one broken check never takes a menu down.</remarks>
    private SubjectAction? _TryEvaluate(ActionEntry entry, Subject subject)
    {
        ActionDefinition action = entry.Definition;
        string? parameters;
        ActionState state = new();
        if (entry.PluginName is not { } plugin)
        {
            try
            {
                parameters = action.Parameters(subject);
                if (action.Check is { } trusted)
                {
                    state = trusted(subject);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Catch everything but out-of-memory: application code at the boundary of a menu.
                _FailOnce(entry, Invariant($"The action {action.Id} of {entry.Owner} failed: {SafeExceptionText.Message(exception)}"),
                    exception);
                return null;
            }
        }
        else
        {
            if (Volatile.Read(ref _Containment) is not { } containment
                || !containment.TryRead(plugin, Invariant($"action {action.Id}"), () => action.Parameters(subject),
                    out parameters))
            {
                return null;
            }

            if (action.Check is { } check)
            {
                if (!containment.TryRead(plugin, Invariant($"action {action.Id} check"), () => check(subject),
                    out ActionState checkedState))
                {
                    return null;
                }

                state = checkedState;
            }
        }

        // default(ActionState) is the one disabled state without a reason; a person could not learn why the action does
        // nothing.
        if (parameters is null || !state.IsValid)
        {
            _FailOnce(entry, Invariant($"The action {action.Id} of {entry.Owner} answered no parameters or a disabled state without a reason."), null);
            return null;
        }

        // A plugin's owner text is its UI name, which names its submenu. The subject is the call's target when the
        // command declares the
        // subject's kind as its target kind, so the command runs on that instance's queue and the command log names it.
        string? pluginUiName = entry.PluginName is null
            ? null
            : entry.Owner;
        string? target = Volatile.Read(ref _Commands) is { } commands && commands.TryGet(action.CommandName,
            out RegisteredCommand? command)
            && subject.Kind.Length > 0 && string.Equals(command.Definition.TargetKind, subject.Kind, StringComparison
                .Ordinal)
            ? subject.ToString()
            : null;
        return new SubjectAction(action, entry.Owner, pluginUiName, state, parameters, target);
    }

    /// <summary>Writes the one Error of an action left out for a broken function; later failures of the same action
    /// stay silent.</summary>
    /// <param name="entry">The action.</param>
    /// <param name="text">The sentence.</param>
    /// <param name="exception">The exception, or null.</param>
    private void _FailOnce(ActionEntry entry, string text, Exception? exception)
    {
        if (_Failed.TryAdd(entry.Definition.Id, 0))
        {
            Volatile.Read(ref _Messages)?.Emit(MessageType.Error, _Source, text, exception);
        }
    }

    #endregion
}
