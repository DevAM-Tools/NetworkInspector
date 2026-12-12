// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>
/// The file <c>{settings}/ui-state.json</c>: the open page, the dashboard, the details shares, and the application's
/// parts, saved
/// a second after a change and at exit, restored at the start. Only a composition with a window
/// (<see cref="StartMode.Web"/>,
/// <see cref="StartMode.Desktop"/>) restores and saves: a one-shot tool or an agent-only run would overwrite newer
/// state that a
/// running window saved.
/// </summary>
/// <remarks>
/// Format: <c>{"formatVersion":1,"page":{"id":…,"parameters":{…}},"dashboard":[{"widget":1,"type":…,"share":1.0,
/// "placement":"docked","color":3,"state":{…},"stateVersion":2}],"detailsShares":{"messages":0.4},
/// "parts":{"name":…}}</c>;
/// <c>color</c>
/// is optional (1 to <see cref="DataPalette.Count"/>, written only when set), so a file without it reads as before and
/// an older
/// reader skips it. <c>state</c> and <c>stateVersion</c> are written only for a persistent widget type
/// (<see cref="PersistentWidgetType{TState}"/>) and for a type no one registered this run; a state without
/// <c>stateVersion</c> is
/// version 1. <c>detailsShares</c> is optional too (keys in ordinal order); a file without it reads as
/// <see cref="DetailsShares.Empty"/>, so the format version stays 1.
/// <para>Thread safety: saves are serialized under one lock (never holding a UI-state lock across file I/O) and
/// shutdown awaits timer drainage before the final write, so an older timer snapshot cannot overwrite a newer save or
/// the final shutdown state. The once-per-run Warning flags are atomic.</para>
/// <para>Security: the file is input a person can edit: bounded by <c>ui.stateFileSize</c> before any byte is read,
/// nesting depth
/// 64, strict typed reads of every entry. Threat: a hostile file crashes the start or exhausts memory. Rejected:
/// trusting the file
/// (it is plain text in the user's folder). Residual risk: none beyond the size limit.</para></remarks>
internal sealed class UiStateFile
{
    #region State

    /// <summary>The file name.</summary>
    internal const string FileName = "ui-state.json";

    /// <summary>The name of the kept copy of a damaged file.</summary>
    internal const string DamagedName = "ui-state.json.damaged";

    /// <summary>The format of the file.</summary>
    private const int _FormatVersion = 1;

    /// <summary>The deepest nesting read.</summary>
    private const int _MaxDepth = 64;

    /// <summary>The delay that coalesces bursts of changes into one save. Perf: tuning constant.</summary>
    private static readonly TimeSpan _SaveDelay = TimeSpan.FromSeconds(1);

    /// <summary>The source of every message.</summary>
    private const string _Source = "ui";

    /// <summary>The file.</summary>
    private readonly string _Path;

    /// <summary>Whether this run restores and saves (a window mode).</summary>
    private readonly bool _Active;

    /// <summary>Whether dashboard layout persistence is enabled for this run.</summary>
    private readonly bool _PersistDashboard;

    /// <summary>Serializes saves so an older timer write cannot overwrite a newer write or the final shutdown
    /// save.</summary>
    private readonly Lock _SaveLock = new();

    /// <summary>Set once <see cref="CloseAsync"/> finished the final save; guards against late timer callbacks from
    /// custom timers.</summary>
    private bool _Closed;

    /// <summary>The store.</summary>
    private readonly UiStateStore _Store;

    /// <summary>The pages.</summary>
    private readonly PageRegistry _Pages;

    /// <summary>The dashboard.</summary>
    private readonly DashboardState _Dashboard;

    /// <summary>The details shares per page.</summary>
    private readonly DetailsSharesState _Details;

    /// <summary>
    /// The longest page id of a restored details share; a longer key is a hostile or damaged entry. Sync: the length
    /// check
    /// of <c>page</c> in <see cref="UiCommands.ResizeDetails"/> (256), so the file keeps exactly what the command can
    /// store.</summary>
    private const int _MaxPageIdLength = 256;

    /// <summary>Live <c>ui.stateFileSize</c>.</summary>
    private readonly Limit _Limit;

    /// <summary>The hub.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>The save timer, created disabled; null outside a window mode.</summary>
    private readonly ITimer? _Timer;

    /// <summary>1 while the timer is armed.</summary>
    private int _Armed;

    /// <summary>1 after the save failure was reported.</summary>
    private int _SaveReported;

    /// <summary>Test seam: called on the saving thread after the temporary file is complete and flushed, before it
    /// replaces the file;
    /// a test holds a save here to end the run in the middle of it. Null in every run of an application.</summary>
    /// <remarks>Set before the save it holds (the test sets it, then sends the stop signal that starts the
    /// save).</remarks>
    internal Action? BeforeMove { get; set; }

    /// <summary>Test seam: replaces the file open used by <see cref="Restore"/> so tests can inject short, growing,
    /// or unreadable streams deterministically. Null in every run of an application.</summary>
    internal Func<string, Stream>? OpenRead { get; set; }

    /// <summary>Creates the file of one composition.</summary>
    /// <param name="folder">The settings root.</param>
    /// <param name="mode">How the application runs.</param>
    /// <param name="store">The store.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="dashboard">The dashboard.</param>
    /// <param name="details">The details shares per page.</param>
    /// <param name="limit">Live <c>ui.stateFileSize</c>.</param>
    /// <param name="messages">The hub.</param>
    /// <param name="time">The clock of the save timer.</param>
    /// <param name="persistDashboard">Whether the <c>"dashboard"</c> entry is restored and saved.</param>
    internal UiStateFile(string folder, StartMode mode, UiStateStore store, PageRegistry pages,
        DashboardState dashboard, DetailsSharesState details,
        Limit limit, IMessageSink messages, TimeProvider time, bool persistDashboard = true)
    {
        _Path = Path.Combine(folder, FileName);
        _Active = mode is StartMode.Web or StartMode.Desktop;
        _PersistDashboard = persistDashboard;
        _Store = store;
        _Pages = pages;
        _Dashboard = dashboard;
        _Details = details;
        _Limit = limit;
        _Messages = messages;
        if (_Active)
        {
            _Timer = time.CreateTimer(static state => ((UiStateFile)state!)._OnTimer(), this, Timeout.InfiniteTimeSpan,
                Timeout.InfiniteTimeSpan);
        }
    }

    #endregion

    #region Save

    /// <summary>Saves one second after the first change of a burst; later changes of the burst join that
    /// save.</summary>
    internal void ScheduleSave()
    {
        if (_Timer is not null && Interlocked.Exchange(ref _Armed, 1) == 0)
        {
            _ = _Timer.Change(_SaveDelay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>The timer: save now.</summary>
    private void _OnTimer()
    {
        _ = Interlocked.Exchange(ref _Armed, 0);
        SaveNow();
    }

    /// <summary>Writes the file now from the part snapshots: a temporary file, flushed, then moved into place. A
    /// failure is one
    /// Warning per run; the previous file stays.</summary>
    internal void SaveNow() => _SaveNow(closing: false);

    /// <summary>Serialized implementation of <see cref="SaveNow"/> and <see cref="CloseAsync"/>.</summary>
    /// <param name="closing">Whether this is the final shutdown save.</param>
    private void _SaveNow(bool closing)
    {
        if (!_Active)
        {
            return;
        }

        lock (_SaveLock)
        {
            if (_Closed)
            {
                return;
            }

            string temporary = Invariant($"{_Path}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (Utf8JsonWriter writer = new(stream))
                    {
                        _Write(writer);
                    }

                    stream.Flush(flushToDisk: true);
                }

                // Invariant: the file is replaced in one move, so a process that ends at any point leaves the old or
                // the new content, never a part; an end before the move leaves the temporary file, which the next
                // start deletes.
                BeforeMove?.Invoke();
                File.Move(temporary, _Path, overwrite: true);
            }
            // Top-level boundary of the timer callback: an escaping exception would end the process. A part that
            // cannot be written (NaN under strict numbers, a converter fault) is a bug of its owner and is reported
            // once like an I/O failure.
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _TryDelete(temporary);
                if (Interlocked.Exchange(ref _SaveReported, 1) == 0)
                {
                    _Messages.Emit(MessageType.Warning, _Source,
                        Invariant($"The UI state cannot be saved to {_Path}: {SafeExceptionText.Message(exception)}"), exception);
                }
            }

            if (closing)
            {
                _Closed = true;
            }
        }
    }

    /// <summary>Stops the timer at shutdown, waits for any running callback to finish, and saves once more.</summary>
    /// <returns>A task that completes after the final save.</returns>
    internal async ValueTask CloseAsync()
    {
        if (_Timer is not null)
        {
            await _Timer.DisposeAsync().ConfigureAwait(false);
        }

        _SaveNow(closing: true);
    }

    /// <summary>Writes the file content.</summary>
    /// <param name="writer">The writer.</param>
    private void _Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber("formatVersion", _FormatVersion);

        PageRef page = _Pages.OpenPage.Value;
        writer.WriteStartObject("page");
        writer.WriteString("id", page.Id);
        writer.WritePropertyName("parameters");
        _WriteRawOrNull(writer, page.ParametersJson);
        writer.WriteEndObject();

        if (_PersistDashboard)
        {
            writer.WriteStartArray("dashboard");
            foreach (DashboardColumn column in _Dashboard.Part.Value.Columns)
            {
                writer.WriteStartObject();
                writer.WriteNumber("widget", column.Widget.Value);
                writer.WriteString("type", column.TypeId);
                writer.WriteNumber("share", column.WidthShare);
                writer.WriteString("placement", column.Placement == WidgetPlacement.Detached ? "detached" : "docked");

                // The color is optional: a widget without one writes none, so a file without colors keeps its former
                // shape.
                if (column.Color is { } color)
                {
                    writer.WriteNumber("color", color);
                }

                _WriteState(writer, column);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        // Ordinal key order: the same shares always give the same file text, whatever order the commands set them in.
        writer.WriteStartObject("detailsShares");
        foreach (KeyValuePair<string, double> share in _Details.Part.Value.ByPage.OrderBy(static entry => entry.Key,
            StringComparer.Ordinal))
        {
            writer.WriteNumber(share.Key, share.Value);
        }

        writer.WriteEndObject();

        writer.WriteStartObject("parts");
        foreach ((string name, Func<(object Value, long Version)> read, Type type) in _Store.Parts)
        {
            if (name.StartsWith(UiStateStore.BasePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            writer.WritePropertyName(name);
            JsonSerializer.Serialize(writer, read().Value, BaseJson.Options.GetTypeInfo(type));
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes the state of one column and its <c>stateVersion</c>, or nothing: a plain type's state lives only
    /// while the
    /// application runs. A persistent type writes its current version, or the version the file held when the state is
    /// still that
    /// text (<see cref="DashboardColumn.KeptStateVersion"/>); a column of a type no one registered this run keeps its
    /// stored state and
    /// version, so the plugin gets its widget back later.</summary>
    /// <param name="writer">The writer, inside the column's object.</param>
    /// <param name="column">The column.</param>
    private void _WriteState(Utf8JsonWriter writer, DashboardColumn column)
    {
        int? version;
        if (_Dashboard.TryFindType(column.TypeId, out WidgetType? type))
        {
            if (!type.IsPersistent)
            {
                return;
            }

            version = column.KeptStateVersion ?? type.StoredStateVersion;
        }
        else
        {
            version = column.KeptStateVersion;
        }

        writer.WritePropertyName("state");
        _WriteRawOrNull(writer, column.StateJson);
        if (version is { } stateVersion)
        {
            writer.WriteNumber("stateVersion", stateVersion);
        }
    }

    /// <summary>Writes stored JSON as it is, or null.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="json">The JSON, or null.</param>
    private static void _WriteRawOrNull(Utf8JsonWriter writer, string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteRawValue(json, skipInputValidation: false);
    }

    #endregion

    #region Restore

    /// <summary>Restores the file at build: structural damage gives the defaults, one Warning, and a kept copy; a bad
    /// entry
    /// gives its default with one Warning and keeps the rest. Outside a window mode nothing is read.</summary>
    internal void Restore()
    {
        // The start page is shown first; a saved open page below replaces it.
        UiStateStore.Restore(_Pages.OpenPage, new PageRef(_Pages.StartPage, null));
        if (!_Active)
        {
            return;
        }

        // A save that a forced end interrupted left its temporary file; the file itself holds its old content.
        _DeleteStaleTemporaries();

        // Single-handle open and bounded read: size is checked on the open handle before allocation, and growth or
        // truncation during the read routes into the fallback without reading past the ceiling.
        byte[] bytes;
        long? oversized = null;
        try
        {
            using Stream stream = OpenRead is { } open
                ? open(_Path)
                : new FileStream(_Path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1,
                    FileOptions.SequentialScan);
            long length = stream.Length;
            if (length > _Limit.Ceiling)
            {
                oversized = length;
                bytes = [];
            }
            else if (length > Array.MaxLength)
            {
                _Messages.Emit(MessageType.Warning, _Source,
                    Invariant($"The UI state file {_Path} is larger than one read can hold."));
                return;
            }
            else
            {
                bytes = new byte[(int)length];
                stream.ReadExactly(bytes);
                if (stream.ReadByte() != -1)
                {
                    _Messages.Emit(MessageType.Warning, _Source,
                        Invariant($"The UI state file {_Path} grew while it was read."));
                    return;
                }
            }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException)
        {
            _Messages.Emit(MessageType.Warning, _Source,
                Invariant($"The UI state file {_Path} cannot be read: {exception.Message}"));
            return;
        }

        if (oversized is { } oversizedLength)
        {
            _Damaged(BaseAppLimits.HitMessage(_Limit,
                Invariant($"The UI state file is {_Limit.Definition.Format(LimitValue.Of(oversizedLength))}")));
            return;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = _MaxDepth });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                _Damaged(Invariant($"The UI state file {_Path} holds no JSON object."));
                return;
            }

            if (!root.TryGetProperty("formatVersion", out JsonElement format) || format.ValueKind != JsonValueKind.Number
                || !format.TryGetInt32(out int version) || version != _FormatVersion)
            {
                _Damaged(Invariant($"The UI state file {_Path} has another format than {_FormatVersion}."));
                return;
            }

            _RestorePage(root);
            if (_PersistDashboard)
            {
                _RestoreDashboard(root);
            }

            _RestoreDetailsShares(root);
            _RestoreParts(root);
        }
        catch (JsonException exception)
        {
            _Damaged(Invariant($"The UI state file {_Path} is not valid JSON: {exception.Message}"));
        }
    }

    /// <summary>The open page: an alias opens its target page with the alias's parameters (<c>licenses</c> → About at
    /// its licenses
    /// part); an unknown or hidden page gives the start page.</summary>
    /// <param name="root">The file object.</param>
    private void _RestorePage(JsonElement root)
    {
        if (!root.TryGetProperty("page", out JsonElement page) || page.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        string? id = page.TryGetProperty("id", out JsonElement idElement) && idElement.ValueKind == JsonValueKind.String
            ? idElement.GetString()
            : null;

        // A file written while licenses was a page of its own names it: restore its target, so the window opens where
        // it was. The
        // alias carries fixed parameters; stored ones would belong to the old page and are not read.
        if (id is not null && PageRegistry.TryResolveAlias(id, out PageRef? alias) && _Pages.TryGetVisible(alias.Id,
            out _))
        {
            UiStateStore.Restore(_Pages.OpenPage, alias);
            return;
        }

        if (id is null || !_Pages.TryGetVisible(id, out _))
        {
            _Messages.Emit(MessageType.Warning, _Source, Invariant($"The UI state names the page '{StrictParameters.Clip(id ?? string.Empty)}', which does not exist; the start page is shown."));
            UiStateStore.Restore(_Pages.OpenPage, new PageRef(_Pages.StartPage, null));
            return;
        }

        string? parameters = page.TryGetProperty("parameters", out JsonElement parametersElement) && parametersElement.ValueKind
            == JsonValueKind.Object
            ? parametersElement.GetRawText()
            : null;
        UiStateStore.Restore(_Pages.OpenPage, new PageRef(id, parameters));
    }

    /// <summary>The dashboard: entries without a type or a valid id are left out, a bad share, color, or refused state
    /// gets its default
    /// (one Warning each); a plain type's widget starts with its default state; entries of an unregistered type are
    /// kept as they
    /// are.</summary>
    /// <param name="root">The file object.</param>
    private void _RestoreDashboard(JsonElement root)
    {
        if (!root.TryGetProperty("dashboard", out JsonElement dashboard) || dashboard.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        List<DashboardColumn> columns = [];
        HashSet<long> ids = [];
        int position = 0;
        foreach (JsonElement entry in dashboard.EnumerateArray())
        {
            position++;
            if (_RestoreColumn(entry, position, ids) is { } column)
            {
                columns.Add(column);
            }
        }

        _Dashboard.Restore(new DashboardLayout(columns));
    }

    /// <summary>One dashboard entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="position">Its 1-based position, for the Warning.</param>
    /// <param name="ids">The ids taken so far.</param>
    /// <returns>The column, or null when left out.</returns>
    private DashboardColumn? _RestoreColumn(JsonElement entry, int position, HashSet<long> ids)
    {
        string? typeId = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("type", out JsonElement type)
            && type.ValueKind == JsonValueKind.String
            ? type.GetString()
            : null;
        long widget = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("widget", out JsonElement id) && id
            .ValueKind == JsonValueKind.Number
            && id.TryGetInt64(out long value) && value > 0
                ? value
                : 0;
        if (string.IsNullOrEmpty(typeId) || widget == 0 || !ids.Add(widget))
        {
            _Messages.Emit(MessageType.Warning, _Source, Invariant($"Dashboard entry {position} of the UI state has no type or no valid widget id; it is left out."));
            return null;
        }

        double share = DashboardState.DefaultShare;
        if (entry.TryGetProperty("share", out JsonElement shareElement))
        {
            if (shareElement.ValueKind == JsonValueKind.Number && shareElement.TryGetDouble(out double read) && double
                .IsFinite(read) && read > 0)
            {
                share = read;
            }
            else
            {
                _Messages.Emit(MessageType.Warning, _Source, Invariant($"Widget {widget} of the UI state has no valid width share; the default share is used."));
            }
        }

        WidgetPlacement placement = entry.TryGetProperty("placement", out JsonElement placementElement)
            && placementElement.ValueKind == JsonValueKind.String && placementElement.ValueEquals("detached")
                ? WidgetPlacement.Detached
                : WidgetPlacement.Docked;
        int? color = _RestoreColor(entry, widget);
        string state = entry.TryGetProperty("state", out JsonElement stateElement) && stateElement.ValueKind != JsonValueKind
            .Null
            ? stateElement.GetRawText()
            : string.Empty;

        // An unregistered type keeps the stored text and its version for its plugin: the dashboard restores it when the
        // type registers
        // later this run (DashboardState.RestoreKept), or the file keeps it for a later run.
        int version = _StateVersion(entry);
        if (!_Dashboard.TryFindType(typeId, out WidgetType? widgetType))
        {
            return new DashboardColumn(new WidgetId(widget), typeId, share, placement, state,
                color) { KeptStateVersion = version };
        }

        string restored = widgetType.RestoreStored(widget, version, state, warning => _Messages.Emit(MessageType
            .Warning, _Source, warning));
        return new DashboardColumn(new WidgetId(widget), typeId, share, placement, restored, color);
    }

    /// <summary>The <c>stateVersion</c> of an entry: absent or null is 1 (a file written before versions existed); a
    /// value that is no
    /// whole number from 1 to <see cref="int.MaxValue"/> is 0, which <see cref="WidgetType.RestoreStored"/> reports as
    /// damage and the
    /// writer keeps as it is for a type that is not registered.</summary>
    /// <param name="entry">The entry (an object).</param>
    /// <returns>The version, 1 or more, or 0.</returns>
    private static int _StateVersion(JsonElement entry)
    {
        if (!entry.TryGetProperty("stateVersion", out JsonElement element) || element.ValueKind == JsonValueKind.Null)
        {
            return 1;
        }

        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out int version) && version >= 1
            ? version
            : 0;
    }

    /// <summary>The color of one entry: absent or null is none; a whole number in the palette is that color; anything
    /// else is none
    /// with one Warning naming the widget (the entry itself stays): a whole number outside 1 to
    /// <see cref="DataPalette.Count"/> (for
    /// example 11, written by a build with a larger palette) is named with its value, any other value is not
    /// echoed.</summary>
    /// <param name="entry">The entry (an object).</param>
    /// <param name="widget">Its id, for the Warning.</param>
    /// <returns>The color, or null.</returns>
    private int? _RestoreColor(JsonElement entry, long widget)
    {
        if (!entry.TryGetProperty("color", out JsonElement colorElement) || colorElement.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (colorElement.ValueKind == JsonValueKind.Number && colorElement.TryGetInt32(out int read))
        {
            if (DataPalette.IsColor(read))
            {
                return read;
            }

            // Security: the value is a parsed integer, so the sentence echoes no text of the file.
            _Messages.Emit(MessageType.Warning, _Source, Invariant($"Widget {widget}: stored color {read} is not in the palette; shown without color."));
            return null;
        }

        _Messages.Emit(MessageType.Warning, _Source, Invariant($"Widget {widget} of the UI state has no valid color; it shows without one."));
        return null;
    }

    /// <summary>The details shares: absent keeps <see cref="DetailsShares.Empty"/>; an entry whose key is longer than
    /// 256 characters
    /// or whose value is not a valid share (<see cref="DetailsShareRules.IsValid"/>) is left out with one Warning, so
    /// its page shows
    /// the default share; the valid entries are kept. A value that is no object gives one Warning and the
    /// defaults.</summary>
    /// <param name="root">The file object.</param>
    /// <remarks>Security: the keys are file text a person can edit; the Warning echoes a key only clipped
    /// (<see cref="StrictParameters.Clip"/>), and a key longer than any page id the command accepts is never stored.
    /// The number of
    /// entries is bounded by <c>ui.stateFileSize</c>. Keys of pages missing this run (a plugin that is absent) are kept
    /// for later.</remarks>
    private void _RestoreDetailsShares(JsonElement root)
    {
        if (!root.TryGetProperty("detailsShares", out JsonElement element))
        {
            return;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            _Messages.Emit(MessageType.Warning, _Source, "The details shares of the UI state are not an object; the default shares are used.");
            return;
        }

        // Each entry on its own: one bad share costs only its page, never the shares of the other pages.
        Dictionary<string, double> shares = new(StringComparer.Ordinal);
        foreach (JsonProperty entry in element.EnumerateObject())
        {
            if (entry.Name.Length <= _MaxPageIdLength && entry.Value.ValueKind == JsonValueKind.Number && entry.Value
                .TryGetDouble(out double share)
                && DetailsShareRules.IsValid(share))
            {
                shares[entry.Name] = share;
                continue;
            }

            string page = StrictParameters.Clip(entry.Name);
            _Messages.Emit(MessageType.Warning, _Source,
                Invariant($"The details share of page {page} in the UI state is not {DetailsShareRules.RangeText}; the default is used."));
        }

        if (!_Store.TryRestore(DetailsSharesState.PartName, new DetailsShares(shares.ToFrozenDictionary(StringComparer
            .Ordinal))))
        {
            _Messages.Emit(MessageType.Warning, _Source,
                Invariant($"The part {DetailsSharesState.PartName} of the UI state cannot be read; its initial value is used."));
        }
    }

    /// <summary>The application's parts: a part that does not read keeps its initial value with one Warning.</summary>
    /// <param name="root">The file object.</param>
    private void _RestoreParts(JsonElement root)
    {
        if (!root.TryGetProperty("parts", out JsonElement parts) || parts.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach ((string name, _, Type type) in _Store.Parts)
        {
            if (name.StartsWith(UiStateStore.BasePrefix, StringComparison.Ordinal) || !parts.TryGetProperty(name,
                out JsonElement value))
            {
                continue;
            }

            object? read = null;
            try
            {
                read = value.Deserialize(BaseJson.Options.GetTypeInfo(type));
            }
            catch (Exception exception) when (exception is JsonException
                or NotSupportedException
                or InvalidOperationException)
            {
                read = null;
            }

            if (read is null || !_Store.TryRestore(name, read))
            {
                _Messages.Emit(MessageType.Warning, _Source, Invariant($"The part {name} of the UI state cannot be read; its initial value is used."));
            }
        }
    }

    /// <summary>Keeps a copy of a damaged file, says so once, and leaves the defaults.</summary>
    /// <param name="problem">What is wrong.</param>
    private void _Damaged(string problem)
    {
        string copy = Path.Combine(Path.GetDirectoryName(_Path)!,
            DamagedName); // Non-null: a path inside the settings folder.
        try
        {
            File.Copy(_Path, copy, overwrite: true);
            _Messages.Emit(MessageType.Warning, _Source, Invariant($"{problem} The default UI state is used; the file is kept as {copy}."));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _Messages.Emit(MessageType.Warning, _Source, Invariant($"{problem} The default UI state is used; the copy {copy} could not be written: {exception.Message}"));
        }
    }

    /// <summary>Deletes, silently, the temporary files <c>ui-state.json.{id}.tmp</c> that saves of an earlier run left
    /// when the run
    /// ended in the middle of a save (a second stop signal, a killed process); a file that cannot be deleted
    /// stays.</summary>
    /// <remarks>Runs once at the start, before any save of this run exists, so it never deletes a save in progress; the
    /// settings
    /// folder belongs to one running instance (the settings lock). Only names of the form <see cref="SaveNow"/> writes
    /// are matched:
    /// the pattern's own match is checked again for the exact suffix, because a pattern with a three-letter extension
    /// also matches
    /// longer extensions on Windows.</remarks>
    private void _DeleteStaleTemporaries()
    {
        string folder = Path.GetDirectoryName(_Path)!; // Non-null: a path inside the settings folder.
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, FileName + ".*.tmp", SearchOption.TopDirectoryOnly))
            {
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    _TryDelete(file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The folder cannot be listed: the stray files stay; they do not affect the read below or a later save.
            _ = exception;
        }
    }

    /// <summary>Deletes a temporary file; a failure is ignored (the file is named per save and harmless).</summary>
    /// <param name="path">The file.</param>
    private static void _TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Ignored on purpose: a stray temporary file does not affect the next save, which uses a new name.
            _ = exception;
        }
    }

    #endregion
}
