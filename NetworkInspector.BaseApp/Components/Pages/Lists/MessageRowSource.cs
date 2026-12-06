// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages.Lists;

/// <summary>What the Messages list is filtered by: a text matcher and, per chip group, the pressed values (types; one
/// source; one
/// instance). An entry passes when every part passes; a part without a value passes every entry.</summary>
/// <remarks>Immutable; thread-safe (a <see cref="TextMatcher"/> is). The page builds a new one for every change of its
/// filter bar, so a
/// reference compare tells the row source whether the filter changed. Security: the text and the values come from a
/// person or from
/// the window's stored filter (<see cref="NarrowBar"/> bounds and restores them); the text matches through the matcher
/// the bar built
/// and checked (a pattern in linear time), the values as plain characters.</remarks>
/// <seealso cref="MessageRowSource"/>
/// <seealso cref="NarrowState"/>
internal sealed class MessageNarrowing
{
    #region Parts

    /// <summary>Whether each type is pressed, by the type's value (Error, Warning, Info).</summary>
    private readonly bool[] _Types = new bool[3];

    /// <summary>Whether any type is pressed; none pressed passes every type.</summary>
    private readonly bool _AnyType;

    /// <summary>Creates a filter.</summary>
    /// <param name="matcher">The text matcher of the bar (<see cref="NarrowState.Matcher"/>), or null when the text
    /// hides nothing.</param>
    /// <param name="types">The pressed types; empty for any type.</param>
    /// <param name="source">The pressed source, or null for any source.</param>
    /// <param name="instance">The pressed instance text (<c>kind:instance</c>), or null for any instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="types"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A type is no declared value (a bug of the page: the bar offers
    /// only the declared
    /// types).</exception>
    internal MessageNarrowing(TextMatcher? matcher, IReadOnlyCollection<MessageType> types, string? source,
        string? instance)
    {
        ArgumentNullException.ThrowIfNull(types);
        foreach (MessageType type in types)
        {
            if (!Enum.IsDefined(type))
            {
                throw new ArgumentOutOfRangeException(nameof(types), type, "The message type is not declared.");
            }

            _Types[(int)type] = true;
            _AnyType = true;
        }

        Matcher = matcher;
        Source = source;
        Instance = instance;
        IsEmpty = matcher is null && !_AnyType && source is null && instance is null;
    }

    /// <summary>Nothing filtered: every entry passes.</summary>
    internal static MessageNarrowing None { get; } = new(null, [], null, null);

    /// <summary>The text matcher; null when the text hides nothing.</summary>
    internal TextMatcher? Matcher { get; }

    /// <summary>The pressed source, or null for any.</summary>
    internal string? Source { get; }

    /// <summary>The pressed instance text, or null for any.</summary>
    internal string? Instance { get; }

    /// <summary>Whether the narrowing passes every entry: no text, no type, no source, no instance.</summary>
    internal bool IsEmpty { get; }

    #endregion

    #region Parts per entry

    /// <summary>Whether one of a row's shown texts matches <see cref="Matcher"/>: its text, its source, or its
    /// exception text;
    /// always without a matcher.</summary>
    /// <param name="fields">The row's fields (<see cref="MessageView.TryReadFields"/>), read without building its
    /// entry.</param>
    /// <returns><see langword="true"/> when the text part passes the row.</returns>
    /// <remarks>Perf: up to three <see cref="TextMatcher.Matches"/> calls; no allocation in the literal modes, and a
    /// pattern asks only
    /// whether a match exists. The fields pass by reference. Sync: the shown texts <c>messages.list</c> of
    /// NetworkInspector.BaseApp.Core matches (MessageCommands: text, source, exception text); both must name the same
    /// texts, or the
    /// page and the agent read of the same filter disagree.</remarks>
    internal bool TextPasses(in MessageRowFields fields) =>
        Matcher is not { } matcher || matcher.Matches(fields.Text) || matcher.Matches(fields.Source) || matcher.Matches(
            fields.ExceptionText);

    /// <summary>Whether the type part passes a type: no type pressed, or this one is.</summary>
    /// <param name="type">The entry's type.</param>
    /// <returns><see langword="true"/> when it passes; an undeclared type passes only while no type is
    /// pressed.</returns>
    internal bool TypePasses(MessageType type) => !_AnyType || ((uint)type < (uint)_Types.Length && _Types[(int)type]);

    /// <summary>Whether the source part passes a source: none pressed, or the same text (ordinal).</summary>
    /// <param name="source">The entry's source.</param>
    /// <returns><see langword="true"/> when it passes.</returns>
    internal bool SourcePasses(string source) => Source is null || string.Equals(Source, source, StringComparison
        .Ordinal);

    /// <summary>Whether the instance part passes an instance: none pressed, or the same text (ordinal).</summary>
    /// <param name="instance">The entry's instance text, or null for none.</param>
    /// <returns><see langword="true"/> when it passes; an entry without an instance fails a pressed instance.</returns>
    internal bool InstancePasses(string? instance) => Instance is null || string.Equals(Instance, instance,
        StringComparison.Ordinal);

    #endregion
}

/// <summary>The Messages page's rows: an O(1) view of the message ring, newest first, replaced on each coalesced
/// refresh; under a
/// narrowing, the rows of that view that pass it (the narrowed index), the counts of the narrow bar's chips, and how
/// many rows the
/// narrowing hides.</summary>
/// <remarks>
/// <para>Perf: without a narrowing a refresh takes a new view (O(1), no copy of the list) and a read builds records
/// only for the rows
/// the list asks for, so the page costs the same at 10,000 and at 10,000,000 entries. A narrowed refresh costs
/// O(entries): see
/// <see cref="Refresh"/>.</para>
/// <para>Thread safety: <see cref="Count"/>, <see cref="Generation"/>, <see cref="Total"/>, <see cref="Hidden"/>, and
/// <see cref="IsNarrowed"/> read one immutable state published with <see cref="Volatile"/> (the generation advances
/// with
/// <see cref="Interlocked"/>), so any thread reads them consistently. The narrowed index and the chip counts are
/// reused between refreshes (no allocation per refresh), so <see cref="Narrow"/>, <see cref="Refresh"/>, the reads, the
/// find, and
/// the chip counts belong to the page's circuit: the window's dispatcher runs them one at a time (rejected: a new index
/// array per
/// refresh, which would let any thread read it at the cost of an array of up to <c>messages.entries</c> rows per
/// refresh).</para>
/// </remarks>
/// <seealso cref="MessageNarrowing"/>
/// <seealso cref="MessageView"/>
internal sealed class MessageRowSource : RowSource<MessageEntry>
{
    #region Configuration and state

    /// <summary>The first length of the narrowed index; it doubles when a scan needs more.</summary>
    private const int _FirstIndexLength = 256;

    /// <summary>How often at most a refresh without a narrowing rescans to keep the source and instance chips
    /// current.</summary>
    /// <remarks>TUNE: a narrowed list rescans on every change; the chips of a list without a narrowing follow within
    /// this time plus
    /// the page's half-second refresh, so a flood at ten refreshes per second costs one scan per second, not
    /// ten.</remarks>
    private static readonly TimeSpan _PresentEvery = TimeSpan.FromSeconds(1);

    /// <summary>The hub.</summary>
    private readonly MessageHub _Hub;

    /// <summary>The clock of the throttled scan without a narrowing.</summary>
    private readonly TimeProvider _Time;

    /// <summary>The rows the list reads now: the view, the shown count, the rows of the view, and whether the index
    /// narrows them.</summary>
    /// <param name="View">The view.</param>
    /// <param name="Count">The shown rows: the view's count, or the length of the narrowed index.</param>
    /// <param name="Total">The rows of the view: its count, or the rows the narrowed scan read (fewer when the ring
    /// overwrote rows
    /// during the scan).</param>
    /// <param name="Narrowed">Whether <see cref="_Index"/> maps the shown rows to rows of the view.</param>
    private sealed record ShownRows(MessageView View, long Count, long Total, bool Narrowed);

    /// <summary>The rows now (published as one reference).</summary>
    private ShownRows _Now;

    /// <summary>The generation now.</summary>
    private long _Generation;

    /// <summary>The narrowing now; <see cref="MessageNarrowing.None"/> without one.</summary>
    private MessageNarrowing _Narrowing = MessageNarrowing.None;

    /// <summary>The rows of the view that pass the narrowing, ascending; the first <see cref="ShownRows.Count"/> are
    /// valid while
    /// narrowed. Reused; grows by doubling.</summary>
    private long[] _Index = new long[_FirstIndexLength];

    /// <summary>The hub's version the last scan started from.</summary>
    private long _ScannedVersion = -1;

    /// <summary>The narrowing of the last scan, or null before the first.</summary>
    private MessageNarrowing? _ScannedNarrowing;

    /// <summary>When the last scan ran.</summary>
    private DateTimeOffset _ScannedAt = DateTimeOffset.MinValue;

    /// <summary>The scans so far; the page rebuilds its chips when it moves.</summary>
    private long _Scans;

    /// <summary>Creates the source over the hub's current view, without a narrowing.</summary>
    /// <param name="hub">The hub.</param>
    /// <param name="time">The clock of the throttled scan without a narrowing; null for
    /// <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="hub"/> is null.</exception>
    internal MessageRowSource(MessageHub hub, TimeProvider? time = null)
        : base(hub)
    {
        ArgumentNullException.ThrowIfNull(hub);
        _Hub = hub;
        _Time = time ?? TimeProvider.System;
        MessageView view = hub.View();
        _Now = new ShownRows(view, view.Count, view.Count, Narrowed: false);
    }

    /// <inheritdoc/>
    public override long Count => Volatile.Read(ref _Now).Count;

    /// <inheritdoc/>
    public override long Generation => Interlocked.Read(ref _Generation);

    /// <summary>The rows before the narrowing: the view's count, or the rows the narrowed scan read.</summary>
    internal long Total => Volatile.Read(ref _Now).Total;

    /// <summary>How many rows the narrowing hides; 0 without a narrowing.</summary>
    internal long Hidden => Volatile.Read(ref _Now) is { Narrowed: true } now
        ? now.Total - now.Count
        : 0;

    /// <summary>Whether a narrowing that hides rows is set (not <see cref="MessageNarrowing.IsEmpty"/>).</summary>
    internal bool IsNarrowed => Volatile.Read(ref _Now).Narrowed;

    /// <summary>The scans so far: moves whenever the chip counts were counted again.</summary>
    internal long Scans => _Scans;

    #endregion

    #region Narrowing and refresh

    /// <summary>Sets the narrowing and refreshes at once (<see cref="Refresh"/>).</summary>
    /// <param name="narrowing">The narrowing; null or an empty one shows every row.</param>
    internal void Narrow(MessageNarrowing? narrowing)
    {
        _Narrowing = narrowing ?? MessageNarrowing.None;
        Refresh();
    }

    /// <summary>Takes a new view of the hub, narrows it, counts the chips, and raises <c>Changed</c> with
    /// <c>Replaced = true</c>.</summary>
    /// <remarks>
    /// <para>Under a narrowing that is not empty, one pass reads the fields of each row of the view in place
    /// (<see cref="MessageView.TryReadFields"/>), keeps the passing rows in the reused index, and counts every chip
    /// (<see cref="TypeCount"/>, <see cref="SourceCounts"/>, <see cref="InstanceCounts"/>). Without a narrowing the
    /// rows are the view
    /// itself and the pass only counts the source and instance chips, at most once per <see cref="_PresentEvery"/>; the
    /// type chips then
    /// read the hub's counts.</para>
    /// <para>Cost: O(entries) per refresh that rescans, once per change of the hub or of the narrowing: a refresh with
    /// neither (the
    /// page's half-second signal) keeps the view and the index of the last scan, whose rows still read their live count
    /// and latest
    /// arrival. Perf: the pass allocates nothing per row: the fields are a struct of references to the strings the hub
    /// holds (no
    /// <see cref="MessageEntry"/> is built), the index and the count tables are reused, and a count table adds a key
    /// only for a source
    /// or instance it has not seen; a scan allocates only the published state. Reading the rows whole would build one
    /// record per row
    /// and make a flood at a raised <c>messages.entries</c> a stream of garbage per refresh. Invariant: the hub's
    /// version is read
    /// before the view, so a change during the scan moves the version past the one recorded and the next refresh scans
    /// again.</para>
    /// </remarks>
    internal void Refresh()
    {
        long version = _Hub.Version;
        MessageNarrowing narrowing = _Narrowing;
        bool narrowingChanged = !ReferenceEquals(narrowing, _ScannedNarrowing);
        bool changed = narrowingChanged || version != _ScannedVersion;
        ShownRows now = Volatile.Read(ref _Now);
        ShownRows next;
        if (!narrowing.IsEmpty)
        {
            // Nothing changed since the last narrowed scan: its view and index stay valid.
            next = changed || !now.Narrowed
                ? _ScanNarrowed(_Hub.View(), narrowing, version)
                : now;
        }
        else
        {
            MessageView view = _Hub.View();
            next = new ShownRows(view, view.Count, view.Count, Narrowed: false);

            // The source and instance chips follow the list at most once per interval, at once after a narrowing ended.
            if (changed && (narrowingChanged || _Time.GetUtcNow() - _ScannedAt >= _PresentEvery))
            {
                _ = _Scan(view, narrowing, version, keepRows: false);
            }
        }

        Volatile.Write(ref _Now, next);
        long generation = Interlocked.Increment(ref _Generation);
        RaiseChanged(new RowSourceChange(next.Count, generation, true));
    }

    /// <summary>Scans a view under a narrowing that is not empty and returns its narrowed rows.</summary>
    /// <param name="view">The view.</param>
    /// <param name="narrowing">The narrowing.</param>
    /// <param name="version">The hub's version read before the view.</param>
    /// <returns>The rows.</returns>
    private ShownRows _ScanNarrowed(MessageView view, MessageNarrowing narrowing, long version)
    {
        long total = _Scan(view, narrowing, version, keepRows: true);
        return new ShownRows(view, _Matched, total, Narrowed: true);
    }

    /// <summary>The rows the last scan kept in the index.</summary>
    private long _Matched;

    /// <summary>One pass over a view: counts every chip and, with <paramref name="keepRows"/>, keeps the passing rows
    /// in the index.</summary>
    /// <param name="view">The view.</param>
    /// <param name="narrowing">The narrowing.</param>
    /// <param name="version">The hub's version read before the view.</param>
    /// <param name="keepRows">Whether to fill the index (a narrowing that is not empty).</param>
    /// <returns>The rows read: the view's count, or fewer when the ring overwrote rows since the view was taken (the
    /// read stops at the
    /// first such row, as <see cref="MessageView.Read"/> does).</returns>
    /// <remarks>Perf: see <see cref="Refresh"/>; the loop is the hot path of a narrowed list and allocates nothing. The
    /// tables keep
    /// their capacity between scans.</remarks>
    private long _Scan(MessageView view, MessageNarrowing narrowing, long version, bool keepRows)
    {
        Array.Clear(_TypeCounts);
        _SourceCounts.Clear();
        _InstanceCounts.Clear();
        long matched = 0;
        long row = 0;
        while (row < view.Count)
        {
            // A row that reads nothing was replaced by the ring since the view was taken: the older rest is gone too.
            if (!view.TryReadFields(row, out MessageRowFields fields))
            {
                break;
            }

            if (_Tally(fields, narrowing) && keepRows)
            {
                _Keep(matched, row);
                matched++;
            }

            row++;
        }

        _Matched = matched;
        _ScannedVersion = version;
        _ScannedNarrowing = narrowing;
        _ScannedAt = _Time.GetUtcNow();
        _Scans++;
        return row;
    }

    /// <summary>Writes a passing row into the index at <paramref name="position"/>, doubling the index when it is
    /// full.</summary>
    /// <param name="position">The position, from 0; at most the index length.</param>
    /// <param name="row">The row of the view.</param>
    /// <remarks>The rows of a view are fewer than <see cref="Array.MaxLength"/> (the ring is one array), so the
    /// doubling stops at that
    /// length before the position can pass it; checked arithmetic guards the rest.</remarks>
    private void _Keep(long position, long row)
    {
        if (position == _Index.Length)
        {
            int length = (int)Math.Min(checked((long)_Index.Length * 2), Array.MaxLength);
            Array.Resize(ref _Index, length);
        }

        _Index[position] = row;
    }

    #endregion

    #region Chip counts

    /// <summary>The entries per type (by the type's value) that pass every other part of the last narrowed
    /// scan.</summary>
    private readonly long[] _TypeCounts = new long[3];

    /// <summary>Per source of the view: the entries that pass every other part of the last scan; every source of the
    /// view is a key.</summary>
    private readonly Dictionary<string, long> _SourceCounts = new(StringComparer.Ordinal);

    /// <summary>Per instance text of the view: the entries that pass every other part of the last scan; every instance
    /// of the view is
    /// a key (an entry without an instance adds none).</summary>
    private readonly Dictionary<string, long> _InstanceCounts = new(StringComparer.Ordinal);

    /// <summary>The count of a type chip: the entries of that type that pass every other narrowing (text, source,
    /// instance), never the
    /// type part itself; without a narrowing the hub's count of that type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The count, 0 or more; 0 for an undeclared type.</returns>
    internal long TypeCount(MessageType type)
    {
        if (!Volatile.Read(ref _Now).Narrowed)
        {
            MessageCounts counts = _Hub.Counts;
            return type switch
            {
                MessageType.Error => counts.Errors,
                MessageType.Warning => counts.Warnings,
                MessageType.Info => counts.Infos,
                _ => 0,
            };
        }

        return (uint)type < (uint)_TypeCounts.Length
            ? _TypeCounts[(int)type]
            : 0;
    }

    /// <summary>The source chips of the last scan: every source of the view with the count of its entries that pass
    /// every other
    /// narrowing (text, type, instance).</summary>
    /// <remarks>The table is reused by the next scan: read it on the circuit right after a refresh.</remarks>
    internal IReadOnlyDictionary<string, long> SourceCounts => _SourceCounts;

    /// <summary>The instance chips of the last scan: every instance text of the view with the count of its entries that
    /// pass every
    /// other narrowing (text, type, source).</summary>
    /// <remarks>The table is reused by the next scan: read it on the circuit right after a refresh.</remarks>
    internal IReadOnlyDictionary<string, long> InstanceCounts => _InstanceCounts;

    /// <summary>Counts one row into the chips and tells whether it passes the whole narrowing.</summary>
    /// <param name="fields">The row's fields.</param>
    /// <param name="narrowing">The narrowing.</param>
    /// <returns><see langword="true"/> when every part passes.</returns>
    /// <remarks>Invariant: a chip counts the entries that pass every other active part, not its own, so pressing a chip
    /// never zeroes
    /// its neighbours. Perf: no allocation; a table adds a key only for a value it has not seen in this scan.</remarks>
    private bool _Tally(in MessageRowFields fields, MessageNarrowing narrowing)
    {
        bool text = narrowing.TextPasses(fields);
        bool type = narrowing.TypePasses(fields.Type);
        bool source = narrowing.SourcePasses(fields.Source);
        bool instance = narrowing.InstancePasses(fields.Instance);
        if (text && source && instance && (uint)fields.Type < (uint)_TypeCounts.Length)
        {
            _TypeCounts[(int)fields.Type]++;
        }

        // Every value of the view gets its chip, also at 0, so a value stays pickable while another part hides its
        // entries.
        ref long sourceCount = ref CollectionsMarshal.GetValueRefOrAddDefault(_SourceCounts, fields.Source, out _);
        if (text && type && instance)
        {
            sourceCount++;
        }

        if (fields.Instance is { } instanceText)
        {
            ref long instanceCount = ref CollectionsMarshal.GetValueRefOrAddDefault(_InstanceCounts, instanceText,
                out _);
            if (text && type && source)
            {
                instanceCount++;
            }
        }

        return text && type && source && instance;
    }

    #endregion

    #region Reads

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(long first, Memory<MessageEntry> buffer,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(Read(first, buffer.Span));

    /// <summary>Copies the shown rows from <paramref name="first"/> on.</summary>
    /// <param name="first">The first shown row, from 0.</param>
    /// <param name="destination">Receives one entry per row.</param>
    /// <returns>The rows written; fewer at the end or at the first row the ring overwrote since the view was
    /// taken.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is negative.</exception>
    /// <remarks>Narrowed, each row maps through the index to its row of the view: one read per shown row, which the
    /// list keeps to the
    /// rows it shows.</remarks>
    internal int Read(long first, Span<MessageEntry> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ShownRows now = Volatile.Read(ref _Now);
        if (!now.Narrowed)
        {
            return now.View.Read(first, destination);
        }

        int written = 0;
        while (written < destination.Length && first + written < now.Count)
        {
            if (now.View.Read(_Index[first + written], destination.Slice(written, 1)) == 0)
            {
                break;
            }

            written++;
        }

        return written;
    }

    /// <inheritdoc/>
    /// <remarks>Narrowed, the row of the view is searched in the ascending index (O(log n)); an entry the narrowing
    /// hides is not
    /// found.</remarks>
    public override bool TryFind(MessageEntry item, out long row)
    {
        ArgumentNullException.ThrowIfNull(item);
        ShownRows now = Volatile.Read(ref _Now);
        if (!now.View.TryFindRow(item.Id, out long viewRow))
        {
            row = -1;
            return false;
        }

        if (!now.Narrowed)
        {
            row = viewRow;
            return true;
        }

        int found = Array.BinarySearch(_Index, 0, checked((int)now.Count), viewRow);
        row = found >= 0
            ? found
            : -1;
        return found >= 0;
    }

    #endregion
}
