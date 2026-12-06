// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>
/// The growing list as the page shows it: forward, it is the feed's source; <see cref="Reverse"/> pauses the writer,
/// freezes the
/// count, and replaces the rows by the frozen rows in reverse order; <see cref="Restore"/> goes back and resumes the
/// writer.
/// </summary>
/// <remarks>Thread safety: thread-safe; the state is one immutable snapshot swapped with <see cref="Volatile"/>.
/// Notices of the
/// feed are forwarded only while forward, with this source's generation.</remarks>
public sealed class ReversibleGrowingSource : RowSource<int>, IDisposable
{
    /// <summary>The feed.</summary>
    private readonly GrowingFeed _Feed;

    /// <summary>The state now.</summary>
    private _State _Now = new(false, 0, 0);

    /// <summary>Creates the view of the feed.</summary>
    /// <param name="feed">The feed.</param>
    /// <param name="messages">Where a failing notice handler is reported.</param>
    public ReversibleGrowingSource(GrowingFeed feed, IMessageSink messages)
        : base(messages)
    {
        ArgumentNullException.ThrowIfNull(feed);
        _Feed = feed;
        _Feed.Source.Changed += _OnFeedChanged;
    }

    /// <inheritdoc/>
    public override long Count => Volatile.Read(ref _Now) is { Reversed: true } state
        ? state.Frozen
        : _Feed.Source.Count;

    /// <inheritdoc/>
    public override long Generation => Volatile.Read(ref _Now).Generation;

    /// <summary>Whether the rows are reversed.</summary>
    public bool Reversed => Volatile.Read(ref _Now).Reversed;

    /// <summary>Pauses the writer and shows the rows in reverse order.</summary>
    public void Reverse()
    {
        _Feed.Pause();
        _State state = Volatile.Read(ref _Now);
        _State next = new(true, _Feed.Source.Count, state.Generation + 1);
        Volatile.Write(ref _Now, next);
        RaiseChanged(new RowSourceChange(next.Frozen, next.Generation, true));
    }

    /// <summary>Shows the rows forward again and resumes the writer.</summary>
    public void Restore()
    {
        _State state = Volatile.Read(ref _Now);
        Volatile.Write(ref _Now, new _State(false, 0, state.Generation + 1));
        _Feed.Resume();
        RaiseChanged(new RowSourceChange(_Feed.Source.Count, state.Generation + 1, true));
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(long first, Memory<int> buffer, CancellationToken cancellationToken)
    {
        _State state = Volatile.Read(ref _Now);
        if (!state.Reversed)
        {
            return await _Feed.Source.ReadAsync(first, buffer, cancellationToken).ConfigureAwait(false);
        }

        // Reversed row i is forward row frozen − 1 − i: read the forward block and turn it around.
        if (first < 0 || first >= state.Frozen)
        {
            return 0;
        }

        int rows = (int)Math.Min(buffer.Length, state.Frozen - first);
        long forward = state.Frozen - first - rows;
        int read = await _Feed.Source.ReadAsync(forward, buffer[..rows], cancellationToken).ConfigureAwait(false);
        buffer.Span[..read].Reverse();
        return read;
    }

    /// <inheritdoc/>
    public override bool TryFind(int item, out long row)
    {
        _State state = Volatile.Read(ref _Now);
        long count = state.Reversed
            ? state.Frozen
            : _Feed.Source.Count;
        row = state.Reversed
            ? count - item
            : item - 1L;
        bool found = row >= 0 && row < count;
        row = found
            ? row
            : -1;
        return found;
    }

    /// <inheritdoc/>
    public void Dispose() => _Feed.Source.Changed -= _OnFeedChanged;

    /// <summary>Forwards a notice of the feed while forward.</summary>
    /// <param name="sender">The feed's source.</param>
    /// <param name="change">The notice.</param>
    private void _OnFeedChanged(object? sender, RowSourceChange change)
    {
        _State state = Volatile.Read(ref _Now);
        if (!state.Reversed)
        {
            RaiseChanged(new RowSourceChange(change.Count, state.Generation, false));
        }
    }

    /// <summary>One immutable state.</summary>
    /// <param name="Reversed">Whether reversed.</param>
    /// <param name="Frozen">The frozen count while reversed.</param>
    /// <param name="Generation">The generation of this source.</param>
    private sealed record _State(bool Reversed, long Frozen, long Generation);
}
