// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>Cuts a list snapshot into pages bounded by agent.pageRows and agent.pageDataSize, with tamper-proof
/// cursors.</summary>
/// <remarks>
/// Security: a cursor comes back from an untrusted caller. Mitigation: it carries the list's version and position (or,
/// for a
/// list read by key, the key of the last entry) and an HMAC-SHA256 tag (first 16 bytes) over the list name and those
/// fields,
/// keyed by 32 random bytes per process; a changed character, a cursor of another list, or one from before a change of
/// the list
/// fails with InvalidParameters naming cursor. Rejected: a plain offset (forgeable; silently skips or repeats rows
/// after a
/// change). Residual risk: cursors do not survive a restart (by design).
/// Thread-safe: the key is immutable; the limits are live holders read once per call; every buffer belongs to one call.
/// Related: <see cref="ReadPage{TEntry}"/> (the answer shape), <see cref="PageParameters"/> (the request shape).
/// </remarks>
public sealed class ReadPaging
{
    /// <summary>The live holder of agent.pageRows.</summary>
    private readonly Limit _PageRows;

    /// <summary>The live holder of agent.pageDataSize.</summary>
    private readonly Limit _PageDataSize;

    /// <summary>The options the page bytes are measured with.</summary>
    private readonly JsonSerializerOptions _Options;

    /// <summary>Creates the pager of one composition; the composition owns the one instance.</summary>
    /// <param name="pageRows">The live holder of agent.pageRows.</param>
    /// <param name="pageDataSize">The live holder of agent.pageDataSize.</param>
    /// <param name="options">The options the pipeline serializes results with.</param>
    internal ReadPaging(Limit pageRows, Limit pageDataSize, JsonSerializerOptions options)
    {
        _PageRows = pageRows;
        _PageDataSize = pageDataSize;
        _Options = options;
    }

    #region Cursor layout

    /// <summary>The bytes of a cursor: format (1), version or key (8), position (4), tag (16).</summary>
    private const int _CursorBytes = 29;

    /// <summary>The Base64Url characters of a cursor (29 bytes, no padding).</summary>
    private const int _CursorChars = 39;

    /// <summary>Where the tag starts; the bytes before it are tagged.</summary>
    private const int _TagOffset = 13;

    /// <summary>The bytes of the tag kept in the cursor.</summary>
    private const int _TagBytes = 16;

    /// <summary>The format byte of a cursor by version and position (<see cref="TryPage{TEntry}"/>).</summary>
    private const byte _IndexFormat = 1;

    /// <summary>The format byte of a cursor by key (<see cref="TryPageByKey{TEntry}"/>).</summary>
    private const byte _KeyFormat = 2;

    /// <summary>The longest list name. List names are constants of the base; the bound keeps the tag input on the
    /// stack.</summary>
    private const int _MaxListName = 64;

    /// <summary>The one sentence of every refused cursor; it reveals nothing about which check failed.</summary>
    private const string _CursorSentence = "The cursor does not belong to this list or the list changed since; read again without a cursor.";

    #endregion

    /// <summary>The per-process key of the cursor tags.</summary>
    private readonly byte[] _Key = RandomNumberGenerator.GetBytes(32);

    /// <summary>Returns the page that starts at <paramref name="cursor"/> (or at the start), at most
    /// <paramref name="pageSize"/> rows.</summary>
    /// <typeparam name="TEntry">The entry type.</typeparam>
    /// <param name="listName">A stable name of the list, for example <c>jobs</c>; part of the tag; at most 64
    /// characters.</param>
    /// <param name="version">The list's version when <paramref name="all"/> was read.</param>
    /// <param name="all">The snapshot of the whole list, already filtered.</param>
    /// <param name="pageSize">Optional row count, 1 to the ceiling of agent.pageRows.</param>
    /// <param name="cursor">Optional cursor of a previous page of the same list.</param>
    /// <param name="page">The page when the method returns <see langword="true"/>.</param>
    /// <param name="error">InvalidParameters naming cursor or pageSize, or LimitExceeded naming
    /// agent.pageDataSize.</param>
    /// <returns><see langword="true"/> when <paramref name="page"/> is set.</returns>
    /// <exception cref="ArgumentException"><paramref name="listName"/> is empty or longer than 64 characters (a bug of
    /// the caller).</exception>
    public bool TryPage<TEntry>(string listName, long version, IReadOnlyList<TEntry> all, int? pageSize, string? cursor,
        [NotNullWhen(true)] out ReadPage<TEntry>? page, [NotNullWhen(false)] out CommandError? error)
            where TEntry : class
    {
        _CheckListName(listName);
        ArgumentNullException.ThrowIfNull(all);
        page = null;

        // 1. Rows: the caller's page size, never clamped; the ceiling of agent.pageRows otherwise.
        if (!_TryRows(pageSize, out int rows, out error))
        {
            return false;
        }

        // 2. Cursor: same list, same version, a position inside the list; anything else is one sentence.
        int start = 0;
        if (cursor is not null)
        {
            if (!_TryOpen(listName, cursor, _IndexFormat, out long cursorVersion, out int position)
                || cursorVersion != version || position < 1 || position >= all.Count)
            {
                error = _CursorError();
                return false;
            }

            start = position;
        }

        // 3. Bytes: fill the page from the start position.
        if (!_TryFill(_Indexed(all, start), rows, pageSize is not null, out List<TEntry> entries, out long lastKey,
            out bool more,
            out string? cut, out error))
        {
            return false;
        }

        // 4. Next cursor: the position after the last entry of this page, when entries remain.
        string? next = more
            ? _Seal(listName, _IndexFormat, version, checked((int)lastKey + 1))
            : null;
        page = new ReadPage<TEntry>(entries, next, cut);
        return true;
    }

    /// <summary>Returns the page of a list ordered by a strictly decreasing key that continues below the key in
    /// <paramref name="cursor"/>, so entries that arrive at the front while an agent pages never invalidate its
    /// cursor.</summary>
    /// <typeparam name="TEntry">The entry type.</typeparam>
    /// <param name="listName">A stable name of the list; part of the tag; at most 64 characters.</param>
    /// <param name="rowsBelow">Yields the entries whose key is below the given key (all entries for
    /// <see langword="null"/>),
    /// newest first, each with its key; it reads lazily, so the call costs the rows of one page, not the list.</param>
    /// <param name="pageSize">As <see cref="TryPage{TEntry}"/>.</param>
    /// <param name="cursor">Optional cursor of a previous page of the same list.</param>
    /// <param name="page">The page when the method returns <see langword="true"/>.</param>
    /// <param name="error">As <see cref="TryPage{TEntry}"/>; a cursor of another list or a changed character
    /// fails.</param>
    /// <returns><see langword="true"/> when <paramref name="page"/> is set.</returns>
    /// <exception cref="ArgumentException"><paramref name="listName"/> is empty or longer than 64 characters (a bug of
    /// the caller).</exception>
    /// <remarks>Used by messages.list (key: the message id). Entries the list removed since the previous page are
    /// simply
    /// absent; no entry appears twice, because the keys only decrease.</remarks>
    public bool TryPageByKey<TEntry>(string listName, Func<long?, IEnumerable<(long Key, TEntry Entry)>> rowsBelow,
        int? pageSize, string? cursor, [NotNullWhen(true)] out ReadPage<TEntry>? page,
        [NotNullWhen(false)] out CommandError? error) where TEntry : class
    {
        _CheckListName(listName);
        ArgumentNullException.ThrowIfNull(rowsBelow);
        page = null;

        // 1. Rows: as TryPage.
        if (!_TryRows(pageSize, out int rows, out error))
        {
            return false;
        }

        // 2. Cursor: same list and format; no version check, because a key stays valid while the list grows at the
        // front.
        long? below = null;
        if (cursor is not null)
        {
            if (!_TryOpen(listName, cursor, _KeyFormat, out long key, out int position) || position != 0)
            {
                error = _CursorError();
                return false;
            }

            below = key;
        }

        // 3. Bytes: the rows below the key, one row read ahead to know whether more follow.
        if (!_TryFill(rowsBelow(below), rows, pageSize is not null, out List<TEntry> entries, out long lastKey,
            out bool more,
            out string? cut, out error))
        {
            return false;
        }

        // 4. Next cursor: the key of the last entry of this page.
        string? next = more
            ? _Seal(listName, _KeyFormat, lastKey, 0)
            : null;
        page = new ReadPage<TEntry>(entries, next, cut);
        return true;
    }

    #region Steps

    /// <summary>Checks the list name of a caller of the base.</summary>
    /// <param name="listName">The name.</param>
    /// <exception cref="ArgumentException">Empty or longer than 64 characters.</exception>
    private static void _CheckListName(string listName)
    {
        ArgumentException.ThrowIfNullOrEmpty(listName);
        if (listName.Length > _MaxListName)
        {
            throw new ArgumentException(Invariant($"A list name has at most {_MaxListName} characters."), nameof(listName));
        }
    }

    /// <summary>The rows of this page: the caller's size (1 to the ceiling) or the ceiling.</summary>
    /// <param name="pageSize">The caller's size, or null.</param>
    /// <param name="rows">The rows of this page.</param>
    /// <param name="error">The refusal naming pageSize.</param>
    /// <returns><see langword="true"/> when <paramref name="rows"/> is set.</returns>
    private bool _TryRows(int? pageSize, out int rows, [NotNullWhen(false)] out CommandError? error)
    {
        long ceiling = _PageRows.Ceiling;
        int most = ceiling >= int.MaxValue
            ? int.MaxValue
            : (int)ceiling;
        if (pageSize is { } size)
        {
            if (size < 1)
            {
                rows = 0;
                error = new CommandError(CommandErrorCode.InvalidParameters, "pageSize must be at least 1.", "pageSize");
                return false;
            }

            if (size > most)
            {
                rows = 0;
                error = new CommandError(CommandErrorCode.InvalidParameters,
                    Invariant($"pageSize {size} is above agent.pageRows {BaseAppLimits.AgentPageRows.Format(_PageRows.Value)}."), "pageSize");
                return false;
            }

            rows = size;
            error = null;
            return true;
        }

        rows = most;
        error = null;
        return true;
    }

    /// <summary>Fills one page: stops at the row count, before the entry that would pass the byte ceiling, or at the
    /// end.</summary>
    /// <typeparam name="TEntry">The entry type.</typeparam>
    /// <param name="rows">The rows with their keys (the position for an indexed list).</param>
    /// <param name="most">The row count of this page.</param>
    /// <param name="bySize">Whether the caller's page size set <paramref name="most"/>.</param>
    /// <param name="entries">The entries of the page.</param>
    /// <param name="lastKey">The key of the last entry; -1 when the page is empty.</param>
    /// <param name="more">Whether at least one row follows the page.</param>
    /// <param name="cut">The sentence of an early end, or null.</param>
    /// <param name="error">LimitExceeded naming agent.pageDataSize for one entry above the ceiling.</param>
    /// <returns><see langword="false"/> with <paramref name="error"/> set.</returns>
    /// <remarks>Page bytes are the sum of the entries' compact JSON sizes (brackets and commas not counted). Overflow:
    /// the sum
    /// only grows while it stays at or below the ceiling, and the comparison subtracts instead of adding, so it cannot
    /// wrap even
    /// when the limit is off. Perf: one buffer and one writer per call, reset per entry.</remarks>
    private bool _TryFill<TEntry>(IEnumerable<(long Key, TEntry Entry)> rows, int most, bool bySize,
        out List<TEntry> entries,
        out long lastKey, out bool more, out string? cut, [NotNullWhen(false)] out CommandError? error)
            where TEntry : class
    {
        JsonTypeInfo<TEntry> info = (JsonTypeInfo<TEntry>)_Options.GetTypeInfo(typeof(TEntry));
        LimitValue sizeValue = _PageDataSize.Value;
        long ceiling = sizeValue.Ceiling;
        entries = [];
        lastKey = -1;
        more = false;
        cut = null;
        error = null;

        ArrayBufferWriter<byte> buffer = new(256);
        using Utf8JsonWriter writer = new(buffer);
        long sum = 0;
        foreach ((long key, TEntry entry) in rows)
        {
            // The row count ended the page; this row is the read-ahead that proves more follow.
            if (entries.Count == most)
            {
                more = true;
                cut = bySize
                    ? Invariant($"Page ends at pageSize {most}. Read on with the cursor.")
                    : Invariant($"Page cut at {most} rows: agent.pageRows is {BaseAppLimits.AgentPageRows.Format(_PageRows.Value)}. Read on with the cursor.");
                return true;
            }

            // Measure this entry alone.
            buffer.ResetWrittenCount();
            writer.Reset(buffer);
            JsonSerializer.Serialize(writer, entry, info);
            writer.Flush();
            long size = buffer.WrittenCount;
            if (size > ceiling)
            {
                error = new CommandError(CommandErrorCode.LimitExceeded, BaseAppLimits.HitMessage(BaseAppLimits
                    .AgentPageDataSize,
                    Invariant($"One entry is {BaseAppLimits.AgentPageDataSize.Format(LimitValue.Of(size))}"), sizeValue),
                        BaseAppLimits.AgentPageDataSize.Key);
                return false;
            }

            // The byte ceiling ends the page before this entry.
            if (size > ceiling - sum)
            {
                string limit = BaseAppLimits.AgentPageDataSize.Format(sizeValue);
                more = true;
                cut = Invariant($"Page cut before {limit}: agent.pageDataSize is {limit}. Read on with the cursor.");
                return true;
            }

            sum += size;
            entries.Add(entry);
            lastKey = key;
        }

        return true;
    }

    /// <summary>The rows of an indexed list from <paramref name="start"/>, keyed by their position.</summary>
    /// <typeparam name="TEntry">The entry type.</typeparam>
    /// <param name="all">The list.</param>
    /// <param name="start">The first position.</param>
    /// <returns>The rows, read lazily.</returns>
    private static IEnumerable<(long Key, TEntry Entry)> _Indexed<TEntry>(IReadOnlyList<TEntry> all, int start)
    {
        for (int index = start; index < all.Count; index++)
        {
            yield return (index, all[index]);
        }
    }

    /// <summary>The refusal of a cursor.</summary>
    /// <returns>InvalidParameters naming cursor.</returns>
    private static CommandError _CursorError() => new(CommandErrorCode.InvalidParameters, _CursorSentence, "cursor");

    #endregion

    #region Cursor

    /// <summary>Builds a cursor: format, value, position, tag; Base64Url without padding.</summary>
    /// <param name="listName">The list.</param>
    /// <param name="format">The format byte.</param>
    /// <param name="value">The version (format 1) or the key (format 2).</param>
    /// <param name="position">The next position (format 1) or 0.</param>
    /// <returns>The cursor text.</returns>
    private string _Seal(string listName, byte format, long value, int position)
    {
        Span<byte> bytes = stackalloc byte[_CursorBytes];
        bytes[0] = format;
        BinaryPrimitives.WriteInt64LittleEndian(bytes[1..9], value);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[9.._TagOffset], position);
        _Tag(listName, bytes[.._TagOffset], bytes[_TagOffset..]);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>Opens a cursor of one format and checks its tag in constant time.</summary>
    /// <param name="listName">The list it must belong to.</param>
    /// <param name="cursor">The text from the caller.</param>
    /// <param name="format">The format it must have.</param>
    /// <param name="value">The version or key.</param>
    /// <param name="position">The position.</param>
    /// <returns><see langword="false"/> for any other length, format, or tag.</returns>
    private bool _TryOpen(string listName, string cursor, byte format, out long value, out int position)
    {
        value = 0;
        position = 0;
        Span<byte> bytes = stackalloc byte[_CursorBytes];
        if (cursor.Length != _CursorChars || !Base64Url.TryDecodeFromChars(cursor, bytes, out int written) || written
            != _CursorBytes
            || bytes[0] != format)
        {
            return false;
        }

        Span<byte> expected = stackalloc byte[_TagBytes];
        _Tag(listName, bytes[.._TagOffset], expected);
        if (!CryptographicOperations.FixedTimeEquals(expected, bytes[_TagOffset..]))
        {
            return false;
        }

        value = BinaryPrimitives.ReadInt64LittleEndian(bytes[1..9]);
        position = BinaryPrimitives.ReadInt32LittleEndian(bytes[9.._TagOffset]);
        return true;
    }

    /// <summary>Computes the 16-byte tag over the list name and the cursor fields.</summary>
    /// <param name="listName">The list (at most 64 characters, so its UTF-8 fits the stack buffer).</param>
    /// <param name="fields">The 13 tagged bytes.</param>
    /// <param name="tag">Receives the first 16 bytes of the HMAC.</param>
    private void _Tag(string listName, ReadOnlySpan<byte> fields, Span<byte> tag)
    {
        Span<byte> input = stackalloc byte[(_MaxListName * 3) + _TagOffset];
        int nameBytes = Encoding.UTF8.GetBytes(listName, input);
        fields.CopyTo(input[nameBytes..]);
        Span<byte> full = stackalloc byte[HMACSHA256.HashSizeInBytes];
        _ = HMACSHA256.HashData(_Key, input[..(nameBytes + _TagOffset)], full);
        full[.._TagBytes].CopyTo(tag);
    }

    #endregion
}
