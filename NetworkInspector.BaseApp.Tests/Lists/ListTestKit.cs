// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>A logger that keeps every line. Thread-safe: a concurrent queue.</summary>
internal sealed class RecordingLogger : ILogger
{
    /// <summary>The lines: level, event id, text.</summary>
    public ConcurrentQueue<(LogLevel Level, int Id, string Text)> Entries { get; } = new();

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState,
        Exception?, string> formatter) =>
        Entries.Enqueue((logLevel, eventId.Id, formatter(state, exception)));
}

/// <summary>Row heights that alternate 20 and 40 px (even rows 20, odd rows 40); measured mode in the layout
/// tests.</summary>
internal sealed class AlternatingHeights : IRowHeights
{
    /// <inheritdoc/>
    public double EstimatedHeight(long row) => row % 2 == 0
        ? 20
        : 40;

    /// <inheritdoc/>
    public double ScrollFraction(ListPosition position, long count, double viewportPx)
    {
        double total = (count / 2 * 60) + (count % 2 * 20);
        double top = (position.Row / 2 * 60) + (position.Row % 2 * 20) + position.Offset;
        return Math.Clamp(top / Math.Max(1, total - viewportPx), 0, 1);
    }

    /// <inheritdoc/>
    public ListPosition FromScrollFraction(double fraction, long count, double viewportPx) =>
        new(Math.Min(count - 1, (long)(fraction * count)), 0);

    /// <inheritdoc/>
    public void Report(long firstRow, ReadOnlySpan<double> measuredPx)
    {
        // Fixed alternation: nothing to learn.
    }
}

/// <summary>A row source of <see cref="long"/> rows (row i holds i) whose reads wait on gates the test opens.</summary>
/// <remarks>Thread safety: the test drives it on one thread; a read completes on the thread that opens its gate (the
/// continuations run inline, so the cache's completion runs on the test's thread).</remarks>
internal sealed class GatedSource : RowSource<long>
{
    /// <summary>The reads waiting, in start order.</summary>
    private readonly List<GatedRead> _Waiting = [];

    /// <summary>Creates the source.</summary>
    /// <param name="count">The rows.</param>
    internal GatedSource(long count)
        : base(new RecordingSink()) => CountNow = count;

    /// <summary>The rows now.</summary>
    internal long CountNow { get; set; }

    /// <summary>The generation now.</summary>
    internal long GenerationNow { get; set; }

    /// <summary>The reads started so far.</summary>
    internal List<GatedRead> Started { get; } = [];

    /// <summary>The reads waiting now.</summary>
    internal IReadOnlyList<GatedRead> Waiting => _Waiting;

    /// <summary>The value rows hold: <c>row + offset</c> (a replace changes the offset).</summary>
    internal long ValueOffset { get; set; }

    /// <inheritdoc/>
    public override long Count => CountNow;

    /// <inheritdoc/>
    public override long Generation => GenerationNow;

    /// <summary>Raises a notice of the current count and generation.</summary>
    /// <param name="replaced">Whether rows were replaced.</param>
    internal void Notify(bool replaced) => RaiseChanged(new RowSourceChange(CountNow, GenerationNow, replaced));

    /// <summary>Opens the gate of every waiting read: each fills its rows and completes.</summary>
    internal void OpenAll()
    {
        foreach (GatedRead read in _Waiting.ToArray())
        {
            Open(read);
        }
    }

    /// <summary>Opens one read's gate.</summary>
    /// <param name="read">The read.</param>
    internal void Open(GatedRead read)
    {
        _ = _Waiting.Remove(read);
        if (read.Token.IsCancellationRequested)
        {
            read.Gate.TrySetCanceled(read.Token);
            return;
        }

        Span<long> rows = read.Buffer.Span;
        int length = (int)Math.Min(rows.Length, Math.Max(0, CountNow - read.First));
        for (int i = 0; i < length; i++)
        {
            rows[i] = read.First + i + ValueOffset;
        }

        read.Gate.TrySetResult(length);
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<long> buffer, CancellationToken cancellationToken)
    {
        GatedRead read = new(first, buffer.Length, buffer, new TaskCompletionSource<int>(), cancellationToken);
        Started.Add(read);
        _Waiting.Add(read);
        return new ValueTask<int>(read.Gate.Task);
    }
}

/// <summary>One read of a <see cref="GatedSource"/>.</summary>
/// <param name="First">The first row.</param>
/// <param name="Length">The rows asked.</param>
/// <param name="Buffer">The buffer.</param>
/// <param name="Gate">Completes the read.</param>
/// <param name="Token">The read's token.</param>
internal sealed record GatedRead(long First, int Length, Memory<long> Buffer, TaskCompletionSource<int> Gate,
    CancellationToken Token);

/// <summary>A synchronous row source of <see cref="long"/> rows (row i holds i + offset), with an optional failing
/// range, a wrong
/// row count, or a hostile exception.</summary>
internal sealed class ComputedSource : RowSource<long>
{
    /// <summary>Creates the source.</summary>
    /// <param name="count">The rows.</param>
    internal ComputedSource(long count)
        : base(new RecordingSink()) => CountNow = count;

    /// <summary>The rows now.</summary>
    internal long CountNow { get; set; }

    /// <summary>The generation now.</summary>
    internal long GenerationNow { get; set; }

    /// <summary>The value offset (a replace changes it).</summary>
    internal long ValueOffset { get; set; }

    /// <summary>Reads meeting rows [first, last] throw <see cref="IOException"/> when set.</summary>
    internal (long First, long Last)? Failing { get; set; }

    /// <summary>When set, every read answers this row count.</summary>
    internal int? WrongCount { get; set; }

    /// <summary>When set, every read throws an exception whose message getter throws.</summary>
    internal bool Hostile { get; set; }

    /// <summary>The reads so far: first row and length.</summary>
    internal List<(long First, int Length)> Reads { get; } = [];

    /// <summary>A reverse index: row = value − offset.</summary>
    internal bool CanFind { get; set; } = true;

    /// <inheritdoc/>
    public override long Count => CountNow;

    /// <inheritdoc/>
    public override long Generation => GenerationNow;

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<long> buffer, CancellationToken cancellationToken)
    {
        Reads.Add((first, buffer.Length));
        if (Hostile)
        {
            return ValueTask.FromException<int>(new HostileException());
        }

        if (Failing is (long low, long high) && first <= high && first + buffer.Length > low)
        {
            return ValueTask.FromException<int>(new IOException("disk gone"));
        }

        int rows = (int)Math.Min(buffer.Length, Math.Max(0, CountNow - first));
        Span<long> target = buffer.Span;
        for (int i = 0; i < rows; i++)
        {
            target[i] = first + i + ValueOffset;
        }

        return ValueTask.FromResult(WrongCount ?? rows);
    }

    /// <inheritdoc/>
    public override bool TryFind(long item, out long row)
    {
        row = item - ValueOffset;
        bool found = CanFind && row >= 0 && row < CountNow;
        row = found
            ? row
            : -1;
        return found;
    }
}

/// <summary>An exception whose message getter throws (owner code at its most hostile).</summary>
internal sealed class HostileException : Exception
{
    /// <inheritdoc/>
    public override string Message => throw new InvalidOperationException("no message for you");
}

/// <summary>Live limit holders for the list tests.</summary>
internal static class ListLimits
{
    /// <summary>A live <c>ui.listReadsParallel</c> at a value (null for off).</summary>
    /// <param name="value">The value, or null for off.</param>
    /// <returns>The holder.</returns>
    internal static Limit Reads(long? value)
    {
        LimitWriter writer = new(BaseAppLimits.UiListReadsParallel);
        if (!writer.TrySet(value is long set ? LimitValue.Of(set) : LimitValue.Off, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return writer.Limit;
    }
}
