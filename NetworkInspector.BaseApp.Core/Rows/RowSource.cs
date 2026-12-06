// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Rows;

/// <summary>A notice of a row source: the count it read and the generation of the store it read it from.</summary>
/// <param name="Count">The count.</param>
/// <param name="Generation">The generation; +1 on every replace.</param>
/// <param name="Replaced">Whether the rows were replaced (a view starts over) rather than appended to.</param>
public readonly record struct RowSourceChange(long Count, long Generation, bool Replaced);

/// <summary>
/// The rows a virtual list shows: a count, a generation, a bounded read, and change notices. A list reads only below
/// the count of
/// the notice it acts on and starts over when the generation changes.
/// </summary>
/// <typeparam name="TItem">The row type.</typeparam>
/// <remarks>Thread safety: implementations are thread-safe for many readers; <see cref="Changed"/> may be raised from a
/// timer
/// thread and from the thread that replaces the rows, so a notice of an older generation can arrive after the notice of
/// a
/// replace: a view ignores notices whose generation is below the one it shows. A throwing handler gives one Error per
/// source and
/// run and never stops the other handlers.</remarks>
public abstract class RowSource<TItem>
{
    /// <summary>Where a throwing handler is reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>1 after the first throwing handler was reported.</summary>
    private int _Reported;

    /// <summary>Creates a source whose failing <see cref="Changed"/> handlers are reported to
    /// <paramref name="messages"/>.</summary>
    /// <param name="messages">The message sink.</param>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    protected RowSource(IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        _Messages = messages;
    }

    /// <summary>The number of rows now.</summary>
    public abstract long Count { get; }

    /// <summary>The generation now; +1 on every replace of the rows.</summary>
    public abstract long Generation { get; }

    /// <summary>Copies rows from <paramref name="first"/> on.</summary>
    /// <param name="first">The first row.</param>
    /// <param name="buffer">Where the rows go.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>How many rows were copied.</returns>
    public abstract ValueTask<int> ReadAsync(long first, Memory<TItem> buffer, CancellationToken cancellationToken);

    /// <summary>Finds the row of an item; a source without a reverse index answers false.</summary>
    /// <param name="item">The item.</param>
    /// <param name="row">The row, or -1.</param>
    /// <returns><see langword="true"/> when found.</returns>
    public virtual bool TryFind(TItem item, out long row)
    {
        row = -1;
        return false;
    }

    /// <summary>Raised when rows were appended or replaced.</summary>
    public event EventHandler<RowSourceChange>? Changed;

    /// <summary>Raises <see cref="Changed"/>: each handler in its own try; a throwing handler gives one Error per
    /// source and run.</summary>
    /// <param name="change">The notice.</param>
    protected void RaiseChanged(RowSourceChange change)
    {
        foreach (Delegate handler in Changed?.GetInvocationList() ?? [])
        {
            try
            {
                ((EventHandler<RowSourceChange>)handler)(this, change);
            }
            catch (Exception exception)
            {
                // Catch everything: one view's handler must not stop the notices of the others.
                if (Interlocked.Exchange(ref _Reported, 1) == 0)
                {
                    _Messages.Emit(MessageType.Error, "rows", Invariant($"A handler of a row source failed: {SafeExceptionText.Message(exception)}"),
                        exception);
                }
            }
        }
    }
}
