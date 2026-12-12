// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>
/// The dashboard of the run: the part <c>ui.dashboard</c>, the widget types, and the widget ids (never reused). Every
/// change runs
/// inside a dashboard or widget command handler on queue <c>app</c>, sets the part, and schedules a save of the UI
/// state file.
/// Columns of a type no one registered this run (a plugin that is missing) stay in the layout and the file, are not
/// shown, and
/// count toward <c>ui.widgets</c>.
/// </summary>
/// <remarks>Thread safety: changes are serialized by queue <c>app</c>; the part is read lock-free; the id counter is
/// atomic.</remarks>
internal sealed class DashboardState
{
    #region State

    /// <summary>The share of a new widget.</summary>
    internal const double DefaultShare = 1.0;

    /// <summary>The store.</summary>
    private readonly UiStateStore _Store;

    /// <summary>Live <c>ui.widgets</c>.</summary>
    private readonly Limit _Limit;

    /// <summary>The last widget id given; starts at the largest restored id.</summary>
    private long _LastWidgetId;

    /// <summary>The layout an import replaced, kept for one Undo until the next change of the dashboard; null when
    /// there is nothing
    /// to undo. In memory only: a restart forgets it.</summary>
    /// <remarks>Written on queue <c>app</c> (import, undo, every other change); read by the same handlers.
    /// <see cref="Volatile"/>
    /// keeps a read from another thread current; no lock is needed because the queue serializes the writers.</remarks>
    private DashboardLayout? _UndoLayout;

    /// <summary>Creates the state with the default layout.</summary>
    /// <param name="store">The store.</param>
    /// <param name="registry">The widget types.</param>
    /// <param name="limit">Live <c>ui.widgets</c>.</param>
    /// <param name="importSize">Live <c>ui.layoutImportSize</c>.</param>
    internal DashboardState(UiStateStore store, WidgetRegistry registry, Limit limit, Limit importSize)
    {
        _Store = store;
        _Limit = limit;
        ImportSizeLimit = importSize;
        Registry = registry;
        Part = store.AddBasePart<DashboardLayout>("ui.dashboard", registry.DefaultLayout);
        _LastWidgetId = registry.DefaultLayout.Columns.Select(static column => column.Widget.Value).DefaultIfEmpty(0)
            .Max();
    }

    /// <summary>The part.</summary>
    internal UiStatePart<DashboardLayout> Part { get; }

    /// <summary>The widget types.</summary>
    internal WidgetRegistry Registry { get; }

    /// <summary>Live <c>ui.widgets</c>: an import holds at most its ceiling of widgets.</summary>
    internal Limit WidgetLimit => _Limit;

    /// <summary>Live <c>ui.layoutImportSize</c>: the largest layout document an import reads.</summary>
    internal Limit ImportSizeLimit { get; }

    /// <summary>Called after every change: schedules a save of the UI state file.</summary>
    internal Action ScheduleSave { get; set; } = static () => { };

    /// <summary>A type by id.</summary>
    /// <param name="typeId">The id.</param>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> when registered this run.</returns>
    internal bool TryFindType(string typeId, [NotNullWhen(true)] out WidgetType? type) => Registry.TryGet(typeId,
        out type);

    /// <summary>Restores a layout at build; ids continue after its largest.</summary>
    /// <param name="layout">The layout.</param>
    internal void Restore(DashboardLayout layout)
    {
        UiStateStore.Restore(Part, layout);
        long largest = layout.Columns.Select(static column => column.Widget.Value).DefaultIfEmpty(0).Max();
        _LastWidgetId = Math.Max(_LastWidgetId, largest);
    }

    #endregion

    #region Changes

    /// <summary>Publishes a layout and schedules the save. Every change but an import ends the Undo of the last import:
    /// an Undo
    /// after a later change would restore over that work.</summary>
    /// <param name="layout">The new layout.</param>
    private void _Publish(DashboardLayout layout)
    {
        Volatile.Write(ref _UndoLayout, null);
        _Store.Set(Part, layout);
        ScheduleSave();
    }

    /// <summary>The index of a widget in the layout.</summary>
    /// <param name="columns">The columns.</param>
    /// <param name="widget">The id.</param>
    /// <param name="index">The index, or -1.</param>
    /// <param name="error"><c>NotFound</c> <c>Widget {id} does not exist.</c></param>
    /// <returns><see langword="true"/> when found.</returns>
    private static bool _TryIndexOf(IReadOnlyList<DashboardColumn> columns, long widget, out int index, [NotNullWhen(
        false)] out CommandError? error)
    {
        for (index = 0; index < columns.Count; index++)
        {
            if (columns[index].Widget.Value == widget)
            {
                error = null;
                return true;
            }
        }

        index = -1;
        error = new CommandError(CommandErrorCode.NotFound, Invariant($"Widget {widget} does not exist."), "widget");
        return false;
    }

    /// <summary>Moves a widget to an index; the same index changes nothing.</summary>
    /// <param name="widget">The id.</param>
    /// <param name="index">The new index.</param>
    /// <param name="dryRun">Answer without a change.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>The layout afterwards, or null on a refusal.</returns>
    internal DashboardLayout? Move(long widget, int index, bool dryRun, out CommandError? error)
    {
        DashboardLayout current = Part.Value;
        if (!_TryIndexOf(current.Columns, widget, out int from, out error))
        {
            return null;
        }

        if (index < 0 || index >= current.Columns.Count)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"index must be 0 to {current.Columns.Count - 1}."), "index");
            return null;
        }

        if (index == from)
        {
            return current;
        }

        List<DashboardColumn> columns = [.. current.Columns];
        DashboardColumn moved = columns[from];
        columns.RemoveAt(from);
        columns.Insert(index, moved);
        return _Answer(new DashboardLayout(columns), dryRun);
    }

    /// <summary>Splits the width of two neighboring docked columns.</summary>
    /// <param name="left">The left widget.</param>
    /// <param name="right">Its right neighbor.</param>
    /// <param name="leftShare">The left part of the pair's width, in (0, 1).</param>
    /// <param name="dryRun">Answer without a change.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>The layout afterwards, or null on a refusal.</returns>
    internal DashboardLayout? Resize(long left, long right, double leftShare, bool dryRun, out CommandError? error)
    {
        if (!double.IsFinite(leftShare) || leftShare <= 0 || leftShare >= 1)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, "leftShare must lie between 0 and 1 (both excluded).", "leftShare");
            return null;
        }

        DashboardLayout current = Part.Value;
        if (!_TryIndexOf(current.Columns, left, out int leftIndex, out error))
        {
            return null;
        }

        if (!_TryIndexOf(current.Columns, right, out int rightIndex, out error))
        {
            return null;
        }

        if (rightIndex != leftIndex + 1)
        {
            error = new CommandError(CommandErrorCode.InvalidState, Invariant($"Widget {right} is not the right neighbor of widget {left}."), "right");
            return null;
        }

        DashboardColumn leftColumn = current.Columns[leftIndex];
        DashboardColumn rightColumn = current.Columns[rightIndex];
        if (leftColumn.Placement != WidgetPlacement.Docked || rightColumn.Placement != WidgetPlacement.Docked)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, "Both widgets must be docked columns.", "left");
            return null;
        }

        // The pair keeps its total share; split each share before summing so large finite shares do not overflow.
        double rightShare = 1.0 - leftShare;
        double leftWidth = (leftColumn.WidthShare * leftShare) + (rightColumn.WidthShare * leftShare);
        double rightWidth = (leftColumn.WidthShare * rightShare) + (rightColumn.WidthShare * rightShare);
        if (!double.IsFinite(leftWidth) || leftWidth <= 0 || !double.IsFinite(rightWidth) || rightWidth <= 0)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters,
                "The resulting width shares cannot be represented as finite positive numbers.", "leftShare");
            return null;
        }

        List<DashboardColumn> columns = [.. current.Columns];
        columns[leftIndex] = leftColumn with { WidthShare = leftWidth };
        columns[rightIndex] = rightColumn with { WidthShare = rightWidth };
        return _Answer(new DashboardLayout(columns), dryRun);
    }

    /// <summary>Moves a widget into a window of its own or back.</summary>
    /// <param name="widget">The id.</param>
    /// <param name="placement">The new placement.</param>
    /// <param name="dryRun">Answer without a change.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>The layout afterwards, or null on a refusal.</returns>
    internal DashboardLayout? Place(long widget, WidgetPlacement placement, bool dryRun, out CommandError? error)
    {
        DashboardLayout current = Part.Value;
        if (!_TryIndexOf(current.Columns, widget, out int index, out error))
        {
            return null;
        }

        if (current.Columns[index].Placement == placement)
        {
            error = new CommandError(CommandErrorCode.InvalidState, placement == WidgetPlacement.Detached
                ? Invariant($"Widget {widget} is already detached.")
                : Invariant($"Widget {widget} is not detached."), "widget");
            return null;
        }

        List<DashboardColumn> columns = [.. current.Columns];
        columns[index] = columns[index] with { Placement = placement };
        return _Answer(new DashboardLayout(columns), dryRun);
    }

    /// <summary>Returns to the default dashboard with new ids.</summary>
    /// <param name="dryRun">Answer without a change.</param>
    /// <param name="error">The refusal when the default layout exceeds <c>ui.widgets</c> or no widget ids
    /// remain.</param>
    /// <returns>The layout afterwards, or null on a refusal.</returns>
    internal DashboardLayout? Reset(bool dryRun, out CommandError? error)
    {
        IReadOnlyList<DashboardColumn> defaults = Registry.DefaultLayout.Columns;
        if (defaults.Count > _Limit.Ceiling)
        {
            error = new CommandError(CommandErrorCode.LimitExceeded,
                BaseAppLimits.HitMessage(_Limit, Invariant($"The layout holds {defaults.Count} widgets")));
            return null;
        }

        if (!_TryReserveWidgetIds(defaults.Count, dryRun, out long firstId, out error))
        {
            return null;
        }

        List<DashboardColumn> columns = new(defaults.Count);
        for (int index = 0; index < defaults.Count; index++)
        {
            columns.Add(defaults[index] with { Widget = new WidgetId(firstId + index) });
        }

        return _Answer(new DashboardLayout(columns), dryRun);
    }

    /// <summary>Creates a widget.</summary>
    /// <param name="typeId">The type id.</param>
    /// <param name="stateJson">The state, or empty for the default.</param>
    /// <param name="position">The index, or null for the end; clamped to the count.</param>
    /// <param name="widget">The new id.</param>
    /// <param name="error">An unknown type, the limit, a negative position, or a state that does not read.</param>
    /// <returns><see langword="true"/> when created.</returns>
    internal bool TryCreate(string typeId, ReadOnlySpan<byte> stateJson, int? position, out WidgetId widget,
        [NotNullWhen(false)] out CommandError? error)
    {
        widget = default;
        if (!TryFindType(typeId, out WidgetType? type))
        {
            error = new CommandError(CommandErrorCode.NotFound, Invariant($"Unknown widget type '{StrictParameters.Clip(typeId)}'."), "type");
            return false;
        }

        DashboardLayout current = Part.Value;
        int count = current.Columns.Count;
        if (count >= _Limit.Ceiling)
        {
            error = new CommandError(CommandErrorCode.LimitExceeded,
                BaseAppLimits.HitMessage(_Limit, Invariant($"Creating one more widget would make {count + 1} widgets")));
            return false;
        }

        if (position is < 0)
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"position must be 0 to {count}."), "position");
            return false;
        }

        if (!_TryState(type, stateJson, out string? state, out error))
        {
            return false;
        }

        if (!_TryReserveWidgetIds(1, dryRun: false, out long id, out error))
        {
            return false;
        }

        widget = new WidgetId(id);
        List<DashboardColumn> columns = [.. current.Columns];
        columns.Insert(Math.Min(position ?? count, count), new DashboardColumn(widget, type.Id, DefaultShare,
            WidgetPlacement.Docked, state));
        _Publish(new DashboardLayout(columns));
        return true;
    }

    /// <summary>Replaces the state of a widget.</summary>
    /// <param name="widget">The id.</param>
    /// <param name="stateJson">The state.</param>
    /// <param name="error">A missing widget, a type that is not loaded, or a state that does not read.</param>
    /// <returns><see langword="true"/> when set.</returns>
    internal bool TrySetState(long widget, ReadOnlySpan<byte> stateJson, [NotNullWhen(false)] out CommandError? error)
    {
        DashboardLayout current = Part.Value;
        if (!_TryIndexOf(current.Columns, widget, out int index, out error))
        {
            return false;
        }

        DashboardColumn column = current.Columns[index];
        if (!TryFindType(column.TypeId, out WidgetType? type))
        {
            error = new CommandError(CommandErrorCode.InvalidState, Invariant($"Widget {widget} has the type {column.TypeId}, which is not loaded."), "widget");
            return false;
        }

        if (!_TryState(type, stateJson, out string? state, out error))
        {
            return false;
        }

        // The state is now the current version of the type, whatever version the file held for it.
        List<DashboardColumn> columns = [.. current.Columns];
        columns[index] = column with { StateJson = state, KeptStateVersion = null };
        _Publish(new DashboardLayout(columns));
        return true;
    }

    /// <summary>Whether a column still holds the file's text for a type that is registered now (a plugin's type that
    /// registered after
    /// the UI state file was read), so <c>dashboard.restoreKept</c> has work.</summary>
    /// <returns><see langword="true"/> when at least one such column exists.</returns>
    /// <remarks>One lock-free read of the part; a column restored in between makes the command a no-op, never
    /// wrong.</remarks>
    internal bool HasKept()
    {
        foreach (DashboardColumn column in Part.Value.Columns)
        {
            if (column.KeptStateVersion is not null && TryFindType(column.TypeId, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Restores every column that still holds the file's text and whose type is registered now, through the
    /// type's restore
    /// path (<see cref="WidgetType.RestoreStored"/>, the same as at the start), and publishes the result once: one new
    /// layout version
    /// and one save for all of them. Columns of types that are still missing keep their text.</summary>
    /// <param name="warn">Receives one Warning per refused, unreadable, or failed state.</param>
    /// <returns><see langword="true"/> when the layout changed.</returns>
    /// <remarks>Runs inside the handler of <c>dashboard.restoreKept</c> on queue <c>app</c>, like every other change of
    /// the part:
    /// the queue serializes it against the dashboard and widget commands, so no lock is needed and no change is lost
    /// (rejected: a
    /// change from the plugin load thread, which would race with a command that read the layout before it). A restore
    /// step of a
    /// plugin runs on that queue thread; it is caught inside <see cref="WidgetType.TryRestore"/>.</remarks>
    internal bool RestoreKept(Action<string> warn)
    {
        IReadOnlyList<DashboardColumn> current = Part.Value.Columns;
        List<DashboardColumn>? columns = null;
        for (int index = 0; index < current.Count; index++)
        {
            DashboardColumn column = current[index];
            if (column.KeptStateVersion is not { } version || !TryFindType(column.TypeId, out WidgetType? type))
            {
                continue;
            }

            // The first changed column copies the layout; the rest change that copy, so the publish below is the only
            // one.
            columns ??= [.. current];
            string state = type.RestoreStored(column.Widget.Value, version, column.StateJson, warn);
            columns[index] = column with { StateJson = state, KeptStateVersion = null };
        }

        if (columns is null)
        {
            return false;
        }

        _Publish(new DashboardLayout(columns));
        return true;
    }

    /// <summary>Sets the palette color of a widget; the same color changes nothing (no new version, no save).</summary>
    /// <param name="widget">The id.</param>
    /// <param name="color">1 to <see cref="DataPalette.Count"/>, or null for none; the command checked the
    /// range.</param>
    /// <param name="error">A missing widget (<c>NotFound</c>), or a color outside the palette
    /// (<c>InvalidParameters</c>).</param>
    /// <returns><see langword="true"/> when set.</returns>
    /// <remarks>A column of a type that is not loaded takes the color too: it is stored and shows with its
    /// plugin.</remarks>
    internal bool TrySetColor(long widget, int? color, [NotNullWhen(false)] out CommandError? error)
    {
        // The range again here: the state is the last line before the file, whoever calls it.
        if (!DataPalette.IsColor(color))
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"color must be 1 to {DataPalette.Count} or null."), "color");
            return false;
        }

        DashboardLayout current = Part.Value;
        if (!_TryIndexOf(current.Columns, widget, out int index, out error))
        {
            return false;
        }

        DashboardColumn column = current.Columns[index];
        if (column.Color == color)
        {
            return true;
        }

        List<DashboardColumn> columns = [.. current.Columns];
        columns[index] = column with { Color = color };
        _Publish(new DashboardLayout(columns));
        return true;
    }

    /// <summary>Closes a widget; its id is never given again.</summary>
    /// <param name="widget">The id.</param>
    /// <param name="dryRun">Answer without a change.</param>
    /// <param name="error">A missing widget.</param>
    /// <returns><see langword="true"/> when closed (or, in a dry run, closable).</returns>
    internal bool TryClose(long widget, bool dryRun, [NotNullWhen(false)] out CommandError? error)
    {
        DashboardLayout current = Part.Value;
        if (!_TryIndexOf(current.Columns, widget, out int index, out error))
        {
            return false;
        }

        if (!dryRun)
        {
            List<DashboardColumn> columns = [.. current.Columns];
            columns.RemoveAt(index);
            _Publish(new DashboardLayout(columns));
        }

        error = null;
        return true;
    }

    /// <summary>Reads a state into the type's record, or takes its default for an empty text.</summary>
    /// <param name="type">The type.</param>
    /// <param name="stateJson">The state, or empty.</param>
    /// <param name="state">The compact state JSON.</param>
    /// <param name="error">The refusal naming the member.</param>
    /// <returns><see langword="true"/> when read.</returns>
    private static bool _TryState(WidgetType type, ReadOnlySpan<byte> stateJson, [NotNullWhen(true)] out string? state,
        [NotNullWhen(false)] out CommandError? error)
    {
        if (stateJson.IsEmpty)
        {
            state = type.DefaultStateJson;
            error = null;
            return true;
        }

        if (!StrictParameters.TryRead(stateJson, type.StateShape, Invariant($"widget type {type.Id}"), out object? value,
            out CommandError readError))
        {
            state = null;
            error = readError;
            return false;
        }

        state = JsonSerializer.Serialize(value, type.StateShape.TypeInfo);
        error = null;
        return true;
    }

    /// <summary>Reserves <paramref name="count"/> contiguous positive widget ids without wrapping past
    /// <see cref="long.MaxValue"/>; a dry run or refusal leaves the counter unchanged.</summary>
    /// <param name="count">How many ids are needed.</param>
    /// <param name="dryRun">Check capacity without advancing the counter.</param>
    /// <param name="firstId">The first reserved id (0 when <paramref name="count"/> is 0 or refused).</param>
    /// <param name="error"><c>InvalidState</c> when fewer than <paramref name="count"/> ids remain.</param>
    /// <returns><see langword="true"/> when capacity exists (and was reserved unless <paramref name="dryRun"/>
    /// ).</returns>
    private bool _TryReserveWidgetIds(int count, bool dryRun, out long firstId,
        [NotNullWhen(false)] out CommandError? error)
    {
        if (count == 0)
        {
            firstId = 0;
            error = null;
            return true;
        }

        while (true)
        {
            long previous = Interlocked.Read(ref _LastWidgetId);
            if (previous > long.MaxValue - count)
            {
                firstId = 0;
                error = new CommandError(CommandErrorCode.InvalidState, "No widget IDs remain for this operation.");
                return false;
            }

            if (dryRun)
            {
                firstId = previous + 1;
                error = null;
                return true;
            }

            long next = previous + count;
            if (Interlocked.CompareExchange(ref _LastWidgetId, next, previous) == previous)
            {
                firstId = previous + 1;
                error = null;
                return true;
            }
        }
    }

    /// <summary>Publishes a layout unless it is a dry run.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="dryRun">Answer without a change.</param>
    /// <returns>The layout.</returns>
    private DashboardLayout _Answer(DashboardLayout layout, bool dryRun)
    {
        if (!dryRun)
        {
            _Publish(layout);
        }

        return layout;
    }

    #endregion

    #region Import and Undo

    /// <summary>Replaces the whole layout with an import plan in one step: every column gets a new id, the replaced
    /// layout is kept
    /// for one Undo, and every window sees either the old or the new layout, never a mix.</summary>
    /// <param name="plan">The plan of <see cref="LayoutDocument.TryRead"/>.</param>
    /// <param name="dryRun">Answer what would change without a change.</param>
    /// <param name="applied">The plan with <see cref="ImportPlan.Goes"/> counted on the layout it replaced (or would
    /// replace).</param>
    /// <param name="replaced">The columns that went (their popups and status lines are the caller's to drop); empty for
    /// a dry run.</param>
    /// <param name="error"><c>LimitExceeded</c> when the plan holds more widgets than <c>ui.widgets</c> allows
    /// now.</param>
    /// <returns><see langword="true"/> when replaced (or, in a dry run, replaceable).</returns>
    /// <remarks>Runs inside the handler of <c>dashboard.import</c> on queue <c>app</c>, which serializes it against
    /// every other
    /// dashboard change. The publish is still a compare-exchange on the part
    /// (<see cref="UiStateStore.TryReplace{T}"/>): two
    /// imports can never mix, because each replaces the whole layout it read or reads again. Ids taken by a lost round
    /// are skipped,
    /// never given again. Rejected: merging the plan into the current layout (two imports at once would
    /// interleave).</remarks>
    internal bool TryImport(ImportPlan plan, bool dryRun, out ImportPlan applied,
        out IReadOnlyList<DashboardColumn> replaced,
        [NotNullWhen(false)] out CommandError? error)
    {
        // The limit again at the change: the reader checked it, but a setting may have changed since.
        IReadOnlyList<DashboardColumn> incoming = plan.Layout.Columns;
        if (incoming.Count > _Limit.Ceiling)
        {
            applied = plan;
            replaced = [];
            error = new CommandError(CommandErrorCode.LimitExceeded,
                BaseAppLimits.HitMessage(_Limit, Invariant($"The layout holds {incoming.Count} widgets")));
            return false;
        }

        while (true)
        {
            DashboardLayout current = Part.Value;
            applied = plan with { Goes = current.Columns.Count };
            if (dryRun)
            {
                if (!_TryReserveWidgetIds(incoming.Count, dryRun: true, out _, out error))
                {
                    replaced = [];
                    return false;
                }

                replaced = [];
                error = null;
                return true;
            }

            if (!_TryReserveWidgetIds(incoming.Count, dryRun: false, out long firstId, out error))
            {
                replaced = [];
                return false;
            }

            // Invariant: ids are never reused; every imported column takes the next id, whatever the document held.
            List<DashboardColumn> columns = new(incoming.Count);
            for (int index = 0; index < incoming.Count; index++)
            {
                columns.Add(incoming[index] with { Widget = new WidgetId(firstId + index) });
            }

            if (_Store.TryReplace(Part, current, new DashboardLayout(columns)))
            {
                Volatile.Write(ref _UndoLayout, current);
                ScheduleSave();
                replaced = current.Columns;
                error = null;
                return true;
            }
        }
    }

    /// <summary>Brings back the layout the last import replaced, with its ids, and ends the Undo; nothing happens when
    /// a change came
    /// after the import or there was none.</summary>
    /// <param name="removed">The imported columns that went (their popups and status lines are the caller's to drop);
    /// empty when
    /// nothing was undone.</param>
    /// <returns><see langword="true"/> when the import was undone.</returns>
    /// <remarks>Runs inside the handler of <c>dashboard.importUndo</c> on queue <c>app</c>. The compare-exchange
    /// publishes the kept
    /// layout only over the layout of the import itself: a change in between already cleared the Undo.</remarks>
    internal bool TryUndoImport(out IReadOnlyList<DashboardColumn> removed)
    {
        removed = [];
        if (Volatile.Read(ref _UndoLayout) is not { } previous)
        {
            return false;
        }

        DashboardLayout current = Part.Value;
        if (!_Store.TryReplace(Part, current, previous))
        {
            return false;
        }

        Volatile.Write(ref _UndoLayout, null);
        ScheduleSave();
        removed = current.Columns;
        return true;
    }

    #endregion
}
