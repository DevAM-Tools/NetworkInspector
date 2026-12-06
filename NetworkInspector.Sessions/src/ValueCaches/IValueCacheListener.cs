// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions.ValueCaches;

/// <summary>
/// Receives notifications and pulls value-cache columns from the session.
/// All methods are called on the subscription's dedicated background thread.
///
/// <para>
/// <b>Pull-based model:</b>
/// Instead of receiving pushed row copies, the listener is notified via
/// <see cref="NotifyFlags"/> and reads columns from <see cref="ReadOnlyValueCache"/>
/// at its own pace. Natural coalescing: if multiple packets arrive before the
/// listener polls, they are all consumed in one <see cref="OnNewRows"/> batch.
/// </para>
///
/// <para>
/// <b>Threading:</b>
/// All methods are called on the dedicated value-cache slot thread,
/// the same threading contract as <see cref="ISessionListener"/>. The one exception is
/// <see cref="OnUnsubscribed"/> when the slot's thread could not be started: it is then called once on the thread
/// that tried to start it. <see cref="UiName"/> is read on the thread that registers the listener.
/// Do not block for extended periods — it stalls notification processing.
/// A callback that throws fails only this subscription (its job ends Failed); the session and other listeners go on.
/// </para>
///
/// <para>
/// <b>Implementing:</b>
/// Only <see cref="UiName"/> and <see cref="OnNewRows"/> are required.
/// All other methods have default no-op implementations.
/// Core <c>ValueCache</c> has no public growth callback; this interface is the Session push.
/// </para>
/// </summary>
public interface IValueCacheListener
{
    #region API

    /// <summary>User-visible name for monitoring and diagnostics.</summary>
    string UiName
    {
        get;
    }

    // ── High-frequency (row delivery) ────────────────────────────────────────

    /// <summary>
    /// New packets have been processed for this subscription's packet-id window.
    /// <paramref name="fromIndex"/> (inclusive) to <paramref name="toIndexExclusive"/>
    /// (exclusive) are packet ids, the same coalescing window as
    /// <see cref="ISessionListener.OnNewPackets"/>. They are not series row indexes:
    /// a packet without the configured field adds no rows. A frame that cannot be re-read or re-parsed
    /// fails the slot rather than skipping the id. A read refused because queries are disabled
    /// (restart or shutdown in progress) only pauses the fill: the window ends at the refused id,
    /// and a restart then delivers the full re-parsed range from 0. Index columns with
    /// <see cref="ValueCacheSeries.Count"/>, not with these packet ids.
    /// Pull columns from <paramref name="cache"/> or packets from <paramref name="session"/>.
    /// </summary>
    /// <param name="session">Read-only session view.</param>
    /// <param name="cache">
    /// Current read-only view of this subscription's cache.
    /// Keep the compile-time struct; do not box onto <see cref="IReadOnlyValueCache"/>.
    /// </param>
    /// <param name="fromIndex">First new packet id (inclusive).</param>
    /// <param name="toIndexExclusive">One past the last new packet id.</param>
    void OnNewRows(ISessionReader session, ReadOnlyValueCache cache, int fromIndex, int toIndexExclusive);

    // ── Source lifecycle ──────────────────────────────────────────────────────

    /// <summary>Sources changed (added or completed). Query via <see cref="ISessionReader.GetFrameSources"/>.</summary>
    void OnSourcesChanged(ISessionReader session)
    {
    }

    /// <summary>All sources finished. No further packets expected.</summary>
    void OnAllSourcesCompleted(ISessionReader session)
    {
    }

    // ── Job lifecycle ────────────────────────────────────────────────────────

    /// <summary>Jobs changed (added, changed status, or removed). Query via
    /// <see cref="ISessionReader.GetJobs"/>.</summary>
    void OnJobsChanged(ISessionReader session)
    {
    }

    // ── Session lifecycle ────────────────────────────────────────────────────

    /// <summary>
    /// The protocol stack was replaced and all packets have been re-parsed.
    /// The listener should discard any cached protocol/field state and treat
    /// subsequent <see cref="OnNewRows"/> calls as a fresh data set starting
    /// from index 0. The previous writer is abandoned; <paramref name="session"/>
    /// exposes the rebound cache.
    /// </summary>
    /// <param name="session">Read-only session view for pulling the re-parsed packets.</param>
    void OnStackChanged(ISessionReader session)
    {
    }

    /// <summary>Session phase changed. Check <paramref name="phase"/> for the new state.</summary>
    void OnPhaseChanged(SessionPhase phase)
    {
    }

    /// <summary>Session is shutting down. Last callback before <see cref="OnUnsubscribed"/>.</summary>
    void OnShuttingDown()
    {
    }

    /// <summary>
    /// Listener was unsubscribed, the session ended, or the slot failed. Called once, also when an earlier
    /// callback threw (the call is guarded to run at most once); no further callbacks will follow.
    /// </summary>
    void OnUnsubscribed()
    {
    }

    #endregion
}
