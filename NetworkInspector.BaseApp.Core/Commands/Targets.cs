// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>One instance of a target kind, for example <c>counter:1</c>: the commands of one instance run one at a
/// time.</summary>
/// <param name="Kind">The target kind: <c>[a-z][a-z0-9]*</c>, at most 64 characters.</param>
/// <param name="Instance">The instance: 1 to 128 letters, digits, dots, dashes, or underscores.</param>
/// <remarks>
/// Sync: <c>JobManager._IsInstanceForm</c> of NetworkInspector.Jobs checks the same form of <c>JobRequest.Instance</c>
/// (the jobs library may not reference the base, so it holds its own copy of these character rules and
/// lengths).</remarks>
public readonly record struct TargetInstanceId(string Kind, string Instance)
{
    /// <summary>Longest instance text.</summary>
    private const int _MaxInstanceLength = 128;

    /// <summary>The text form <c>kind:instance</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Kind + ":" + Instance;

    /// <summary>Parses the text form <c>kind:instance</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="id">The id when the method returns <see langword="true"/>.</param>
    /// <param name="problem">Why the text is refused: <c>Target '{text}' is not of the form kind:instance.</c> with the
    /// text clipped
    /// to 64 characters.</param>
    /// <returns><see langword="true"/> for a valid text.</returns>
    public static bool TryParse(string text, out TargetInstanceId id, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        id = default;
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        bool valid = colon > 0 && colon == text.LastIndexOf(':') && CommandDefinition.IsValidKind(text.AsSpan(0, colon))
            && _IsValidInstance(text.AsSpan(colon + 1));
        if (!valid)
        {
            problem = Invariant($"Target '{StrictParameters.Clip(text)}' is not of the form kind:instance.");
            return false;
        }

        id = new TargetInstanceId(text[..colon], text[(colon + 1)..]);
        problem = null;
        return true;
    }

    /// <summary>Whether <paramref name="instance"/> is 1 to 128 letters, digits, dots, dashes, or
    /// underscores.</summary>
    /// <param name="instance">The instance text.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    private static bool _IsValidInstance(ReadOnlySpan<char> instance)
    {
        if (instance.Length is 0 or > _MaxInstanceLength)
        {
            return false;
        }

        foreach (char c in instance)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not '.' and not '-' and not '_')
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// The target instances that exist now, each with its face (display name and palette color), and the UI names and reset
/// commands of
/// the target kinds.
/// Thread-safe: reads (<see cref="Exists"/>, <see cref="TryGetFace"/>, <see cref="Snapshot"/>) are lock-free reads of a
/// concurrent
/// dictionary; every write of one kind (add, remove, rename, color) takes the lock of that kind for its compare and
/// swap only.
/// </summary>
/// <remarks>
/// Thread safety: the face of an instance is an immutable record, replaced as a whole, so a reader sees the old face or
/// the new one,
/// never a mix. A display name is unique within its kind (ordinal, ignoring case); the uniqueness check and the store
/// must be one
/// step, or two racing renames to one name would both pass, so each kind has one <see cref="Lock"/> that guards its
/// name index and
/// the writes of its instances. The section compares, swaps, and returns: no I/O, no allocation beyond a dictionary
/// node, no
/// callback; the events run after it, outside the lock. Rejected: one lock for the whole registry (kinds would wait on
/// each other
/// for no reason) and a compare-exchange loop on the face alone (it cannot make the name index and the face change
/// together).
/// Perf: an add or remove costs O(1) and allocates at most one node per dictionary.
/// </remarks>
/// <seealso cref="TargetInstanceId"/>
/// <seealso cref="InstanceFace"/>
/// <seealso cref="InstanceName"/>
public sealed class TargetRegistry
{
    #region Kinds and state

    /// <summary>What the registry keeps per target kind. Thread safety: <see cref="Gate"/> guards <see cref="Names"/>
    /// and every
    /// write of an instance of the kind.</summary>
    /// <param name="UiName">The UI name of the kind, for example <c>Counter</c>.</param>
    /// <param name="Reset">The name of the command that resets one instance of the kind, or null for a kind without a
    /// reset.</param>
    private sealed record KindState(LocalText UiName, string? Reset)
    {
        /// <summary>Guards <see cref="Names"/> and the writes of the kind's instances.</summary>
        internal Lock Gate { get; } = new();

        /// <summary>The display names of the kind's instances, ordinal ignoring case, with the instance that holds
        /// each.</summary>
        internal Dictionary<string, TargetInstanceId> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The registered target kinds.</summary>
    private readonly FrozenDictionary<string, KindState> _Kinds;

    /// <summary>The instances that exist now with their faces.</summary>
    private readonly ConcurrentDictionary<TargetInstanceId, InstanceFace> _Instances = new();

    /// <summary>Where a failing handler of <see cref="Changed"/> is reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Counts the writes (add, remove, rename, color); read with <see cref="Interlocked"/>, written under a
    /// kind lock with
    /// <see cref="Interlocked.Increment(ref long)"/>, because the writes of two kinds run under two locks.</summary>
    private long _Version;

    /// <summary>The count of writes so far: a read of the list that sees the same version before and after saw no
    /// change, so a
    /// list cursor of an older version is refused (<see cref="ReadPaging"/>).</summary>
    internal long Version => Interlocked.Read(ref _Version);

    /// <summary>Creates a registry for the frozen kinds.</summary>
    /// <param name="kinds">The target kinds of the command registry with their UI names.</param>
    /// <param name="resets">The reset command per kind that declares one
    /// (<see cref="CommandRegistry.TargetKindResets"/>, checked at
    /// the freeze); a kind missing here has no reset, and an entry for a kind missing in <paramref name="kinds"/> is
    /// ignored.</param>
    /// <param name="messages">Where a failing handler of <see cref="Changed"/> or <see cref="ResetDone"/> is
    /// reported.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal TargetRegistry(IReadOnlyDictionary<string, LocalText> kinds, IReadOnlyDictionary<string, string> resets,
        IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(resets);
        ArgumentNullException.ThrowIfNull(messages);
        _Kinds = kinds.ToFrozenDictionary(static pair => pair.Key, pair => new KindState(pair.Value, resets
            .GetValueOrDefault(pair.Key)),
            StringComparer.Ordinal);
        _Messages = messages;
    }

    /// <summary>Raised on the adding thread after the instance was added.</summary>
    internal event Action<TargetInstanceId>? Added;

    /// <summary>Raised on the removing thread after the instance was removed; the queues of the instance answer their
    /// commands.</summary>
    internal event Action<TargetInstanceId>? Removed;

    /// <summary>Raised on the changing thread after the display name or the color of an instance changed (not on add or
    /// remove),
    /// outside every lock; a throwing handler is reported as one Error message and does not stop the others.</summary>
    /// <remarks>A page that shows a face subscribes, reads <see cref="TryGetFace"/> in the handler, and re-renders on
    /// its own
    /// dispatcher; the event carries the instance only, never the face, so a handler always reads the newest
    /// one.</remarks>
    public event EventHandler<TargetInstanceId>? Changed;

    /// <summary>Whether a target kind is registered.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when registered.</returns>
    internal bool HasKind(string kind) => _Kinds.ContainsKey(kind);

    /// <summary>The UI name of a registered target kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="uiName">The UI name when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for a kind nobody registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="kind"/> is null.</exception>
    /// <remarks>A view resolves the name in its window language (<see cref="LocalText.Resolve"/>); the instance badge
    /// names the
    /// kind in its tooltip.</remarks>
    public bool TryGetKindName(string kind, [NotNullWhen(true)] out LocalText? uiName)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (_Kinds.TryGetValue(kind, out KindState? state))
        {
            uiName = state.UiName;
            return true;
        }

        uiName = null;
        return false;
    }

    #endregion

    #region Kind resets

    /// <summary>Raised on the thread of the command after the reset command of a kind answered ok for one instance (not
    /// for a dry
    /// run), outside every lock; a throwing handler is reported as one Error message and does not change the command's
    /// answer.</summary>
    /// <remarks>The settings service activates the values of the instance's scope that wait for a reset
    /// (<see cref="SettingsService.ActivateReset"/>). The pipeline raises it on the instance's queue before the next
    /// command of that
    /// queue runs, so a command after the reset sees the activated state.</remarks>
    internal event EventHandler<TargetInstanceId>? ResetDone;

    /// <summary>The command that resets one instance of a kind, as the kind declared it with
    /// <see cref="CommandRegistry.AddTargetKind"/>.</summary>
    /// <param name="kind">The target kind, for example <c>counter</c>.</param>
    /// <param name="command">The command name when the method returns <see langword="true"/>; the start checked that it
    /// exists and is
    /// targeted at <paramref name="kind"/>. Run it with the instance as its target.</param>
    /// <returns><see langword="false"/> for a kind without a reset and for a kind nobody registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="kind"/> is null.</exception>
    /// <remarks>A notice that names a value waiting for a reset offers this command as its action only when the kind
    /// declares one.
    /// Cost: one frozen-dictionary lookup, no allocation.</remarks>
    public bool TryGetReset(string kind, [NotNullWhen(true)] out string? command)
    {
        ArgumentNullException.ThrowIfNull(kind);
        command = _Kinds.TryGetValue(kind, out KindState? state)
            ? state.Reset
            : null;
        return command is not null;
    }

    /// <summary>Raises <see cref="ResetDone"/> for an instance whose reset command answered ok; the pipeline calls
    /// it.</summary>
    /// <param name="id">The instance that was reset.</param>
    internal void RaiseReset(TargetInstanceId id) => SafeEvents.Raise(ResetDone, this, id, _Messages, "targets", "TargetRegistry.ResetDone");

    #endregion

    #region Add and remove

    /// <summary>Adds an instance without a face: its display name is derived from its instance text, and it has no
    /// color.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="problem"><c>The target kind {kind} is not registered.</c> or <c>Target {id} exists already.</c>;
    /// for an id that
    /// breaks the id rule of <see cref="TargetInstanceId"/> (built without <see cref="TargetInstanceId.TryParse"/>),
    /// the sentence of
    /// <see cref="InstanceName.TryCheck"/> its derived name breaks.</param>
    /// <returns><see langword="true"/> when it was added.</returns>
    /// <remarks>The default name never refuses an id the id rule allows: it is the instance text clipped to
    /// <see cref="InstanceName.MaxLength"/> characters; when another instance of the kind holds that name (ignoring
    /// case), the first
    /// free of <c>{text} (2)</c>, <c>{text} (3)</c>, … with the text clipped so the whole stays at 64 characters.
    /// Instance texts hold
    /// only letters, digits, dots, dashes, and underscores, so the result passes the name rule. The choice and the
    /// store are one step
    /// under the kind's lock, so two racing adds never derive the same name.</remarks>
    public bool TryAdd(TargetInstanceId id, [NotNullWhen(false)] out string? problem) => _TryAdd(id, null, out problem);

    /// <summary>Adds an instance with its face.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="face">The display name and the color.</param>
    /// <param name="problem">
    /// When the method returns <see langword="false"/>, the first broken rule: <c>The target kind {kind} is not
    /// registered.</c>, a sentence of <see cref="InstanceName.TryCheck"/>, the color sentence of
    /// <see cref="TrySetColor"/>,
    /// <c>Target {id} exists already.</c>, or
    /// <c>An instance name must be unique within its kind; {other} has the name {name}.</c></param>
    /// <returns><see langword="true"/> when it was added; <see cref="Added"/> was raised then.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is null.</exception>
    /// <example>
    /// <code>
    /// targets.TryAdd(new TargetInstanceId("counter", "1"), new InstanceFace("Front door", 4), out _);
    /// </code>
    /// </example>
    public bool TryAdd(TargetInstanceId id, InstanceFace face, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(face);
        return _TryAdd(id, face, out problem);
    }

    /// <summary>Adds an instance with a given face, or with the default face when <paramref name="face"/> is
    /// null.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="face">The face, or null for the default face of
    /// <see cref="TryAdd(TargetInstanceId, out string?)"/>.</param>
    /// <param name="problem">The first broken rule.</param>
    /// <returns><see langword="true"/> when it was added; <see cref="Added"/> was raised then.</returns>
    private bool _TryAdd(TargetInstanceId id, InstanceFace? face, [NotNullWhen(false)] out string? problem)
    {
        if (!_TryKind(id, out KindState? state, out problem) || (face is not null && !_TryCheckFace(face, out problem)))
        {
            return false;
        }

        // Invariant: the name index and the instances change together under the kind's lock.
        lock (state.Gate)
        {
            if (_Instances.ContainsKey(id))
            {
                problem = Invariant($"Target {id} exists already.");
                return false;
            }

            // A given name must be free; a default name is chosen free here, then checked against the rule (only an id
            // built
            // around the id rule can break it).
            InstanceFace stored = face ?? new InstanceFace(_FreeDefaultName(state, id.Instance ?? string.Empty), null);
            if (face is null && !InstanceName.TryCheck(stored.Name, out problem))
            {
                return false;
            }

            if (_NameTaken(state, stored.Name, id, out problem))
            {
                return false;
            }

            _Instances[id] = stored;
            state.Names[stored.Name] = id;
            _ = Interlocked.Increment(ref _Version);
        }

        Added?.Invoke(id);
        problem = null;
        return true;
    }

    /// <summary>The default name of an instance text that no instance of the kind holds; call under the kind's
    /// lock.</summary>
    /// <param name="state">The kind.</param>
    /// <param name="text">The instance text.</param>
    /// <returns>The text clipped to 64 characters, or the first free <c>{clipped text} ({n})</c> from n = 2.</returns>
    /// <remarks>The loop ends: each taken candidate is a distinct name held by a distinct instance, so at most one more
    /// than the
    /// kind's instances are tried. The suffix grows with n and the text shrinks to keep the whole at 64
    /// characters.</remarks>
    private static string _FreeDefaultName(KindState state, string text)
    {
        string name = _Clip(text, InstanceName.MaxLength);
        for (int number = 2; state.Names.ContainsKey(name); number = checked(number + 1))
        {
            string suffix = Invariant($" ({number})");
            name = _Clip(text, InstanceName.MaxLength - suffix.Length) + suffix;
        }

        return name;
    }

    /// <summary>The first <paramref name="length"/> characters of a text, or the whole text when it is
    /// shorter.</summary>
    /// <param name="text">The text.</param>
    /// <param name="length">The most characters, at least 0.</param>
    /// <returns>The clipped text.</returns>
    private static string _Clip(string text, int length) => text.Length <= length
        ? text
        : text[..length];

    /// <summary>Removes an instance with its face; queued commands of the instance answer NotFound; its name is free
    /// again.</summary>
    /// <param name="id">The instance.</param>
    /// <returns><see langword="false"/> when it did not exist.</returns>
    public bool Remove(TargetInstanceId id)
    {
        if (id.Kind is null || !_Kinds.TryGetValue(id.Kind, out KindState? state))
        {
            return false;
        }

        lock (state.Gate)
        {
            if (!_Instances.TryRemove(id, out InstanceFace? face))
            {
                return false;
            }

            _ = state.Names.Remove(face.Name);
            _ = Interlocked.Increment(ref _Version);
        }

        Removed?.Invoke(id);
        return true;
    }

    /// <summary>Whether an instance exists now.</summary>
    /// <param name="id">The instance.</param>
    /// <returns><see langword="true"/> when it exists.</returns>
    public bool Exists(TargetInstanceId id) => _Instances.ContainsKey(id);

    #endregion

    #region Faces

    /// <summary>Gives an instance a new display name, unique within its kind.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="name">The new name under the rule of <see cref="InstanceName.TryCheck"/>; the instance's own name
    /// in another case
    /// is allowed.</param>
    /// <param name="problem">When the method returns <see langword="false"/>, the first broken rule: a sentence of
    /// <see cref="InstanceName.TryCheck"/>, <c>There is no instance {id}.</c>, or <c>An instance name must be unique
    /// within its kind;
    /// {other} has the name {name}.</c>. Nothing changed then.</param>
    /// <returns><see langword="true"/> when the instance carries the name now; <see cref="Changed"/> was raised when it
    /// differed.</returns>
    public bool TrySetName(TargetInstanceId id, string name, [NotNullWhen(false)] out string? problem)
    {
        if (!InstanceName.TryCheck(name, out problem))
        {
            return false;
        }

        return _TryChange(id, face => face with { Name = name }, out problem);
    }

    /// <summary>Gives an instance a palette color, or none.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="color">1 to <see cref="DataPalette.Count"/>, or null for none.</param>
    /// <param name="problem">
    /// When the method returns <see langword="false"/>: <c>The color {color} is not in the palette; use 1 to 10, or
    /// null for none.</c> or <c>There is no instance {id}.</c>. Nothing changed then.</param>
    /// <returns><see langword="true"/> when the instance carries the color now; <see cref="Changed"/> was raised when
    /// it differed.</returns>
    /// <remarks>Security: the color is a bounded number; a page builds its class or custom property from the checked
    /// number only, so
    /// no caller text reaches the page's CSS.</remarks>
    public bool TrySetColor(TargetInstanceId id, int? color, [NotNullWhen(false)] out string? problem)
    {
        if (ColorProblem(color) is { } refused)
        {
            problem = refused;
            return false;
        }

        return _TryChange(id, face => face with { Color = color }, out problem);
    }

    /// <summary>The face of an instance now.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="face">The face when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the instance does not exist.</returns>
    public bool TryGetFace(TargetInstanceId id, [NotNullWhen(true)] out InstanceFace? face) => _Instances.TryGetValue(
        id, out face);

    /// <summary>The instances that exist now with their faces, ordered by kind, then instance text (ordinal).</summary>
    /// <param name="kind">Only this kind, or null for every kind.</param>
    /// <returns>A copy; empty for an unknown kind.</returns>
    /// <remarks>Cost: O(n log n) and one array per call: a read of a command or a page, never a hot path. Instances
    /// added or removed
    /// while the copy is taken may or may not be in it.</remarks>
    public IReadOnlyList<KeyValuePair<TargetInstanceId, InstanceFace>> Snapshot(string? kind = null)
    {
        List<KeyValuePair<TargetInstanceId, InstanceFace>> rows = [];
        foreach (KeyValuePair<TargetInstanceId, InstanceFace> row in _Instances)
        {
            if (kind is null || string.Equals(row.Key.Kind, kind, StringComparison.Ordinal))
            {
                rows.Add(row);
            }
        }

        rows.Sort(static (left, right) =>
        {
            int byKind = string.CompareOrdinal(left.Key.Kind, right.Key.Kind);
            return byKind != 0
                ? byKind
                : string.CompareOrdinal(left.Key.Instance, right.Key.Instance);
        });
        return rows;
    }

    /// <summary>The refusal of a color outside the palette.</summary>
    /// <param name="color">The color; null means none.</param>
    /// <returns><c>The color {color} is not in the palette; use 1 to 10, or null for none.</c>, or null for 1 to
    /// <see cref="DataPalette.Count"/> and null.</returns>
    internal static string? ColorProblem(int? color) => DataPalette.IsColor(color)
        ? null
        : Invariant($"The color {color} is not in the palette; use 1 to {DataPalette.Count}, or null for none.");

    /// <summary>Replaces the face of an instance under the kind's lock, then raises <see cref="Changed"/> when it
    /// differs.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="change">Builds the new face from the current one (the name already passed its rule).</param>
    /// <param name="problem"><c>There is no instance {id}.</c> or the uniqueness sentence.</param>
    /// <returns><see langword="true"/> when the instance carries the new face.</returns>
    private bool _TryChange(TargetInstanceId id, Func<InstanceFace, InstanceFace> change, [NotNullWhen(
        false)] out string? problem)
    {
        if (id.Kind is null || !_Kinds.TryGetValue(id.Kind, out KindState? state))
        {
            problem = Invariant($"There is no instance {id}.");
            return false;
        }

        InstanceFace current;
        InstanceFace next;
        lock (state.Gate)
        {
            if (!_Instances.TryGetValue(id, out InstanceFace? found))
            {
                problem = Invariant($"There is no instance {id}.");
                return false;
            }

            current = found;
            next = change(current);
            if (_NameTaken(state, next.Name, id, out problem))
            {
                return false;
            }

            // Swap: the old name leaves the index before the new one enters, so a change of case alone keeps one entry.
            _ = state.Names.Remove(current.Name);
            state.Names[next.Name] = id;
            _Instances[id] = next;
            _ = Interlocked.Increment(ref _Version);
        }

        if (next != current)
        {
            SafeEvents.Raise(Changed, this, id, _Messages, "targets", "TargetRegistry.Changed");
        }

        problem = null;
        return true;
    }

    #endregion

    #region Checks

    /// <summary>The state of the instance's kind.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="state">The state when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>The target kind {kind} is not registered.</c></param>
    /// <returns><see langword="false"/> for a kind nobody registered.</returns>
    private bool _TryKind(TargetInstanceId id, [NotNullWhen(true)] out KindState? state, [NotNullWhen(
        false)] out string? problem)
    {
        if (id.Kind is null || !_Kinds.TryGetValue(id.Kind, out state))
        {
            state = null;
            problem = Invariant($"The target kind {id.Kind} is not registered.");
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>The name rule and the color rule of a face.</summary>
    /// <param name="face">The face.</param>
    /// <param name="problem">The sentence of the first broken rule.</param>
    /// <returns><see langword="true"/> when both hold.</returns>
    private static bool _TryCheckFace(InstanceFace face, [NotNullWhen(false)] out string? problem)
    {
        if (!InstanceName.TryCheck(face.Name, out problem))
        {
            return false;
        }

        problem = ColorProblem(face.Color);
        return problem is null;
    }

    /// <summary>Whether another instance of the kind holds the name; call under the kind's lock.</summary>
    /// <param name="state">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="self">The instance that may hold the name already.</param>
    /// <param name="problem">The uniqueness sentence when the method returns <see langword="true"/>; it names the
    /// holder and its name
    /// as stored (the case may differ from <paramref name="name"/>).</param>
    /// <returns><see langword="true"/> when the name is taken by another instance.</returns>
    private bool _NameTaken(KindState state, string name, TargetInstanceId self, [NotNullWhen(
        true)] out string? problem)
    {
        if (state.Names.TryGetValue(name, out TargetInstanceId holder) && holder != self)
        {
            // Invariant: under the kind's lock every indexed name has its instance, so the holder's face exists.
            string held = _Instances.TryGetValue(holder, out InstanceFace? face)
                ? face.Name
                : name;
            problem = Invariant($"An instance name must be unique within its kind; {holder} has the name {held}.");
            return true;
        }

        problem = null;
        return false;
    }

    #endregion
}
