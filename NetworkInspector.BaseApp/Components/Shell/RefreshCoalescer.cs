// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>Turns any number of change signals from any thread into at most <c>maxPerSecond</c> refreshes of one
/// view.</summary>
/// <remarks>Thread-safe and lock-free: signals come from event handlers on job, command, and plugin threads. Primitive:
/// two
/// Interlocked flags and one timer armed only while a change is pending (atomics before a lock). The refresh runs
/// fire-and-observe, so a blocked circuit never holds the signalling thread or another window. A hidden window (its
/// <see cref="ShellSession.Visible"/> false) keeps the change pending and refreshes when it becomes visible again.
/// Cost: no allocation per signal.
/// <para>Wiring rule of every view: a UI state part is watched through <c>UiStateStore.Watch</c> (the store coalesces);
/// every
/// other source signals one coalescer per view, subscribed after the first interactive render and removed in
/// Dispose.</para></remarks>
internal sealed class RefreshCoalescer : IDisposable
{
    /// <summary>The message source of a failed refresh.</summary>
    private const string _Source = "Shell";

    /// <summary>The clock.</summary>
    private readonly TimeProvider _Time;

    /// <summary>The view's refresh.</summary>
    private readonly Func<Task> _Refresh;

    /// <summary>Stopwatch ticks of one interval (1 / maxPerSecond seconds).</summary>
    private readonly long _IntervalTimestamp;

    /// <summary>The timer, armed only while a change is pending.</summary>
    private readonly ITimer _Timer;

    /// <summary>The window's visibility, or null to refresh always.</summary>
    private readonly ShellSession? _Session;

    /// <summary>Where a failing refresh is reported, or null.</summary>
    private readonly IMessageSink? _Messages;

    /// <summary>1 while a change waits for a refresh.</summary>
    private int _Pending;

    /// <summary>1 while the timer is armed.</summary>
    private int _Armed;

    /// <summary>1 after <see cref="Dispose"/>.</summary>
    private int _Disposed;

    /// <summary>The timestamp of the last fire.</summary>
    private long _LastFire;

    /// <summary>Creates the coalescer of one view.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="refresh">The view's refresh, normally <c>() =&gt; InvokeAsync(StateHasChanged)</c>.</param>
    /// <param name="maxPerSecond">At most this many refreshes per second; 1 to 1000.</param>
    /// <param name="session">The window's view state for the visibility rule, or null.</param>
    /// <param name="messages">Where a failing refresh becomes one Error, or null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="time"/> or <paramref name="refresh"/> is
    /// null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPerSecond"/> is outside 1 to 1000.</exception>
    internal RefreshCoalescer(TimeProvider time, Func<Task> refresh, int maxPerSecond = 10, ShellSession? session =
        null, IMessageSink? messages = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(refresh);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPerSecond, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxPerSecond, 1000);
        _Time = time;
        _Refresh = refresh;
        _Session = session;
        _Messages = messages;
        _IntervalTimestamp = time.TimestampFrequency / maxPerSecond;
        _LastFire = time.GetTimestamp() - _IntervalTimestamp;
        _Timer = time.CreateTimer(_OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (session is not null)
        {
            session.BecameVisible += _OnVisible;
        }
    }

    /// <summary>Marks a change; the refresh follows within one interval of the last refresh.</summary>
    internal void Signal()
    {
        if (Volatile.Read(ref _Disposed) == 1)
        {
            return;
        }

        _ = Interlocked.Exchange(ref _Pending, 1);
        if (Interlocked.CompareExchange(ref _Armed, 1, 0) != 0)
        {
            // Invariant: an armed timer reads _Pending after it clears _Armed, so this signal is not lost.
            return;
        }

        long due = Volatile.Read(ref _LastFire) + _IntervalTimestamp - _Time.GetTimestamp();
        try
        {
            _ = _Timer.Change(_Time.GetElapsedTime(0, Math.Max(0, due)), Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the check and the arm: the view is gone.
        }
    }

    /// <summary>Timer callback: records the fire time, disarms, and runs the refresh when a change is pending and the
    /// window is
    /// visible; a hidden window keeps the change pending.</summary>
    /// <param name="state">Unused.</param>
    private void _OnTimer(object? state)
    {
        Volatile.Write(ref _LastFire, _Time.GetTimestamp());
        Volatile.Write(ref _Armed, 0);
        if (_Session is { Visible: false })
        {
            return;
        }

        if (Interlocked.Exchange(ref _Pending, 0) == 1)
        {
            _ = _RunAsync();
        }
    }

    /// <summary>The window became visible: a change kept pending while hidden is refreshed now.</summary>
    private void _OnVisible()
    {
        if (Volatile.Read(ref _Pending) == 1)
        {
            Signal();
        }
    }

    /// <summary>Runs the refresh; a gone circuit ends quietly, other exceptions become one Error message (source
    /// <c>Shell</c>).</summary>
    /// <returns>A task that never faults.</returns>
    private async Task _RunAsync()
    {
        try
        {
            await _Refresh().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ObjectDisposedException
            or JSDisconnectedException
            or TaskCanceledException)
        {
            // The circuit is gone; nothing to refresh.
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _Messages?.Emit(MessageType.Error, _Source, Invariant($"A view could not refresh: {exception.Message}"), exception);
        }
    }

    /// <summary>Stops the timer and the visibility subscription; later signals do nothing.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 1)
        {
            return;
        }

        if (_Session is not null)
        {
            _Session.BecameVisible -= _OnVisible;
        }

        _Timer.Dispose();
    }
}
