// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Lists;

/// <summary>The state of one cached row.</summary>
internal enum RowSlot : byte
{
    /// <summary>Not read and no read running; also every row outside the cover.</summary>
    Missing,

    /// <summary>A read is running.</summary>
    Loading,

    /// <summary>Read; <see cref="RowCache{TItem}.Item"/> holds it.</summary>
    Ready,

    /// <summary>The read failed; <see cref="RowCache{TItem}.Reason"/> holds why.</summary>
    Failed,
}

/// <summary>
/// Holds the rows around one list's window, reads missing blocks from the source with at most
/// <c>ui.listReadsParallel</c> reads at
/// a time, drops reads of a range the view left or of an older generation, and splits a failed block until single rows
/// fail, so
/// one bad row never hides its neighbors.
/// </summary>
/// <typeparam name="TItem">The row type.</typeparam>
/// <remarks>
/// Not thread-safe: the owner calls it on one synchronization context; read completions resume on that context
/// (<c>ConfigureAwait(true)</c>, commented at the await). Perf: the slots are arrays of <see cref="Capacity"/> entries
/// allocated
/// once; a cover shift is one <see cref="Array.Copy(Array, int, Array, int, int)"/> per array; read buffers come from
/// <see cref="ArrayPool{T}.Shared"/> and are cleared on return when <typeparamref name="TItem"/> holds references.
/// Limit: <c>ui.listReadsParallel</c> is read once per <see cref="Pump"/>; a read beyond it waits for a running one to
/// end (no
/// message: waiting is the intended effect of the bound). A cancelled read still counts until the source returns, so a
/// source
/// that ignores cancellation never gets more reads than the bound.
/// </remarks>
/// <seealso cref="RowSource{TItem}"/>
/// <seealso cref="ListController{TItem}"/>
internal sealed class RowCache<TItem> : IDisposable
{
    /// <summary>Internal tuning: rows per read.</summary>
    internal const int BlockRows = 64;

    /// <summary>Display rule: rows kept around the window (the window, one view ahead, Trail behind).</summary>
    internal const int Capacity = 4_096;

    /// <summary>The reason of a read that answered fewer or more rows than asked.</summary>
    internal const string WrongRowCount = "The source answered a wrong row count.";

    /// <summary>Whether returned buffers must be cleared (they would keep rows alive in the shared pool).</summary>
    private static readonly bool _ClearBuffers = RuntimeHelpers.IsReferenceOrContainsReferences<TItem>();

    /// <summary>The state per slot.</summary>
    private readonly RowSlot[] _States = new RowSlot[Capacity];

    /// <summary>The row per slot (valid when Ready).</summary>
    private readonly TItem[] _Items = new TItem[Capacity];

    /// <summary>The failure reason per slot (valid when Failed).</summary>
    private readonly string?[] _Reasons = new string?[Capacity];

    /// <summary>The read length per slot: <see cref="BlockRows"/>, halved after each failure of a longer
    /// block.</summary>
    private readonly int[] _ReadLengths = new int[Capacity];

    /// <summary>The running reads.</summary>
    private readonly List<_Ticket> _Running = [];

    /// <summary>The running reads that were cancelled and have not returned yet; they do not count against the parallel
    /// bound.</summary>
    private int _CancelledRunning;

    /// <summary>The reads to cancel in one call (reused: no allocation per cover).</summary>
    private readonly List<_Ticket> _Scratch = [];

    /// <summary>The parallel bound.</summary>
    private readonly Limit _ReadsParallel;

    /// <summary>Called after an asynchronous completion changed slots (the owner re-renders).</summary>
    private readonly Action _Completed;

    /// <summary>The log.</summary>
    private readonly ILogger _Logger;

    /// <summary>The source.</summary>
    private RowSource<TItem> _Source;

    /// <summary>The first covered row.</summary>
    private long _First;

    /// <summary>The covered rows.</summary>
    private int _Length;

    /// <summary>The first visible row (read first).</summary>
    private long _VisibleFirst;

    /// <summary>The visible rows.</summary>
    private int _VisibleRows;

    /// <summary>The generation of the covered rows.</summary>
    private long _Generation = -1;

    /// <summary>Whether a pump is running (a completion inside it neither pumps nor calls back).</summary>
    private bool _Pumping;

    /// <summary>Whether a completion inside a pump asked for another round.</summary>
    private bool _PumpAgain;

    /// <summary>Whether the read failure was logged (once per list).</summary>
    private bool _LoggedFailure;

    /// <summary>Whether the cache was disposed.</summary>
    private bool _Disposed;

    /// <summary>Creates the cache of one list.</summary>
    /// <param name="source">The source.</param>
    /// <param name="readsParallel">The live <c>ui.listReadsParallel</c>.</param>
    /// <param name="completed">Called after an asynchronous read completion changed slots.</param>
    /// <param name="logger">The log.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal RowCache(RowSource<TItem> source, Limit readsParallel, Action completed, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(readsParallel);
        ArgumentNullException.ThrowIfNull(completed);
        ArgumentNullException.ThrowIfNull(logger);
        _Source = source;
        _ReadsParallel = readsParallel;
        _Completed = completed;
        _Logger = logger;
        Array.Fill(_ReadLengths, BlockRows);
    }

    /// <summary>The reads running now (cancelled ones included until the source returns).</summary>
    internal int Running => _Running.Count;

    /// <summary>The first row of the cover: the rows [<see cref="CoverFirst"/>, <see cref="CoverFirst"/> +
    /// <see cref="CoverLength"/>)
    /// are the only ones <see cref="State"/> can report other than Missing.</summary>
    /// <remarks>A caller that walks the read rows (a replace that keeps the selected items) walks this range only, at
    /// most
    /// <see cref="Capacity"/> rows, instead of a selection that may span 10^10 rows.</remarks>
    internal long CoverFirst => _First;

    /// <summary>The rows of the cover, 0 to <see cref="Capacity"/>; 0 after <see cref="Clear"/>.</summary>
    internal int CoverLength => _Length;

    /// <summary>Uses another source from now on: every read is cancelled and every slot is Missing.</summary>
    /// <param name="source">The source.</param>
    internal void SetSource(RowSource<TItem> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Clear();
        _Source = source;
        _Generation = -1;
    }

    /// <summary>Sets the rows to keep: [<paramref name="first"/>, first + <paramref name="length"/>) clamped to
    /// <paramref name="count"/> and <see cref="Capacity"/>; a new <paramref name="generation"/> cancels every read and
    /// empties all
    /// slots; otherwise kept rows move, new rows are Missing, and reads of ranges outside are cancelled.</summary>
    /// <param name="first">The first row to keep.</param>
    /// <param name="length">The rows to keep.</param>
    /// <param name="visibleFirst">The first visible row (read first).</param>
    /// <param name="visibleRows">The visible rows.</param>
    /// <param name="count">The count snapshot.</param>
    /// <param name="generation">The generation of the snapshot.</param>
    internal void Cover(long first, int length, long visibleFirst, int visibleRows, long count, long generation)
    {
        long start = Math.Clamp(first, 0, Math.Max(count, 0));
        long left = Math.Max(count, 0) - start;
        int rows = (int)Math.Min(Math.Clamp(length, 0, Capacity), left);
        if (generation != _Generation)
        {
            Clear();
            _Generation = generation;
        }
        else
        {
            _Shift(start, rows);
        }

        _First = start;
        _Length = rows;
        _VisibleFirst = visibleFirst;
        _VisibleRows = Math.Max(visibleRows, 0);

        // Reads that lie wholly outside the cover are cancelled; partly inside ones apply their inside rows.
        _CancelWhere(static (cache, ticket) => ticket.Generation != cache._Generation || !cache._Overlaps(ticket.First,
            ticket.Length));
    }

    /// <summary>Starts reads for blocks with Missing rows, visible rows first, then the rest in cover order; stops at
    /// the parallel
    /// bound.</summary>
    internal void Pump()
    {
        if (_Disposed)
        {
            return;
        }

        if (_Pumping)
        {
            _PumpAgain = true;
            return;
        }

        _Pumping = true;
        try
        {
            do
            {
                _PumpAgain = false;
                _PumpOnce();
            }
            while (_PumpAgain && !_Disposed);
        }
        finally
        {
            _Pumping = false;
        }
    }

    /// <summary>The state of a row; Missing outside the cover.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The state.</returns>
    internal RowSlot State(long row) => _TrySlot(row, out int slot)
        ? _States[slot]
        : RowSlot.Missing;

    /// <summary>The row read for <paramref name="row"/>; valid only when <see cref="State"/> is Ready.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">The row is not Ready (a caller bug).</exception>
    internal TItem Item(long row) => _TrySlot(row, out int slot) && _States[slot] == RowSlot.Ready
        ? _Items[slot]
        : throw new InvalidOperationException("The row is not read.");

    /// <summary>The failure reason of <paramref name="row"/>; null unless <see cref="State"/> is Failed.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The reason.</returns>
    internal string? Reason(long row) => _TrySlot(row, out int slot) && _States[slot] == RowSlot.Failed
        ? _Reasons[slot]
        : null;

    /// <summary>Reads a failed range again: the failed rows next to <paramref name="row"/> (the run of Failed slots it
    /// belongs to)
    /// become Missing with the full block length, then <see cref="Pump"/> runs.</summary>
    /// <param name="row">A failed row; nothing when it is not Failed.</param>
    internal void Retry(long row)
    {
        if (!_TrySlot(row, out int slot) || _States[slot] != RowSlot.Failed)
        {
            return;
        }

        // One Retry button per row, one failure per range: the whole run reads again, as a person expects.
        int first = slot;
        while (first > 0 && _States[first - 1] == RowSlot.Failed)
        {
            first--;
        }

        for (int i = first; i < _Length && _States[i] == RowSlot.Failed; i++)
        {
            _States[i] = RowSlot.Missing;
            _Reasons[i] = null;
            _ReadLengths[i] = BlockRows;
        }

        Pump();
    }

    /// <summary>Cancels every read and empties every slot.</summary>
    internal void Clear()
    {
        _CancelWhere(static (_, _) => true);

        // Cancelled reads that end later find no slot waiting: their generation or cover is gone, or the slot is
        // Missing again
        // and a newer read is started by the next pump.
        Array.Fill(_States, RowSlot.Missing);
        Array.Clear(_Items);
        Array.Clear(_Reasons);
        Array.Fill(_ReadLengths, BlockRows);
        _Length = 0;
    }

    /// <summary>Clears; no completion runs afterwards.</summary>
    public void Dispose()
    {
        if (_Disposed)
        {
            return;
        }

        Clear();
        _Disposed = true;
    }

    /// <summary>Cancels the running reads that match; a cancellation callback of the source may complete a read inline
    /// and
    /// remove it from the running list, so the matches are copied into a reused scratch list first.</summary>
    /// <param name="match">Which tickets to cancel.</param>
    private void _CancelWhere(Func<RowCache<TItem>, _Ticket, bool> match)
    {
        // Marked as pumping: a read that ends inline while cancelling must neither start reads nor call back
        // mid-change.
        bool outer = !_Pumping;
        _Pumping = true;
        try
        {
            _CancelMatches(match);
        }
        finally
        {
            if (outer)
            {
                _Pumping = false;
            }
        }
    }

    /// <summary>The body of <see cref="_CancelWhere"/>.</summary>
    /// <param name="match">Which tickets to cancel.</param>
    private void _CancelMatches(Func<RowCache<TItem>, _Ticket, bool> match)
    {
        _Scratch.Clear();
        foreach (_Ticket ticket in _Running)
        {
            if (!ticket.Cancelled && match(this, ticket))
            {
                _Scratch.Add(ticket);
            }
        }

        foreach (_Ticket ticket in _Scratch)
        {
            ticket.Cancel();
            _CancelledRunning++;
        }

        _Scratch.Clear();
    }

    /// <summary>One round of <see cref="Pump"/>.</summary>
    private void _PumpOnce()
    {
        // The visible rows first, so the view fills before the read-ahead; the end saturates near long.MaxValue.
        long visibleEnd = _VisibleRows > long.MaxValue - _VisibleFirst
            ? long.MaxValue
            : _VisibleFirst + _VisibleRows;
        if (_StartReads(Math.Max(_VisibleFirst, _First), Math.Min(visibleEnd, _First + _Length)))
        {
            _ = _StartReads(_First, _First + _Length);
        }
    }

    /// <summary>Starts reads for Missing rows of [<paramref name="from"/>, <paramref name="to"/>) until the
    /// bound.</summary>
    /// <param name="from">The first row.</param>
    /// <param name="to">The row after the last.</param>
    /// <returns><see langword="false"/> when the bound stopped it.</returns>
    private bool _StartReads(long from, long to)
    {
        for (long row = from; row < to; row++)
        {
            int slot = (int)(row - _First);
            if (_States[slot] != RowSlot.Missing)
            {
                continue;
            }

            // Live bound, read once per start (off = long.MaxValue). Perf: a read that a cover cancelled no longer
            // counts, so a fast
            // scroll over a slow source starts the rows now on screen at once. Security: cancelled reads still count
            // once they are as
            // many again as the bound, so a source that ignores its token cannot pile up reads without end.
            long ceiling = _ReadsParallel.Ceiling;
            long hardCeiling = ceiling > long.MaxValue / 2
                ? long.MaxValue
                : 2 * ceiling;
            if (_Running.Count - _CancelledRunning >= ceiling || _Running.Count >= hardCeiling)
            {
                return false;
            }

            // A block: consecutive Missing rows from here, at most the slot's read length and the cover end.
            int length = 1;
            int maximum = _ReadLengths[slot];
            while (length < maximum && row + length < _First + _Length && _States[slot + length] == RowSlot.Missing)
            {
                length++;
            }

            for (int i = 0; i < length; i++)
            {
                _States[slot + i] = RowSlot.Loading;
            }

            _Ticket ticket = new(row, length, _Generation, ArrayPool<TItem>.Shared.Rent(length));
            _Running.Add(ticket);
            _ = _ReadAsync(ticket);
            row += length - 1;
            if (_Disposed)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Runs one read and applies it.</summary>
    /// <param name="ticket">The read.</param>
    /// <returns>A task that never faults.</returns>
    private async Task _ReadAsync(_Ticket ticket)
    {
        int rows = -1;
        string? reason = null;
        bool cancelled = false;
        try
        {
            // True: the completion writes slots that only the owning context may touch.
            rows = await _Source.ReadAsync(ticket.First, ticket.Buffer.AsMemory(0, ticket.Length), ticket.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (Exception exception)
        {
            // Catch everything: the source is owner code at the boundary of the base; a failure shows on its rows with
            // Retry.
            reason = _ReasonOf(exception);
            if (!_LoggedFailure)
            {
                _LoggedFailure = true;
                ListLog.ReadFailed(_Logger, exception.GetType().Name);
            }
        }

        try
        {
            if (!cancelled && !ticket.Cancelled && !_Disposed && ticket.Generation == _Generation)
            {
                _Apply(ticket, rows, reason);
            }
        }
        finally
        {
            ArrayPool<TItem>.Shared.Return(ticket.Buffer, _ClearBuffers);
            if (ticket.Cancelled)
            {
                _CancelledRunning--;
            }

            _ = _Running.Remove(ticket);
            ticket.Dispose();
        }

        if (_Disposed)
        {
            return;
        }

        // Inside a pump (a synchronous source) the pump goes on and the caller renders; otherwise start the next reads
        // and render.
        if (_Pumping)
        {
            _PumpAgain = true;
            return;
        }

        Pump();
        _Completed();
    }

    /// <summary>Writes a completed read into the slots of the rows still covered and still waiting for it.</summary>
    /// <param name="ticket">The read.</param>
    /// <param name="rows">The rows the source answered, or -1 after an exception.</param>
    /// <param name="reason">The exception's reason, or null.</param>
    private void _Apply(_Ticket ticket, int rows, string? reason)
    {
        bool wrongCount = reason is null && (rows < 0 || rows > ticket.Length);
        for (int i = 0; i < ticket.Length; i++)
        {
            if (!_TrySlot(ticket.First + i, out int slot) || _States[slot] is not (RowSlot.Loading or RowSlot.Missing))
            {
                continue;
            }

            if (reason is null && !wrongCount && i < rows)
            {
                _States[slot] = RowSlot.Ready;
                _Items[slot] = ticket.Buffer[i];
                _Reasons[slot] = null;
                _ReadLengths[slot] = BlockRows;
            }
            else if (reason is not null && ticket.Length > 1)
            {
                // Split: read again with half the length, until single rows fail.
                _States[slot] = RowSlot.Missing;
                _ReadLengths[slot] = Math.Max(1, ticket.Length / 2);
            }
            else
            {
                _States[slot] = RowSlot.Failed;
                _Reasons[slot] = reason ?? WrongRowCount;
            }
        }
    }

    /// <summary>Moves kept slots to a new cover; new rows are Missing.</summary>
    /// <param name="first">The new first row.</param>
    /// <param name="length">The new length.</param>
    private void _Shift(long first, int length)
    {
        if (first == _First && length >= _Length)
        {
            _ClearRange(_Length, length - _Length);
            return;
        }

        // The overlap of the old and the new cover keeps its slots; Array.Copy handles the overlap in one array.
        long overlapFirst = Math.Max(first, _First);
        long overlapEnd = Math.Min(first + length, _First + _Length);
        if (overlapEnd <= overlapFirst)
        {
            _ClearRange(0, Capacity);
            return;
        }

        int from = (int)(overlapFirst - _First);
        int to = (int)(overlapFirst - first);
        int kept = (int)(overlapEnd - overlapFirst);
        Array.Copy(_States, from, _States, to, kept);
        Array.Copy(_Items, from, _Items, to, kept);
        Array.Copy(_Reasons, from, _Reasons, to, kept);
        Array.Copy(_ReadLengths, from, _ReadLengths, to, kept);
        _ClearRange(0, to);
        _ClearRange(to + kept, Capacity - (to + kept));
    }

    /// <summary>Sets slots Missing and drops their items.</summary>
    /// <param name="start">The first slot.</param>
    /// <param name="length">The slots.</param>
    private void _ClearRange(int start, int length)
    {
        if (length <= 0)
        {
            return;
        }

        Array.Fill(_States, RowSlot.Missing, start, length);
        Array.Clear(_Items, start, length);
        Array.Clear(_Reasons, start, length);
        Array.Fill(_ReadLengths, BlockRows, start, length);
    }

    /// <summary>The slot of a covered row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="slot">The slot when covered.</param>
    /// <returns><see langword="true"/> when covered.</returns>
    private bool _TrySlot(long row, out int slot)
    {
        long offset = row - _First;
        bool covered = row >= _First && offset < _Length;
        slot = covered
            ? (int)offset
            : -1;
        return covered;
    }

    /// <summary>Whether rows [<paramref name="first"/>, first + <paramref name="length"/>) meet the cover.</summary>
    /// <param name="first">The first row.</param>
    /// <param name="length">The rows.</param>
    /// <returns><see langword="true"/> when they overlap.</returns>
    private bool _Overlaps(long first, int length) => first < _First + _Length && first + length > _First;

    /// <summary>The message of a source exception, read inside its own try (a hostile getter becomes the type
    /// name).</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The reason.</returns>
    private static string _ReasonOf(Exception exception)
    {
        try
        {
            string message = exception.Message;
            return string.IsNullOrWhiteSpace(message)
                ? exception.GetType().Name
                : message;
        }
        catch (Exception)
        {
            // Catch everything: an exception's own getter is owner code too.
            return exception.GetType().Name;
        }
    }

    /// <summary>One running read: its range, generation, cancellation, and rented buffer.</summary>
    private sealed class _Ticket : IDisposable
    {
        /// <summary>Cancels the read.</summary>
        private readonly CancellationTokenSource _Cancel = new();

        /// <summary>Creates the ticket.</summary>
        /// <param name="first">The first row.</param>
        /// <param name="length">The rows.</param>
        /// <param name="generation">The generation.</param>
        /// <param name="buffer">The rented buffer.</param>
        internal _Ticket(long first, int length, long generation, TItem[] buffer)
        {
            First = first;
            Length = length;
            Generation = generation;
            Buffer = buffer;
            Token = _Cancel.Token;
        }

        /// <summary>The first row.</summary>
        internal long First { get; }

        /// <summary>The rows.</summary>
        internal int Length { get; }

        /// <summary>The generation it reads.</summary>
        internal long Generation { get; }

        /// <summary>The rented buffer.</summary>
        internal TItem[] Buffer { get; }

        /// <summary>The token handed to the source (read before the source is disposed).</summary>
        internal CancellationToken Token { get; }

        /// <summary>Whether the read was cancelled.</summary>
        internal bool Cancelled { get; private set; }

        /// <summary>Cancels the read (once).</summary>
        internal void Cancel()
        {
            if (Cancelled)
            {
                return;
            }

            Cancelled = true;
            _Cancel.Cancel();
        }

        /// <inheritdoc/>
        public void Dispose() => _Cancel.Dispose();
    }
}
