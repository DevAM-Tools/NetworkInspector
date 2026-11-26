// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.BaseApp.Core.Rows;

/// <summary>
/// The row source over a <see cref="GrowingStore{T}"/>: a timer notices growth once per interval, and the store can be replaced
/// (a new generation). The writer of the store pays nothing for the notices.
/// </summary>
/// <typeparam name="T">The row type.</typeparam>
/// <remarks>Thread safety: the store, its generation, and the last noticed count are one immutable snapshot behind one reference,
/// replaced by compare-exchange; a read takes the snapshot once.
/// <para>Invariant: a notice pairs a count with the generation of the store it was read from; within one generation counts never
/// fall.</para>
/// <para>Perf: a burst of appends gives at most one notice per interval; a read is synchronous and allocates nothing.</para></remarks>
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
    internal GrowingStoreRowSource(GrowingStore<T> store, TimeSpan notifyInterval, IMessageSink messages, TimeProvider time)
        : base(messages)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentOutOfRangeException.ThrowIfLessThan(notifyInterval, _MinInterval);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(notifyInterval, _MaxInterval);
        _Snapshot = new Snapshot(store, 0, store.Count);
        _Timer = time.CreateTimer(static state => ((GrowingStoreRowSource<T>)state!)._Tick(), this, notifyInterval, notifyInterval);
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

        // A lost race means a replace happened: its own notice tells the views; this tick ends.
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _Snapshot, current with { Notified = count }, current), current))
        {
            return;
        }

        RaiseChanged(new RowSourceChange(count, current.Generation, false));
    }

    /// <summary>Replaces the store: a new generation, one notice with <c>Replaced</c>.</summary>
    /// <param name="store">The new store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
    public void Replace(GrowingStore<T> store)
    {
        ArgumentNullException.ThrowIfNull(store);
        Snapshot next;
        while (true)
        {
            Snapshot current = Volatile.Read(ref _Snapshot);
            next = new Snapshot(store, current.Generation + 1, store.Count);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Snapshot, next, current), current))
            {
                break;
            }
        }

        RaiseChanged(new RowSourceChange(next.Notified, next.Generation, true));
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
