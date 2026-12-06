// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// Collects the named contributions of one plugin in record order, and the commit actions of its builders. The loader
/// commits the plugin's builders after every configure call of every kind returned, then this recorder; a plugin that
/// fails
/// anywhere publishes nothing. One recorder serves all kinds of one plugin.
/// <para>
/// Thread safety: single-threaded by contract, except that a discard may race a late <see cref="Record"/> of an
/// abandoned
/// configure call; that race only loses entries of a failed plugin.
/// </para>
/// </summary>
public sealed class ContributionRecorder
{
    #region Configuration and state

    /// <summary>Accepting entries and actions.</summary>
    private const int _Open = 0;

    /// <summary>Every commit action ran; the plugin's contributions are published.</summary>
    private const int _Committed = 1;

    /// <summary>The plugin failed; final, entries are dropped.</summary>
    private const int _Discarded = 2;

    /// <summary>The entries in record order. Never cleared: an abandoned configure call may still be inside
    /// <see cref="Record"/>
    /// on a pool thread, and a list mutated by two threads can corrupt; the list of a discarded recorder is
    /// garbage.</summary>
    private readonly List<ContributionEntry> _Entries = [];

    /// <summary>Kept in registration order: the order in which builders registered their commits is the order they
    /// run.</summary>
    private readonly List<Action> _CommitActions = [];

    /// <summary>
    /// <see cref="_Open"/>, <see cref="_Committed"/>, or <see cref="_Discarded"/>; read and written with
    /// <see cref="Volatile"/>:
    /// a configure call abandoned at <c>plugins.callTimeout</c> may still call <see cref="Record"/> on a pool thread
    /// while the
    /// loading thread discards. Discarded is final: a failed plugin must never become visible again.
    /// </summary>
    private int _State;

    /// <summary>
    /// 0 or 1, read and written with <see cref="Volatile"/>: a configure call abandoned at its time limit runs on a
    /// pool
    /// thread, the loading thread reads the flag.
    /// </summary>
    private int _Configuring;

    #endregion

    #region Lifecycle

    /// <summary>Creates a recorder for one plugin.</summary>
    /// <param name="pluginName">Name of the plugin the contributions belong to.</param>
    /// <exception cref="ArgumentException"><paramref name="pluginName"/> is <see langword="null"/>, empty, or white
    /// space.</exception>
    public ContributionRecorder(string pluginName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginName);
        PluginName = pluginName;
    }

    #endregion

    #region Recording

    /// <summary>Plugin the contributions belong to.</summary>
    public string PluginName { get; }

    /// <summary>
    /// True while the loader runs a configure call of this plugin. A builder refuses
    /// <see cref="IPluginBuilderStage.Commit"/>
    /// and <see cref="IPluginBuilderStage.Discard"/> then: the plugin holds the same builder object and must not
    /// publish or drop
    /// its own contributions before the loader decided.
    /// </summary>
    /// <remarks>
    /// Sync: the loader sets it around every configure call (<c>BeginConfigure</c>, <c>EndConfigure</c>); every
    /// builder of a kind reads it in its <c>Commit</c> and <c>Discard</c>.</remarks>
    public bool IsConfiguring => Volatile.Read(ref _Configuring) != 0;

    /// <summary>
    /// Records one named contribution. Accepted while the recorder is open and after the commit (late deferred
    /// callbacks
    /// still name what they register); ignored after a discard, because a failed plugin contributes nothing.
    /// </summary>
    /// <param name="kind">Kind of the contribution; its name is not blank.</param>
    /// <param name="name">Name of the contribution; not empty.</param>
    /// <param name="description">Short description; may be empty, never <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="kind"/> has a blank name, or <paramref name="name"/> is
    /// <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="description"/> is <see langword="null"/>.</exception>
    public void Record(ContributionKind kind, string name, string description)
    {
        if (string.IsNullOrWhiteSpace(kind.Name))
        {
            throw new ArgumentException("The contribution kind has no name.", nameof(kind));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(description);

        // A discarded recorder drops silently instead of throwing: the late callers are deferred callbacks that fire
        // inside
        // another plugin's commit, or an abandoned configure call, and neither must make anything else fail.
        if (Volatile.Read(ref _State) == _Discarded)
        {
            return;
        }

        _Entries.Add(new ContributionEntry(kind, name, description));
    }

    /// <summary>
    /// Registers work that runs when the loader commits the plugin, after its builders committed, in registration
    /// order. A
    /// throwing action fails the plugin.
    /// </summary>
    /// <param name="commit">The work to run at commit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="commit"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The recorder is already committed or discarded.</exception>
    public void OnCommit(Action commit)
    {
        ArgumentNullException.ThrowIfNull(commit);

        // Unlike Record, a late action is refused loudly: it could never run, so accepting it would hide a lost
        // contribution.
        if (Volatile.Read(ref _State) != _Open)
        {
            throw new InvalidOperationException("Commit actions can only be added while the plugin is configured.");
        }

        _CommitActions.Add(commit);
    }

    #endregion

    #region Configure, commit, and discard

    /// <summary>Marks the start of a configure call of the plugin; the loader pairs it with <see cref="EndConfigure"/>
    /// in a <c>finally</c>.</summary>
    internal void BeginConfigure() => Volatile.Write(ref _Configuring, 1);

    /// <summary>Marks the end of a configure call of the plugin.</summary>
    internal void EndConfigure() => Volatile.Write(ref _Configuring, 0);

    /// <summary>
    /// Runs the commit actions in order. A throwing action leaves the state open so that the loader can discard; a
    /// second
    /// commit after success throws. Actions that already ran before the throwing one are not undone here: an action
    /// that
    /// publishes must leave nothing behind when it throws itself.
    /// </summary>
    /// <exception cref="InvalidOperationException">The recorder was already committed or discarded.</exception>
    internal void Commit()
    {
        if (Volatile.Read(ref _State) != _Open)
        {
            throw new InvalidOperationException("The recorder was already committed or discarded.");
        }

        // The state changes only after the last action returned, so an exception reaches the loader (which discards the
        // plugin) and never leaves a half-committed recorder marked as committed.
        foreach (Action commit in _CommitActions)
        {
            commit();
        }

        Volatile.Write(ref _State, _Committed);
    }

    /// <summary>Marks the recorder discarded; later <see cref="Record"/> calls are ignored and the snapshot is empty.
    /// Idempotent.</summary>
    internal void Discard() => Volatile.Write(ref _State, _Discarded);

    /// <summary>A copy of the entries in record order; empty after a discard.</summary>
    /// <returns>The entries.</returns>
    internal IReadOnlyList<ContributionEntry> Snapshot()
    {
        // A copy instead of the live list: the plugin record that receives it is immutable and may be read from other
        // threads,
        // while this recorder stays writable after the commit (late deferred callbacks may still record).
        return Volatile.Read(ref _State) == _Discarded
            ? []
            : [.. _Entries];
    }

    #endregion
}
