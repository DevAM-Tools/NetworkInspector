// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Abstractions;

/// <summary>
/// Staging of one plugin's contributions for one kind: all or nothing. The loader calls <see cref="Commit"/> on every
/// builder of a plugin only when every configure call of that plugin succeeded, else <see cref="Discard"/> on all of
/// them.
/// Called by the loader only, on one thread at a time. The plugin receives the same object in <c>Configure</c>, so the
/// type cannot hide these members from it; an implementation therefore refuses both calls while a configure call of its
/// plugin runs (<c>ContributionRecorder.IsConfiguring</c>, set by the loader around every configure call): a plugin
/// that
/// commits early would publish before its other kinds were configured and before the loader decided.
/// </summary>
public interface IPluginBuilderStage
{
    /// <summary>
    /// Publishes what was staged. Must be atomic per builder: it either publishes everything or throws and publishes
    /// nothing. Seals the builder.
    /// </summary>
    /// <exception cref="InvalidOperationException">A configure call of the plugin is running, or the builder is already
    /// sealed (committed or discarded); nothing was published.</exception>
    void Commit();

    /// <summary>
    /// Drops what was staged and seals the builder. After a successful <see cref="Commit"/> it withdraws what the
    /// commit
    /// published (another kind of the same plugin failed its commit). Idempotent. The loader's calls never throw.
    /// </summary>
    /// <exception cref="InvalidOperationException">A configure call of the plugin is running (a plugin may not discard
    /// its own builder); nothing changed.</exception>
    void Discard();
}
