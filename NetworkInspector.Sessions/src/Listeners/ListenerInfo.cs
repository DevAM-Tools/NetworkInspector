// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions.Listeners;

/// <summary>
/// Public read-only view of a listener subscription.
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
/// Status transitions are performed by the session under controlled conditions.
/// </para>
/// </summary>
public sealed class ListenerInfo
{
    #region Fields

    // Cross-thread status. Plain volatile read/write; the session is the only writer.
    private volatile int _Status;

    // Callback set by the session to implement the Unsubscribe convenience API. Null-guarded for safety.
    // Repeat calls are not suppressed here: the session callback forwards to TryUnsubscribe, which reports the
    // already-terminal job as a failure and does nothing a second time.
    private Action? _UnsubscribeCallback;
    internal Action? UnsubscribeCallback
    {
        get => Volatile.Read(ref _UnsubscribeCallback);
        set => Volatile.Write(ref _UnsubscribeCallback, value);
    }

    #endregion

    #region Properties

    /// <summary>Unique identifier for this subscription.</summary>
    public ListenerId Id
    {
        get; internal init;
    }

    /// <summary>User-visible listener name as reported by <see cref="ISessionListener.UiName"/>.</summary>
    public string UiName { get; internal init; } = "";

    /// <summary>Current subscription status (thread-safe read).</summary>
    public SubscriptionStatus Status => (SubscriptionStatus)_Status;

    #endregion

    /// <summary>
    /// Convenience API: requests that the session unsubscribe this listener.
    /// Equivalent to calling <see cref="ISession.TryUnsubscribe"/> with this listener's job.
    ///
    /// <para>
    /// The actual unsubscription is performed by the session. The listener's
    /// <see cref="ISessionListener.OnUnsubscribed"/> callback is guaranteed to be called
    /// before the listener thread exits.
    /// </para>
    ///
    /// <para>
    /// The call blocks until the listener thread has exited, so it must not be made from a callback of this same
    /// listener (the thread would wait for itself). Failures are not reported: unsubscribing an already unsubscribed
    /// listener is a no-op. Use <see cref="ISession.TryUnsubscribe"/> when the outcome matters.
    /// </para>
    /// </summary>
    public void Unsubscribe() => UnsubscribeCallback?.Invoke();

    /// <summary>
    /// Transitions the subscription status. Called by the session during
    /// unsubscribe, worker failure or shutdown. The first terminal transition wins.
    /// </summary>
    internal void SetStatus(SubscriptionStatus status)
        => Interlocked.CompareExchange(ref _Status, (int)status, (int)SubscriptionStatus.Active);
}
