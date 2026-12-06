// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// Shared wakeup signal coordinating two or more <see cref="CliMultiLiveSourcePump"/> instances in one CLI command run
/// so the
/// consumer loop sleeps cooperatively only when every active live pump is currently empty.
/// </summary>
/// <remarks>
/// Thread safety: producers call <see cref="Notify"/> from pump threads; the CLI loop thread calls
/// <see cref="WaitForAny"/> and
/// <see cref="Dispose"/>. Synchronization uses a short <see cref="Lock"/> over registration/refcount and a
/// <see cref="ManualResetEventSlim"/> for cross-thread wakeup.
/// </remarks>
internal sealed class CliLiveReadySignal : IDisposable
{
    #region State and synchronization

    private readonly Lock _Gate = new();
    private readonly List<CliMultiLiveSourcePump> _Pumps = [];
    private readonly ManualResetEventSlim _Event = new(initialState: false);
    private int _RefCount;
    private bool _Disposed;

    /// <summary>Registers <paramref name="pump"/> with this shared wakeup signal.</summary>
    /// <param name="pump">The pump to register.</param>
    internal void Register(CliMultiLiveSourcePump pump)
    {
        lock (_Gate)
        {
            _Pumps.Add(pump);
            _RefCount++;
        }
    }

    /// <summary>Wakes the consumer loop when a pump enqueues a frame, faults, or reaches end-of-stream.</summary>
    internal void Notify()
    {
        lock (_Gate)
        {
            if (_Disposed)
            {
                return;
            }

            _Event.Set();
        }
    }

    /// <summary>
    /// Blocks cooperatively until at least one registered pump has a queued item or terminal state, or
    /// <paramref name="cancellationToken"/> cancels.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait when the run stops.</param>
    internal void WaitForAny(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Reset before re-checking HasPending under _Gate so a concurrent Notify() between the caller's poll sweep and
        // _Event.Wait
        // can never be missed.
        lock (_Gate)
        {
            if (_Disposed)
            {
                return;
            }

            _Event.Reset();
            for (int i = 0; i < _Pumps.Count; i++)
            {
                if (_Pumps[i].HasPending)
                {
                    _Event.Set();
                    return;
                }
            }
        }

        _Event.Wait(cancellationToken);
    }

    /// <summary>Decrements the active pump reference count and disposes the underlying event once the last pump
    /// disposes.</summary>
    public void Dispose()
    {
        lock (_Gate)
        {
            if (_Disposed)
            {
                return;
            }

            _RefCount--;
            if (_RefCount <= 0)
            {
                _Disposed = true;
                _Pumps.Clear();
                _Event.Dispose();
            }
        }
    }

    #endregion
}

/// <summary>
/// Bounded background-reader adapter wrapping a live <see cref="IFrameSource"/> when two or more CLI sources are
/// combined,
/// allowing <see cref="RoundRobinSourceIterator"/> to poll ready frames non-blockingly so a silent adapter never stalls
/// active ones.
/// </summary>
/// <remarks>
/// Thread safety: one dedicated background thread reads <see cref="_Inner"/> into a fixed 16-slot ring buffer guarded
/// by a short
/// <see cref="Lock"/>; the CLI loop thread polls <see cref="TryDequeue"/> and sleeps on
/// <see cref="CliLiveReadySignal"/> when all
/// sources are idle.
/// </remarks>
internal sealed class CliMultiLiveSourcePump : IFrameSource, IErrorTolerantFrameSource
{
    #region Configuration and state

    /// <summary>Bounded hand-off ring capacity per live source.</summary>
    /// <remarks>
    /// Internal tuning, not a limit: holds at most 16 already-captured frames between the reader thread and the CLI
    /// loop while
    /// overload tail-dropping stays in the OS kernel capture ring buffer (<c>live.kernelBufferSize</c>).
    /// </remarks>
    private const int _QueueCapacity = 16;

    private readonly record struct QueuedRead(Frame Frame, Exception? Error);

    private readonly IFrameSource _Inner;
    private readonly CliLiveReadySignal _ReadySignal;
    private readonly Lock _Gate = new();
    private readonly QueuedRead[] _Ring = new QueuedRead[_QueueCapacity];
    private readonly ManualResetEventSlim _SpaceAvailable = new(initialState: true);
    private readonly CancellationTokenSource _PumpStop = new();
    private Thread? _ReaderThread;
    private int _Head;
    private int _Count;
    private int _DeliveredCount;
    private bool _Completed;
    private bool _StopRequested;
    private int _Disposed;

    /// <summary>Creates a non-blocking pump over an already-started live <paramref name="inner"/> source.</summary>
    /// <param name="inner">Started live frame source owned by this pump.</param>
    /// <param name="readySignal">Shared wakeup signal across all live pumps of the command run.</param>
    internal CliMultiLiveSourcePump(IFrameSource inner, CliLiveReadySignal readySignal)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(readySignal);
        _Inner = inner;
        _ReadySignal = readySignal;
        _ReadySignal.Register(this);
    }

    #endregion

    #region IFrameSource and IErrorTolerantFrameSource

    /// <inheritdoc/>
    public string UiName => _Inner.UiName;

    /// <inheritdoc/>
    public string? Description => _Inner.Description;

    /// <inheritdoc/>
    public int? EstimatedFrameCount => _Inner.EstimatedFrameCount;

    /// <inheritdoc/>
    public bool IsRunning => _Inner.IsRunning;

    /// <inheritdoc/>
    public ErrorToleranceMode ErrorTolerance
    {
        get => _Inner is IErrorTolerantFrameSource tolerant
            ? tolerant.ErrorTolerance
            : ErrorToleranceMode.Tolerant;
        set
        {
            if (_Inner is IErrorTolerantFrameSource tolerant)
            {
                tolerant.ErrorTolerance = value;
            }
        }
    }

    /// <inheritdoc/>
    public int ReadFrameCount => Volatile.Read(ref _DeliveredCount);

    /// <inheritdoc/>
    public int SkippedFrameCount => _Inner is IFrameSourceStatistics stats
        ? stats.SkippedFrameCount
        : 0;

    /// <inheritdoc/>
    public int ErrorCount => _Inner is IFrameSourceStatistics stats
        ? stats.ErrorCount
        : 0;

    /// <inheritdoc/>
    public bool HasErrors => _Inner is IFrameSourceStatistics stats && stats.HasErrors;

    /// <inheritdoc/>
    public event EventHandler<FrameReadErrorEventArgs>? FrameSkipped
    {
        add
        {
            if (_Inner is IErrorTolerantFrameSource tolerant)
            {
                tolerant.FrameSkipped += value;
            }
        }
        remove
        {
            if (_Inner is IErrorTolerantFrameSource tolerant)
            {
                tolerant.FrameSkipped -= value;
            }
        }
    }

    /// <summary>The live source this pump owns and reads on its background thread; for counters read after the
    /// run.</summary>
    internal IFrameSource Inner => _Inner;

    /// <summary>Whether the pump currently holds a queued frame/error or has reached end-of-stream.</summary>
    internal bool HasPending
    {
        get
        {
            lock (_Gate)
            {
                return _Count > 0 || _Completed;
            }
        }
    }

    /// <inheritdoc/>
    public void Start(FrameSourceId sourceId, FrameInterfaceRegistry interfaceRegistry) =>
        _Inner.Start(sourceId, interfaceRegistry);

    /// <summary>Starts the dedicated background reader thread after <see cref="_Inner"/> has been registered and
    /// started.</summary>
    internal void StartPump()
    {
        Thread thread = new(_ReadLoop)
        {
            IsBackground = true,
            Name = "ni-live-pump",
            CurrentCulture = CultureInfo.InvariantCulture,
            CurrentUICulture = CultureInfo.InvariantCulture,
        };
        _ReaderThread = thread;
        thread.Start();
    }

    /// <summary>
    /// Polls one ready frame without blocking when the inner live source is currently silent.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read on stop signal.</param>
    /// <param name="frame">The dequeued frame when returning <see langword="true"/> and <paramref name="exhausted"/> is
    /// <see langword="false"/>.</param>
    /// <param name="exhausted"><see langword="true"/> when the inner source returned <see langword="null"/>
    /// (EOF).</param>
    /// <returns><see langword="true"/> when a frame or EOF was consumed; <see langword="false"/> when the live source
    /// is currently idle.</returns>
    internal bool TryDequeue(CancellationToken cancellationToken, out Frame? frame, out bool exhausted)
    {
        cancellationToken.ThrowIfCancellationRequested();

        QueuedRead item = default;
        bool hasItem = false;
        bool freedSpace = false;
        lock (_Gate)
        {
            if (_Count > 0)
            {
                item = _Ring[_Head];
                _Ring[_Head] = default;
                _Head = (_Head + 1) % _QueueCapacity;
                _Count--;
                hasItem = true;
                freedSpace = _Count < _QueueCapacity;
            }
            else if (_Completed)
            {
                frame = null;
                exhausted = true;
                return true;
            }
        }

        if (hasItem)
        {
            if (freedSpace)
            {
                _SpaceAvailable.Set();
            }

            if (item.Error is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(item.Error).Throw();
            }

            int prev = Volatile.Read(ref _DeliveredCount);
            if (prev < int.MaxValue)
            {
                Volatile.Write(ref _DeliveredCount, prev + 1);
            }

            frame = item.Frame;
            exhausted = false;
            return true;
        }

        frame = null;
        exhausted = false;
        return false;
    }

    /// <summary>Waits cooperatively until at least one live pump in this command run has a frame or EOF
    /// ready.</summary>
    /// <param name="cancellationToken">Cancels the wait when the run stops.</param>
    internal void WaitAnyReady(CancellationToken cancellationToken) => _ReadySignal.WaitForAny(cancellationToken);

    /// <inheritdoc/>
    public Frame? NextFrame(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            if (TryDequeue(cancellationToken, out Frame? frame, out bool exhausted))
            {
                return exhausted
                    ? null
                    : frame;
            }

            WaitAnyReady(cancellationToken);
        }
    }

    #endregion

    #region Background pump and disposal

    /// <summary>Reads frames from <see cref="_Inner"/> into the bounded ring until EOF, fault, or disposal.</summary>
    private void _ReadLoop()
    {
        try
        {
            while (true)
            {
                // Wait for a free slot. TryDequeue signals _SpaceAvailable after it released _Gate, so a Set() of an
                // earlier
                // dequeue can arrive after this Reset() while the ring is still full: the event is only a wake-up hint.
                // Invariant: the count is re-checked under _Gate after every wake-up, so the enqueue below always has a
                // slot.
                while (true)
                {
                    lock (_Gate)
                    {
                        if (_StopRequested)
                        {
                            return;
                        }

                        if (_Count < _QueueCapacity)
                        {
                            break;
                        }

                        _SpaceAvailable.Reset();
                    }

                    _SpaceAvailable.Wait(_PumpStop.Token);
                }

                Frame? next = _Inner.NextFrame(_PumpStop.Token);
                if (next is null)
                {
                    lock (_Gate)
                    {
                        _Completed = true;
                    }

                    _ReadySignal.Notify();
                    return;
                }

                int tail;
                lock (_Gate)
                {
                    if (_StopRequested)
                    {
                        return;
                    }

                    // Invariant: only this thread enqueues and the wait loop above left a free slot; a full ring here
                    // would
                    // overwrite the oldest unread frame.
                    Debug.Assert(_Count < _QueueCapacity, "The live pump ring is full at enqueue.");
                    tail = (_Head + _Count) % _QueueCapacity;
                    _Ring[tail] = new QueuedRead(next.Value, null);
                    _Count++;
                }

                _ReadySignal.Notify();
            }
        }
        catch (OperationCanceledException) when (_PumpStop.IsCancellationRequested)
        {
            lock (_Gate)
            {
                _Completed = true;
            }

            _ReadySignal.Notify();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            lock (_Gate)
            {
                if (!_StopRequested && _Count < _QueueCapacity)
                {
                    int tail = (_Head + _Count) % _QueueCapacity;
                    _Ring[tail] = new QueuedRead(default, ex);
                    _Count++;
                }

                _Completed = true;
            }

            _ReadySignal.Notify();
        }
    }

    /// <summary>Stops the background reader thread, joins it, and disposes the inner source and synchronization
    /// primitives.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 1)
        {
            return;
        }

        lock (_Gate)
        {
            _StopRequested = true;
            _Completed = true;
        }

        try
        {
            _PumpStop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        _SpaceAvailable.Set();
        (_Inner as LiveSource)?.Stop();

        if (_ReaderThread is { IsAlive: true } thread && thread != Thread.CurrentThread)
        {
            thread.Join();
        }

        try
        {
            _Inner.Dispose();
        }
        finally
        {
            _PumpStop.Dispose();
            _SpaceAvailable.Dispose();
            _ReadySignal.Dispose();
        }
    }

    #endregion
}
