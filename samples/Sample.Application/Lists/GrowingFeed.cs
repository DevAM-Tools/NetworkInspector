// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>
/// The sample's growing list: one <see cref="GrowingStore{T}"/> of <see cref="int"/> (row i holds i + 1; 4 bytes per
/// row keep
/// 100,000,000 rows at 400 MB) and its one writer, a loop on a 10 ms timer that appends <c>rate × elapsed − written</c>
/// rows.
/// </summary>
/// <remarks>Thread safety: the store allows one writer only, so every append (the loop and <see cref="PrefillAsync"/>)
/// runs under
/// one <see cref="SemaphoreSlim"/>; the rate and the pause flag are single words read and written with
/// <see cref="Volatile"/>.
/// The count never passes <see cref="int.MaxValue"/> (the value type).</remarks>
public sealed class GrowingFeed : IDisposable
{
    /// <summary>Rows per append batch (one reused buffer).</summary>
    private const int _Batch = 65_536;

    /// <summary>The store.</summary>
    private readonly GrowingStore<int> _Store = new();

    /// <summary>Guards the one writer.</summary>
    private readonly SemaphoreSlim _Writer = new(1, 1);

    /// <summary>The reused append buffer.</summary>
    private readonly int[] _Buffer = new int[_Batch];

    /// <summary>Ends the loop.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The rows per second.</summary>
    private long _Rate;

    /// <summary>1 while paused.</summary>
    private int _Paused;

    /// <summary>1 after the loop started.</summary>
    private int _Started;

    /// <summary>Creates the feed and its row source (notices every 100 ms).</summary>
    /// <param name="composition">The composition (its message sink).</param>
    public GrowingFeed(CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        Source = new GrowingStoreRowSource<int>(_Store, TimeSpan.FromMilliseconds(100), composition.Messages);
    }

    /// <summary>The row source of the store.</summary>
    public GrowingStoreRowSource<int> Source { get; }

    /// <summary>The rows per second: 0, 10,000, or 1,000,000 on the page.</summary>
    public long Rate => Volatile.Read(ref _Rate);

    /// <summary>Whether the writer is paused.</summary>
    public bool Paused => Volatile.Read(ref _Paused) == 1;

    /// <summary>Sets the rate and starts the loop on first use.</summary>
    /// <param name="rowsPerSecond">0 to 10,000,000.</param>
    /// <exception cref="ArgumentOutOfRangeException">A rate outside the range.</exception>
    public void SetRate(long rowsPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowsPerSecond);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowsPerSecond, 10_000_000);
        Volatile.Write(ref _Rate, rowsPerSecond);
        if (Interlocked.Exchange(ref _Started, 1) == 0)
        {
            _ = _RunAsync(_Stop.Token);
        }
    }

    /// <summary>Pauses the writer (the reversed view freezes the count).</summary>
    public void Pause() => Volatile.Write(ref _Paused, 1);

    /// <summary>Resumes the writer; the rows of the pause are not caught up.</summary>
    public void Resume() => Volatile.Write(ref _Paused, 0);

    /// <summary>Appends rows until the store holds <paramref name="rows"/> (never past
    /// <see cref="int.MaxValue"/>).</summary>
    /// <param name="rows">The rows to hold.</param>
    /// <param name="cancellationToken">Cancels the prefill between batches.</param>
    /// <returns>A task.</returns>
    public async Task PrefillAsync(long rows, CancellationToken cancellationToken)
    {
        long target = Math.Min(rows, int.MaxValue);
        await _Writer.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (_Store.Count < target)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _Append((int)Math.Min(_Batch, target - _Store.Count));
            }
        }
        finally
        {
            _ = _Writer.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _Stop.Cancel();
        Source.Dispose();
        _Stop.Dispose();
    }

    /// <summary>The writer loop: every 10 ms the rows the rate asks for since the last change of rate or
    /// pause.</summary>
    /// <param name="cancellationToken">Ends the loop.</param>
    /// <returns>A task that never faults.</returns>
    private async Task _RunAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(10));
        Stopwatch clock = Stopwatch.StartNew();
        long rate = -1;
        long written = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                // A new rate or a pause restarts the count, so a pause is never caught up in one burst.
                long now = Rate;
                if (now != rate || Paused)
                {
                    rate = now;
                    written = 0;
                    clock.Restart();
                    continue;
                }

                long due = (long)(rate * clock.Elapsed.TotalSeconds) - written;
                if (due <= 0)
                {
                    continue;
                }

                await _Writer.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    long room = int.MaxValue - _Store.Count;
                    long rows = Math.Min(due, room);
                    while (rows > 0)
                    {
                        int batch = (int)Math.Min(_Batch, rows);
                        _Append(batch);
                        rows -= batch;
                    }

                    written += due;
                }
                finally
                {
                    _ = _Writer.Release();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The process ends.
        }
    }

    /// <summary>Appends <paramref name="rows"/> rows (the writer is held).</summary>
    /// <param name="rows">1 to the batch size.</param>
    private void _Append(int rows)
    {
        long next = _Store.Count + 1;
        Span<int> batch = _Buffer.AsSpan(0, rows);
        for (int i = 0; i < rows; i++)
        {
            batch[i] = (int)(next + i);
        }

        _Store.AppendRange(batch);
    }
}
