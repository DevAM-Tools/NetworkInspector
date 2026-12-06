// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Rows;

/// <summary>
/// The row source over a <see cref="GrowingStore{T}"/>: a timer notices growth once per interval, and the store can be
/// replaced
/// (a new generation). The writer of the store pays nothing for the notices.
/// </summary>
/// <typeparam name="T">The row type.</typeparam>
/// <remarks>Thread safety: the store, its generation, and the last noticed count are one immutable snapshot behind one
/// reference,
/// replaced by compare-exchange; a read takes the snapshot once. Notices are raised by one thread at a time: timer
/// callbacks
/// overlap under load, and a tick preempted between its compare-exchange and its notice would otherwise deliver an
/// older count
/// after a newer one. A thread that finds another one raising leaves a mark and returns; the raising thread then raises
/// the
/// newest snapshot. No thread waits, and a handler that calls <see cref="Replace"/> does not recurse.
/// <para>Invariant: a notice pairs a count with the generation of the store it was read from; notices never overlap;
/// within one
/// generation counts never fall, and the generation never falls.</para>
/// <para>Perf: a burst of appends gives at most one notice per interval; a read is synchronous and allocates
/// nothing.</para></remarks>
public sealed class GrowingStoreRowSource<T> : RowSource<T>, IDisposable
{
    #region State

    /// <summary>The shortest interval.</summary>
    private static readonly TimeSpan _MinInterval = TimeSpan.FromMilliseconds(1);

    /// <summary>The longest interval.</summary>
    private static readonly TimeSpan _MaxInterval = TimeSpan.FromHours(1);

    /// <summary>The store, its generation, and the count of the last notice.</summary>
    private Snapshot _Snapshot;

    /// <summary>The notifier.</summary>
    private readonly ITimer _Timer;

    /// <summary>1 while a thread raises notices; taken and given back with Interlocked (full fences), never waited
    /// on.</summary>
    private int _Raising;

    /// <summary>1 when the snapshot may hold a state not yet raised; set before a thread tries to raise, cleared by the
    /// raiser.</summary>
    private int _Pending;

    /// <summary>The generation of the last raised notice. Read and written only by the thread that holds
    /// <see cref="_Raising"/>.</summary>
    private long _RaisedGeneration;

    /// <summary>The count of the last raised notice. Read and written only by the thread that holds
    /// <see cref="_Raising"/>.</summary>
    private long _RaisedCount;

    /// <summary>Creates the source and starts the notifier.</summary>
    /// <param name="store">The store.</param>
    /// <param name="notifyInterval">The interval of the growth notices: 1 ms to 1 h.</param>
    /// <param name="messages">Where a throwing handler is reported.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The interval is outside 1 ms to 1 h.</exception>
    public GrowingStoreRowSource(GrowingStore<T> store, TimeSpan notifyInterval, IMessageSink messages)
        : this(store, notifyInterval, messages, TimeProvider.System)
    {
    }

    /// <summary>Creates the source with a clock (tests pass a manual one).</summary>
    /// <param name="store">The store.</param>
    /// <param name="notifyInterval">The interval: 1 ms to 1 h.</param>
    /// <param name="messages">Where a throwing handler is reported.</param>
    /// <param name="time">The clock of the notifier.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The interval is outside 1 ms to 1 h.</exception>
    internal GrowingStoreRowSource(GrowingStore<T> store, TimeSpan notifyInterval, IMessageSink messages,
        TimeProvider time)
        : base(messages)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentOutOfRangeException.ThrowIfLessThan(notifyInterval, _MinInterval);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(notifyInterval, _MaxInterval);
        _Snapshot = new Snapshot(store, 0, store.Count);
        _RaisedCount = _Snapshot.Notified;
        _Timer =time.CreateTimer(static state => ((GrowingStoreRowSource<T>)state!)._Tick(), this, notifyInterval,
            notifyInterval);
    }

    /// <inheritdoc/>
    public override long Count => Volatile.Read(ref _Snapshot).Store.Count;

    /// <inheritdoc/>
    public override long Generation => Volatile.Read(ref _Snapshot).Generation;

    #endregion

    #region Notices

    /// <summary>The notifier: one notice when the store grew past the last notice.</summary>
    private void _Tick()
    {
        Snapshot current = Volatile.Read(ref _Snapshot);
        long count = current.Store.Count;
        if (count <= current.Notified)
        {
            return;
        }

        // A lost race means a replace happened: its own publish tells the views; this tick ends.
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _Snapshot, current with { Notified = count }, current),
            current))
        {
            return;
        }

        _Publish();
    }

    /// <summary>
    /// Replaces the store: a new generation, one notice with <c>Replaced</c>. The notice is raised before this returns,
    /// unless
    /// another thread (or a handler that called this) is raising a notice at the time: then that thread raises it right
    /// after.
    /// Several replaces during one notice give one notice of the newest generation.
    /// </summary>
    /// <param name="store">The new store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
    public void Replace(GrowingStore<T> store)
    {
        ArgumentNullException.ThrowIfNull(store);
        while (true)
        {
            Snapshot current = Volatile.Read(ref _Snapshot);
            Snapshot next = new(store, current.Generation + 1, store.Count);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Snapshot, next, current), current))
            {
                break;
            }
        }

        _Publish();
    }

    /// <summary>
    /// Raises the newest snapshot as a notice, unless another thread is raising: then it leaves the work to that
    /// thread.
    /// </summary>
    /// <remarks>Thread safety: a hand-off instead of a lock, because a lock would be held while handlers run. The mark
    /// is set
    /// before the claim and the raiser looks at the mark again after it lets go, both with full fences, so a mark set
    /// while
    /// the raiser was finishing is never stranded.</remarks>
    private void _Publish()
    {
        _ = Interlocked.Exchange(ref _Pending, 1);
        while (Volatile.Read(ref _Pending) == 1 && Interlocked.CompareExchange(ref _Raising, 1, 0) == 0)
        {
            try
            {
                while (Interlocked.Exchange(ref _Pending, 0) == 1)
                {
                    _RaiseNewest();
                }
            }
            finally
            {
                _ = Interlocked.Exchange(ref _Raising, 0);
            }
        }
    }

    /// <summary>Raises the newest snapshot when it differs from the last notice. Only the thread holding
    /// <see cref="_Raising"/> calls it.</summary>
    private void _RaiseNewest()
    {
        Snapshot newest = Volatile.Read(ref _Snapshot);
        if (newest.Generation != _RaisedGeneration)
        {
            _RaisedGeneration = newest.Generation;
            _RaisedCount = newest.Notified;
            RaiseChanged(new RowSourceChange(newest.Notified, newest.Generation, true));
        }
        else if (newest.Notified > _RaisedCount)
        {
            _RaisedCount = newest.Notified;
            RaiseChanged(new RowSourceChange(newest.Notified, newest.Generation, false));
        }
    }

    #endregion

    #region Read

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<T> buffer, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<int>(cancellationToken);
        }

        return new ValueTask<int>(Volatile.Read(ref _Snapshot).Store.Read(first, buffer.Span));
    }

    /// <summary>Ends the notifier.</summary>
    public void Dispose() => _Timer.Dispose();

    /// <summary>The store, its generation, and the count of the last notice. Immutable.</summary>
    /// <param name="Store">The store.</param>
    /// <param name="Generation">The generation.</param>
    /// <param name="Notified">The count of the last notice.</param>
    private sealed record Snapshot(GrowingStore<T> Store, long Generation, long Notified);

    #endregion
}
