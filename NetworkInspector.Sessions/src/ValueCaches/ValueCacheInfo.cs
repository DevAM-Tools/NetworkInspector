// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions.ValueCaches;

/// <summary>
/// Public read-only view of a session value-cache subscription.
///
/// <para>
/// <b>Status lifecycle:</b>
/// <list type="bullet">
///   <item><see cref="SubscriptionStatus.Active"/> — listener is receiving notifications.</item>
///   <item><see cref="SubscriptionStatus.Unsubscribed"/> — listener was explicitly unsubscribed
///         via <see cref="Unsubscribe"/> or <see cref="ISession.TryUnsubscribe"/>.</item>
///   <item><see cref="SubscriptionStatus.SessionEnded"/> — session shut down while the listener
///         was still active.</item>
///   <item><see cref="SubscriptionStatus.Failed"/> — the worker failed and its job records the exception.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Thread safety:</b>
/// <see cref="Status"/> is a plain volatile read of <see cref="_Status"/>, safe from any thread.
/// <see cref="Cache"/> returns the slot's current writer view so Restart rebind is visible.
/// <see cref="Job"/> and the unsubscribe callback are published and read with acquire/release semantics, like the
/// writer, so a thread that finds the info always sees the job and the callback the session set before it published it.
/// Status transitions are performed by the session under controlled conditions.
/// </para>
/// </summary>
public sealed class ValueCacheInfo
{
    #region Fields

    // Cross-thread status. Plain volatile write; the session is the only writer.
    private volatile int _Status;

    // Current writer. Swapped on Restart rebind; readers load via Volatile.
    private ValueCache? _Writer;

    // Job view and unsubscribe callback: set by the session thread that registers the subscription, read by any thread
    // that
    // holds the info (Job, Unsubscribe). Plain fields would let a reader on another core see the info without them, so
    // they
    // are published and read like Status and the writer: through Volatile.
    private JobInfo? _Job;
    private Action? _UnsubscribeCallback;

    /// <summary>
    /// Callback set by the session to implement the Unsubscribe convenience API.
    /// Null-guarded; invoked on every <see cref="Unsubscribe"/> call (a repeat is harmless: the session answers a job
    /// that is already terminal with a refusal). Null when this info is ingest-only (no listener job), and cleared
    /// when the ingest listener unsubscribes.
    /// </summary>
    internal Action? UnsubscribeCallback
    {
        get => Volatile.Read(ref _UnsubscribeCallback);
        set => Volatile.Write(ref _UnsubscribeCallback, value);
    }

    #endregion

    #region Properties

    /// <summary>Unique identifier for this value-cache subscription.</summary>
    public ValueCacheId Id
    {
        get; internal init;
    }

    /// <summary>User-visible name as reported by the listener, or <c>ingest</c> for a construction-time cache without a
    /// listener.</summary>
    public string UiName { get; internal init; } = "";

    /// <summary>
    /// Job for this subscription when a listener slot exists.
    /// <see langword="null"/> for an ingest cache registered without <see cref="IValueCacheListener"/>.
    /// </summary>
    public JobInfo? Job
    {
        get => Volatile.Read(ref _Job);
        internal set => Volatile.Write(ref _Job, value);
    }

    /// <summary>Current subscription status (thread-safe read).</summary>
    public SubscriptionStatus Status => (SubscriptionStatus)_Status;

    /// <summary>
    /// Zero-allocation read-only view of the current writer.
    /// After Restart this aliases the rebound cache, not the abandoned instance.
    /// Keep the compile-time type as <see cref="ReadOnlyValueCache"/>; assigning to
    /// <see cref="IReadOnlyValueCache"/> boxes.
    /// </summary>
    /// <exception cref="InvalidOperationException">No writer was installed (not expected for infos the session hands
    /// out).</exception>
    public ReadOnlyValueCache Cache
    {
        get
        {
            // One acquire load, so the null check and the view use the same writer even if Restart rebinds meanwhile.
            ValueCache? writer = Volatile.Read(ref _Writer);
            if (writer is null)
            {
                throw new InvalidOperationException("ValueCacheInfo has no writer.");
            }

            return writer.AsReadOnlyView();
        }
    }

    #endregion

    /// <summary>
    /// Convenience API: requests that the session unsubscribe this value-cache listener.
    /// No-op when this info is ingest-only (no listener job). Ingest NotifyOnly unsubscribes
    /// the listener job and does not destroy the ingest cache.
    /// </summary>
    public void Unsubscribe() => UnsubscribeCallback?.Invoke();

    /// <summary>
    /// Transitions the subscription status. Called by the session during
    /// unsubscribe, worker failure or shutdown. The first terminal transition wins.
    /// </summary>
    internal void SetStatus(SubscriptionStatus status)
        => Interlocked.CompareExchange(ref _Status, (int)status, (int)SubscriptionStatus.Active);

    /// <summary>Installs or replaces the writer this info exposes. Session-only.</summary>
    internal void SetWriter(ValueCache writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // Release store: the writer is fully constructed before readers of Cache can see it.
        Volatile.Write(ref _Writer, writer);
    }
}
