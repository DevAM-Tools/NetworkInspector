// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>The result of entering an agent slot.</summary>
/// <param name="Entered">Whether the request holds a slot now (it must call <see cref="AgentSlots.Leave"/>).</param>
/// <param name="Refusal">The hit sentence when the wait ran out, or null.</param>
internal readonly record struct SlotResult(bool Entered, string? Refusal);

/// <summary>Counts agent requests in flight and hands free slots to waiting requests in arrival order.</summary>
/// <remarks>
/// Thread safety: a Lock guards the count and the waiter queue (short sections, no await, allocation, or callback
/// inside; waiters
/// are completed after the lock is released). A waiter waits on its TaskCompletionSource with WaitAsync(wait,
/// timeProvider, token).
/// The ceilings are read once per call from live limits, so a changed setting applies to the next request. Waiting is
/// the design
/// here (blocking hand-off), the last primitive of Section 4.3, chosen because the owner wants clients to wait, not
/// fail at once.
/// Related: <see cref="AgentLimitsMiddleware"/> (the one caller).
/// </remarks>
/// <param name="connections">The live holder of agent.connections.</param>
/// <param name="connectionWait">The live holder of agent.connectionWait.</param>
/// <param name="time">The clock of the wait.</param>
internal sealed class AgentSlots(Limit connections, Limit connectionWait, TimeProvider time)
{
    /// <summary>Guards <see cref="_InUse"/> and <see cref="_Waiters"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The waiting requests in arrival order.</summary>
    private readonly LinkedList<TaskCompletionSource> _Waiters = new();

    /// <summary>Slots held now.</summary>
    private int _InUse;

    /// <summary>Slots held now (tests and the status).</summary>
    internal int InUse
    {
        get
        {
            lock (_Lock)
            {
                return _InUse;
            }
        }
    }

    /// <summary>Requests waiting for a slot now (tests).</summary>
    internal int Waiting
    {
        get
        {
            lock (_Lock)
            {
                return _Waiters.Count;
            }
        }
    }

    /// <summary>Enters a slot, waiting at most agent.connectionWait when all are taken.</summary>
    /// <param name="cancellationToken">The request's token.</param>
    /// <returns>Entered, or the refusal sentence.</returns>
    /// <exception cref="OperationCanceledException">The request ended while it waited.</exception>
    public async ValueTask<SlotResult> EnterAsync(CancellationToken cancellationToken)
    {
        // Fast path: a free slot, no allocation.
        long ceiling = connections.Ceiling;
        lock (_Lock)
        {
            if (_InUse < ceiling)
            {
                _InUse++;
                return new SlotResult(true, null);
            }
        }

        // All taken: queue a waiter (allocated before the lock), then wait outside it.
        LinkedListNode<TaskCompletionSource> node = new(new TaskCompletionSource(TaskCreationOptions
            .RunContinuationsAsynchronously));
        lock (_Lock)
        {
            if (_InUse < connections.Ceiling)
            {
                _InUse++;
                return new SlotResult(true, null);
            }

            _Waiters.AddLast(node);
        }

        LimitValue wait = connectionWait.Value;
        try
        {
            await (wait.IsOff
                ? node.Value.Task.WaitAsync(cancellationToken)
                : node.Value.Task.WaitAsync(TimeSpan.FromMilliseconds(wait.Value), time, cancellationToken))
                    .ConfigureAwait(false);
            return new SlotResult(true, null);
        }
        catch (TimeoutException)
        {
            // A slot handed over in the same moment wins: the waiter keeps it.
            if (!_TryWithdraw(node))
            {
                return new SlotResult(true, null);
            }

            string busy = BaseAppLimits.AgentConnectionWait.Format(wait);
            return new SlotResult(false, BaseAppLimits.HitMessage(BaseAppLimits.AgentConnectionWait,
                Invariant($"All {BaseAppLimits.AgentConnections.Format(connections.Value)} agent connections (setting agent.connections) stayed busy for {busy}"),
                wait));
        }
        catch (OperationCanceledException)
        {
            // A slot handed over while the request ended is passed on, so it is never lost.
            if (!_TryWithdraw(node))
            {
                Leave();
            }

            throw;
        }
    }

    /// <summary>Leaves a slot; hands it to the first waiter when one waits and the limit allows.</summary>
    public void Leave()
    {
        TaskCompletionSource? handedTo = null;
        long ceiling = connections.Ceiling;
        lock (_Lock)
        {
            if (_Waiters.First is { } first && _InUse <= ceiling)
            {
                _Waiters.RemoveFirst();
                handedTo = first.Value;
            }
            else
            {
                _InUse--;
            }
        }

        // The hand-off completes outside the lock; the slot count stays the same.
        _ = handedTo?.TrySetResult();
    }

    /// <summary>Removes a waiter that gave up; false when a slot was already handed to it.</summary>
    /// <param name="node">The waiter.</param>
    /// <returns><see langword="true"/> when it was still waiting.</returns>
    private bool _TryWithdraw(LinkedListNode<TaskCompletionSource> node)
    {
        lock (_Lock)
        {
            if (node.List is null)
            {
                return false;
            }

            _Waiters.Remove(node);
            return true;
        }
    }
}
