// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>One shown widget of the dashboard.</summary>
/// <param name="Widget">The id.</param>
/// <param name="Index">The stored column index that <c>dashboard.move</c> takes; columns kept for missing plugins count
/// too, so
/// the indexes of shown widgets may have gaps.</param>
/// <param name="Type">The widget type.</param>
/// <param name="Title">The English title of the type.</param>
/// <param name="WidthShare">The share of the width.</param>
/// <param name="Placement">Docked or detached.</param>
/// <param name="State">The state; it may come from another client or a plugin.</param>
/// <param name="MinWidthRem">The smallest width in rem.</param>
/// <param name="Color">The palette color, 1 to <see cref="DataPalette.Count"/>, or null for none
/// (<c>widget.setColor</c>).</param>
/// <param name="Status">The status line the widget shows now, or null when none was set or its type has none.</param>
public sealed record DashboardItem(long Widget, int Index, string Type, string Title, double WidthShare,
    WidgetPlacement Placement,
    [property: UntrustedText] JsonElement State, double MinWidthRem, int? Color, WidgetStatusItem? Status = null);

/// <summary>One text part of a widget's status line.</summary>
/// <param name="Text">The text; set by the widget's view, the application, a plugin, or an agent.</param>
/// <param name="Tooltip">Its tooltip, or null.</param>
public sealed record WidgetStatusPartItem([property: UntrustedText] string Text,
    [property: UntrustedText] string? Tooltip = null);

/// <summary>A widget's status line as <c>dashboard.read</c> answers it and <c>widget.setStatus</c> takes it.</summary>
/// <param name="State">One of <see cref="States"/>.</param>
/// <param name="Parts">The text parts in order.</param>
public sealed record WidgetStatusItem(string State, IReadOnlyList<WidgetStatusPartItem> Parts)
{
    /// <summary>The state words: <c>none</c> (no dot, no word), <c>idle</c>, <c>busy</c>, <c>live</c>, <c>ok</c>,
    /// <c>warning</c>,
    /// <c>error</c>. Sync: the web package's <c>StatusState</c> and its state words (<c>StatusBar.StateName</c>).
    /// </summary>
    public static IReadOnlyList<string> States { get; } = ["none", "idle", "busy", "live", "ok", "warning", "error"];
}

/// <summary>The dashboard as every dashboard command answers it.</summary>
/// <param name="Widgets">The shown widgets in column order.</param>
/// <param name="KeptForMissingPlugins">Widgets of types no one registered this run: kept, not shown.</param>
public sealed record DashboardReadResult(IReadOnlyList<DashboardItem> Widgets, int KeptForMissingPlugins);

/// <summary>Parameters of <c>dashboard.move</c>.</summary>
/// <param name="Widget">The widget.</param>
/// <param name="Index">The new stored column index, as <see cref="DashboardItem.Index"/> of <c>dashboard.read</c>
/// reports it.</param>
public sealed record DashboardMoveParameters(long Widget, int Index);

/// <summary>Parameters of <c>dashboard.resize</c>.</summary>
/// <param name="Left">The left widget.</param>
/// <param name="Right">Its right neighbor.</param>
/// <param name="LeftShare">The left part of the pair's width, between 0 and 1.</param>
public sealed record DashboardResizeParameters(long Left, long Right, double LeftShare);

/// <summary>Parameters of the commands of one widget.</summary>
/// <param name="Widget">The widget.</param>
public sealed record WidgetIdParameters(long Widget);

/// <summary>Parameters of <c>dashboard.export</c>.</summary>
/// <param name="Path">A fully qualified file to write the document to, or null to answer the document as text. An
/// agent's path must
/// lie in <c>access.agentWriteFolders</c> while <c>access.restrictAgentFiles</c> is on.</param>
public sealed record DashboardExportParameters(string? Path = null);

/// <summary>The answer of <c>dashboard.export</c>.</summary>
/// <param name="Document">The layout document as text (indented JSON), or null when it was written to
/// <paramref name="Path"/>.</param>
/// <param name="Path">The file written, or null when the document is answered as text.</param>
/// <param name="Bytes">The size of the document in UTF-8 bytes.</param>
/// <param name="AboveImportLimit">Whether the document is larger than <c>ui.layoutImportSize</c>, so this application
/// would refuse to
/// import it at the current limit.</param>
public sealed record DashboardExportResult([property: UntrustedText] string? Document,
    [property: UntrustedText] string? Path, long Bytes,
    bool AboveImportLimit);

/// <summary>Parameters of <c>dashboard.import</c>: exactly one of the two.</summary>
/// <param name="Path">A fully qualified layout file. An agent's path must lie in <c>access.agentReadFolders</c> while
/// <c>access.restrictAgentFiles</c> is on.</param>
/// <param name="Text">The layout document as text (from the clipboard or an earlier <c>dashboard.export</c>).</param>
public sealed record DashboardImportParameters(string? Path = null, string? Text = null);

/// <summary>The answer of <c>dashboard.import</c>; a dry run (or an agent's call without <c>confirm</c>) answers what
/// would change.</summary>
/// <param name="Goes">The widgets of the dashboard that the import replaces.</param>
/// <param name="Comes">The widgets of the document that show.</param>
/// <param name="Hidden">The widgets of the document whose type is not loaded: kept, not shown, until their plugin
/// loads.</param>
/// <param name="Warnings">One sentence per part of the document that was left out or defaulted (a missing plugin, a
/// refused state, a
/// bad share or colour); built from the document's text and the widget types' restore steps.</param>
public sealed record DashboardImportResult(int Goes, int Comes, int Hidden,
    [property: UntrustedText] IReadOnlyList<string> Warnings);

/// <summary>The answer of <c>dashboard.importUndo</c>.</summary>
/// <param name="Undone">Whether the last import was taken back.</param>
/// <param name="Note">Why nothing happened (<c>There is no import to undo.</c>), or null when it was undone.</param>
public sealed record DashboardImportUndoResult(bool Undone, string? Note = null);

/// <summary>The commands of the dashboard layout.</summary>
public static class DashboardCommands
{
    /// <summary><c>dashboard.read</c>: the shown widgets.</summary>
    public static CommandDefinition<NoParameters, DashboardReadResult> Read { get; } = new("dashboard.read",
        "Reads the dashboard: the shown widgets in column order and how many are kept for missing plugins.", CommandKind.Read);

    /// <summary><c>dashboard.move</c>: moves a widget to another column index.</summary>
    public static CommandDefinition<DashboardMoveParameters, DashboardReadResult> Move { get; } = new("dashboard.move",
        "Moves a widget to another stored column index (the index of dashboard.read; widgets of missing plugins count).",
        CommandKind.Change, validate: static parameters => CheckWidget(parameters.Widget));

    /// <summary><c>dashboard.resize</c>: splits the width of two neighboring columns.</summary>
    public static CommandDefinition<DashboardResizeParameters, DashboardReadResult> Resize { get; } = new("dashboard.resize",
        "Splits the width of two neighboring docked columns; the pair keeps its total width.", CommandKind.Change,
        validate: static parameters => CheckWidget(parameters.Left) ?? CheckWidget(parameters.Right));

    /// <summary><c>widget.detach</c>: shows a widget in a window of its own.</summary>
    public static CommandDefinition<WidgetIdParameters, DashboardReadResult> Detach { get; } = new("widget.detach",
        "Shows a widget in a window of its own.", CommandKind.Change, validate: static parameters => CheckWidget(parameters.Widget));

    /// <summary><c>widget.return</c>: docks a detached widget again.</summary>
    public static CommandDefinition<WidgetIdParameters, DashboardReadResult> Return { get; } = new("widget.return",
        "Docks a detached widget in its column again.", CommandKind.Change, validate: static parameters => CheckWidget(parameters.Widget));

    /// <summary><c>dashboard.reset</c>: returns to the default dashboard; a dry run shows it.</summary>
    public static CommandDefinition<NoParameters, DashboardReadResult> Reset { get; } = new("dashboard.reset",
        "Replaces the dashboard with the application's default; a dry run shows the result.", CommandKind.Destructive, supportsDryRun: true);

    /// <summary><c>dashboard.restoreKept</c>: restores the stored states the dashboard kept for widget types that
    /// registered after
    /// the start (a plugin's), through each type's restore step, in one change. The base runs it after the plugins
    /// loaded; a later
    /// call by anyone finds nothing kept and changes nothing (the result depends only on the stored layout, so it is
    /// open to every
    /// origin like the other dashboard commands).</summary>
    /// <remarks>Sync: <see cref="CoreComposition.StartPluginsWhenAcceptedAsync"/> (the base's run) and
    /// <c>DashboardState.RestoreKept</c>.</remarks>
    public static CommandDefinition<NoParameters, Done> RestoreKept { get; } = new("dashboard.restoreKept",
        "Restores the stored widget states that waited for their plugin's widget types; the base runs it after the plugins load.",
        CommandKind.Change);

    /// <summary>The longest path parameter of the layout commands, in characters.</summary>
    private const int _MaxPath = 4096;

    /// <summary><c>dashboard.export</c>: the dashboard as one layout document, answered as text or written to a
    /// file.</summary>
    /// <remarks>
    /// Sync: NetworkInspector.BaseApp.Core/README.md § Layout document and docs/agents.md (the three layout commands).
    /// </remarks>
    public static CommandDefinition<DashboardExportParameters, DashboardExportResult> Export { get; } = new("dashboard.export",
        "Exports the dashboard layout as one JSON document (no path, user, or machine), answered as text or written to a fully "
        + "qualified file path; says when it is larger than ui.layoutImportSize.",
        CommandKind.Read, validate: static parameters => BaseCommandSet.CheckLength(parameters.Path, _MaxPath, "path"),
        examples: [new CommandExample("The document as text", "{}"),
            new CommandExample("Write a file", "{\"path\":\"C:\\\\layouts\\\\team.layout.json\"}")]);

    /// <summary><c>dashboard.import</c>: replaces the dashboard with a layout document after checking it; a dry run
    /// answers what
    /// would change.</summary>
    /// <remarks>
    /// Sync: NetworkInspector.BaseApp.Core/README.md § Layout document and docs/agents.md (the three layout commands).
    /// </remarks>
    public static CommandDefinition<DashboardImportParameters, DashboardImportResult> Import { get; } = new("dashboard.import",
        "Replaces the dashboard with a checked layout document from a fully qualified file path or a text; answers how many widgets "
        + "go, come, and stay hidden, and the Warnings; a dry run changes nothing; dashboard.importUndo takes it back.",
        CommandKind.Destructive, supportsDryRun: true, validate: static parameters => _CheckImport(parameters),
        examples: [new CommandExample("Import a file", "{\"path\":\"C:\\\\layouts\\\\team.layout.json\"}")]);

    /// <summary><c>dashboard.importUndo</c>: brings back the layout the last import replaced, until the next change of
    /// the dashboard.</summary>
    /// <remarks>
    /// Sync: NetworkInspector.BaseApp.Core/README.md § Layout document and docs/agents.md (the three layout commands).
    /// </remarks>
    public static CommandDefinition<NoParameters, DashboardImportUndoResult> ImportUndo { get; } = new("dashboard.importUndo",
        "Brings back the dashboard layout the last dashboard.import replaced; after any later change of the dashboard there is "
        + "nothing to undo, and the answer says so.",
        CommandKind.Change);

    /// <summary>The checks of <c>dashboard.import</c>: exactly one of path and text, and a path of at most 4,096
    /// characters.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal, or null.</returns>
    private static CommandError? _CheckImport(DashboardImportParameters parameters)
    {
        if ((parameters.Path is null) == (parameters.Text is null))
        {
            return new CommandError(CommandErrorCode.InvalidParameters, "Give either path or text.", "path");
        }

        return BaseCommandSet.CheckLength(parameters.Path, _MaxPath, "path");
    }

    /// <summary>The refusal of a widget id below 1.</summary>
    /// <param name="widget">The id.</param>
    /// <returns>The refusal, or null.</returns>
    internal static CommandError? CheckWidget(long widget) => widget >= 1
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters, Invariant($"The widget {widget} is not valid; widget ids start at 1."), "widget");
}

/// <summary>The handlers of <see cref="DashboardCommands"/> and <see cref="WidgetCommands"/>. Thread-safe: the
/// dashboard changes
/// run on queue <c>app</c>; reads take the part once.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class DashboardCommandHandlers(BaseServices services)
{
    /// <summary>Reads the dashboard.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The dashboard.</returns>
    internal ValueTask<CommandResult<DashboardReadResult>> ReadAsync(NoParameters parameters, CommandContext context) =>
        _Ok(services.Ui.Dashboard.Part.Value);

    /// <summary>Moves a widget.</summary>
    /// <param name="parameters">Widget and index.</param>
    /// <param name="context">The call.</param>
    /// <returns>The dashboard.</returns>
    internal ValueTask<CommandResult<DashboardReadResult>> MoveAsync(DashboardMoveParameters parameters,
        CommandContext context) =>
        _Answer(services.Ui.Dashboard.Move(parameters.Widget, parameters.Index, context.DryRun,
            out CommandError? error), error);

    /// <summary>Resizes two neighbors.</summary>
    /// <param name="parameters">The pair and the left share.</param>
    /// <param name="context">The call.</param>
    /// <returns>The dashboard.</returns>
    internal ValueTask<CommandResult<DashboardReadResult>> ResizeAsync(DashboardResizeParameters parameters,
        CommandContext context) =>
        _Answer(services.Ui.Dashboard.Resize(parameters.Left, parameters.Right, parameters.LeftShare, context.DryRun,
            out CommandError? error), error);

    /// <summary>Detaches a widget.</summary>
    /// <param name="parameters">The widget.</param>
    /// <param name="context">The call.</param>
    /// <returns>The dashboard.</returns>
    internal ValueTask<CommandResult<DashboardReadResult>> DetachAsync(WidgetIdParameters parameters,
        CommandContext context) =>
        _Answer(services.Ui.Dashboard.Place(parameters.Widget, WidgetPlacement.Detached, context.DryRun,
            out CommandError? error), error);

    /// <summary>Docks a widget again.</summary>
    /// <param name="parameters">The widget.</param>
    /// <param name="context">The call.</param>
    /// <returns>The dashboard.</returns>
    internal ValueTask<CommandResult<DashboardReadResult>> ReturnAsync(WidgetIdParameters parameters,
        CommandContext context) =>
        _Answer(services.Ui.Dashboard.Place(parameters.Widget, WidgetPlacement.Docked, context.DryRun,
            out CommandError? error), error);

    /// <summary>Resets the dashboard; the widget popups of the widgets it removed are cancelled and their status lines
    /// dropped.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call (dry run).</param>
    /// <returns>The dashboard.</returns>
    internal ValueTask<CommandResult<DashboardReadResult>> ResetAsync(NoParameters parameters, CommandContext context)
    {
        // A reset gives every column a new id, so every widget of the layout before it is gone (hidden entries too).
        IReadOnlyList<DashboardColumn> before = services.Ui.Dashboard.Part.Value.Columns;
        DashboardLayout after = services.Ui.Dashboard.Reset(context.DryRun);
        if (!context.DryRun)
        {
            foreach (DashboardColumn column in before)
            {
                services.Ui.Popups.CancelForWidget(column.Widget);
                services.Ui.Dashboard.Registry.StatusRoute?.Forget(column.Widget);
            }
        }

        return _Ok(after);
    }

    /// <summary>Creates a widget.</summary>
    /// <param name="parameters">Type, state, position.</param>
    /// <param name="context">The call.</param>
    /// <returns>The new id.</returns>
    internal ValueTask<CommandResult<WidgetCreated>> CreateAsync(WidgetCreateParameters parameters,
        CommandContext context) =>
        ValueTask.FromResult(services.Ui.Dashboard.TryCreate(parameters.Type, PopupCommandHandlers.Utf8Of(parameters
            .State), parameters.Position,
            out WidgetId widget, out CommandError? error)
            ? CommandResult.Ok(new WidgetCreated(widget.Value))
            : CommandResult.Fail<WidgetCreated>(error.Value));

    /// <summary>Restores the kept stored states of widget types that registered after the start, in one
    /// change.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, also when nothing was kept.</returns>
    internal ValueTask<CommandResult<Done>> RestoreKeptAsync(NoParameters parameters, CommandContext context)
    {
        // Each refusal is one Warning of source ui, as at the start; nothing kept is no change.
        MessageHub messages = services.Messages;
        _ = services.Ui.Dashboard.RestoreKept(warning => messages.Emit(MessageType.Warning, "ui", warning));
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Exports the dashboard as a layout document: answered as text, or written to a file through a temporary
    /// file and a
    /// move, so a failed write leaves no partial file.</summary>
    /// <param name="parameters">The file, or none.</param>
    /// <param name="context">The call (its origin decides whether the agent write folders apply).</param>
    /// <returns>The document or the file, its size, and whether it is above the import limit; a refused path, a write
    /// failure, or a
    /// failed export step of a widget type as the error.</returns>
    internal ValueTask<CommandResult<DashboardExportResult>> ExportAsync(DashboardExportParameters parameters,
        CommandContext context)
    {
        DashboardState dashboard = services.Ui.Dashboard;
        if (!LayoutDocument.TryWrite(dashboard.Part.Value, dashboard.Registry, services.Identity, out byte[]? utf8,
            out CommandError? error))
        {
            return ValueTask.FromResult(CommandResult.Fail<DashboardExportResult>(error.Value));
        }

        // An export this application would refuse to import says so, in the answer and in the window's toast.
        bool above = utf8.Length > dashboard.ImportSizeLimit.Ceiling;
        if (parameters.Path is not { } path)
        {
            return ValueTask.FromResult(CommandResult.Ok(new DashboardExportResult(Encoding.UTF8.GetString(utf8), null,
                utf8.Length, above)));
        }

        if (!_TryCheckPath(path, context.Origin, write: true, out error) || !_TryWriteFile(path, utf8, out error))
        {
            return ValueTask.FromResult(CommandResult.Fail<DashboardExportResult>(error.Value));
        }

        return ValueTask.FromResult(CommandResult.Ok(new DashboardExportResult(null, path, utf8.Length, above)));
    }

    /// <summary>Imports a layout document: reads it from the file or the text, checks it as untrusted input, and
    /// replaces the dashboard
    /// in one step; the widget popups and status lines of the widgets that went are dropped, and each Warning goes to
    /// the Messages
    /// page. A dry run answers what would change.</summary>
    /// <param name="parameters">The file or the text.</param>
    /// <param name="context">The call (dry run; its origin decides whether the agent read folders apply).</param>
    /// <returns>Goes, comes, hidden, and the Warnings; or the one sentence of the refusal, and the dashboard
    /// unchanged.</returns>
    internal ValueTask<CommandResult<DashboardImportResult>> ImportAsync(DashboardImportParameters parameters,
        CommandContext context)
    {
        DashboardState dashboard = services.Ui.Dashboard;
        byte[]? utf8;
        CommandError? error;
        if (parameters.Path is { } path)
        {
            if (!_TryCheckPath(path, context.Origin, write: false, out error) || !_TryReadFile(path, dashboard
                .ImportSizeLimit, out utf8, out error))
            {
                return ValueTask.FromResult(CommandResult.Fail<DashboardImportResult>(error.Value));
            }
        }
        else
        {
            // The size of the text before it is encoded: a text above the limit is never copied.
            string text = parameters.Text ?? string.Empty;
            int bytes = Encoding.UTF8.GetByteCount(text);
            if (bytes > dashboard.ImportSizeLimit.Ceiling)
            {
                return ValueTask.FromResult(CommandResult.Fail<DashboardImportResult>(LayoutDocument.SizeRefusal(
                    dashboard.ImportSizeLimit, bytes)));
            }

            utf8 = Encoding.UTF8.GetBytes(text);
        }

        LayoutReadContext read = new(services.Identity.Name, dashboard.ImportSizeLimit, dashboard.WidgetLimit, dashboard
            .Registry,
            dashboard.Part.Value.Columns.Count);
        if (!LayoutDocument.TryRead(utf8, read, out ImportPlan? plan, out error)
            || !dashboard.TryImport(plan, context.DryRun, out ImportPlan applied,
                out IReadOnlyList<DashboardColumn> replaced, out error))
        {
            return ValueTask.FromResult(CommandResult.Fail<DashboardImportResult>(error.Value));
        }

        if (!context.DryRun)
        {
            _Forget(replaced);
            foreach (string warning in applied.Warnings)
            {
                services.Messages.Emit(MessageType.Warning, "ui", warning);
            }
        }

        return ValueTask.FromResult(CommandResult.Ok(new DashboardImportResult(applied.Goes, applied.Comes, applied
            .Hidden, applied.Warnings)));
    }

    /// <summary>Takes the last import back; the widget popups and status lines of the imported widgets are
    /// dropped.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>Undone, or not with the note <c>There is no import to undo.</c> (a second call after an Undo, or any
    /// change after the
    /// import).</returns>
    internal ValueTask<CommandResult<DashboardImportUndoResult>> ImportUndoAsync(NoParameters parameters,
        CommandContext context)
    {
        if (!services.Ui.Dashboard.TryUndoImport(out IReadOnlyList<DashboardColumn> removed))
        {
            return ValueTask.FromResult(CommandResult.Ok(new DashboardImportUndoResult(false, "There is no import to undo.")));
        }

        _Forget(removed);
        return ValueTask.FromResult(CommandResult.Ok(new DashboardImportUndoResult(true)));
    }

    /// <summary>Cancels the widget popups and drops the status lines of widgets that left the dashboard, as
    /// <c>dashboard.reset</c> does.</summary>
    /// <param name="columns">The columns that went.</param>
    private void _Forget(IReadOnlyList<DashboardColumn> columns)
    {
        foreach (DashboardColumn column in columns)
        {
            services.Ui.Popups.CancelForWidget(column.Widget);
            services.Ui.Dashboard.Registry.StatusRoute?.Forget(column.Widget);
        }
    }

    /// <summary>Checks a layout file path: fully qualified, and inside the agent folders for an agent's
    /// origin.</summary>
    /// <param name="path">The path (untrusted).</param>
    /// <param name="origin">Who asks.</param>
    /// <param name="write">Whether the file is written (export) or read (import).</param>
    /// <param name="error"><c>InvalidParameters</c> for a relative path, <c>NotAllowed</c> outside the agent
    /// folders.</param>
    /// <returns><see langword="true"/> when the path may be used.</returns>
    /// <remarks>Security: an agent names any path; the check of <see cref="AgentFileAccess"/> resolves links and
    /// compares with the
    /// folders the user allowed, as the file browser does. A relative path is refused, so the working folder of the
    /// process never
    /// decides where a file goes.</remarks>
    private bool _TryCheckPath(string path, CommandOrigin origin, bool write, [NotNullWhen(
        false)] out CommandError? error)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            error = new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{AgentFileAccess.ClipPath(path)} is no fully qualified path."),
                "path");
            return false;
        }

        AgentFileAccess files = services.Ui.Popups
            .Files!; // Non-null: the composition binds the file access before any command runs.
        return write
            ? files.TryCheckWrite(path, origin, "path", out error)
            : files.TryCheckRead(path, origin, "path", out error);
    }

    /// <summary>Writes the document to a temporary file next to the target, flushes it, and moves it into place; a
    /// failure deletes the
    /// temporary file, so no partial file stays.</summary>
    /// <param name="path">The target file (checked).</param>
    /// <param name="utf8">The document.</param>
    /// <param name="error"><c>Failed</c> naming the file and the reason.</param>
    /// <returns><see langword="true"/> when written.</returns>
    private static bool _TryWriteFile(string path, byte[] utf8, [NotNullWhen(false)] out CommandError? error)
    {
        string temporary = Invariant($"{path}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(utf8);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException)
        {
            _TryDelete(temporary);
            error = new CommandError(CommandErrorCode.Failed,
                Invariant($"The layout cannot be written to {AgentFileAccess.ClipPath(path)}: {exception.Message}"), "path");
            return false;
        }
    }

    /// <summary>Deletes a temporary file of a failed write; a failure to delete is ignored (the file has a unique name
    /// and is never
    /// read).</summary>
    /// <param name="path">The temporary file.</param>
    private static void _TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Ignored on purpose: the write already failed with its own sentence; a stray temporary file harms no later
            // write.
            _ = exception;
        }
    }

    /// <summary>Reads a layout file: its size is checked against <c>ui.layoutImportSize</c> before any byte is read,
    /// and the file is
    /// read whole into one buffer of that size.</summary>
    /// <param name="path">The file (checked).</param>
    /// <param name="limit">The live <c>ui.layoutImportSize</c>.</param>
    /// <param name="utf8">The content.</param>
    /// <param name="error">The size refusal, <c>NotFound</c>, or <c>Failed</c> naming the file and the reason.</param>
    /// <returns><see langword="true"/> when read.</returns>
    /// <remarks>Perf: one buffer of the file's size, bounded by the limit; the parser needs the whole document. A file
    /// that grows
    /// between the size check and the read is refused instead of cut.</remarks>
    private static bool _TryReadFile(string path, Limit limit, [NotNullWhen(true)] out byte[]? utf8, [NotNullWhen(
        false)] out CommandError? error)
    {
        utf8 = null;
        string clipped = AgentFileAccess.ClipPath(path);
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1,
                FileOptions.SequentialScan);
            long length = stream.Length;
            if (length > limit.Ceiling)
            {
                error = LayoutDocument.SizeRefusal(limit, length);
                return false;
            }

            if (length > Array.MaxLength)
            {
                error = new CommandError(CommandErrorCode.Failed, Invariant($"The layout file {clipped} is larger than one read can hold."), "path");
                return false;
            }

            byte[] buffer = new byte[length];
            stream.ReadExactly(buffer);
            if (stream.ReadByte() != -1)
            {
                error = new CommandError(CommandErrorCode.Failed, Invariant($"The layout file {clipped} grew while it was read."), "path");
                return false;
            }

            utf8 = buffer;
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            error = new CommandError(CommandErrorCode.NotFound, Invariant($"The layout file {clipped} does not exist."), "path");
            return false;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException)
        {
            error = new CommandError(CommandErrorCode.Failed, Invariant($"The layout file {clipped} cannot be read: {exception.Message}"), "path");
            return false;
        }
    }

    /// <summary>Replaces the state of a widget.</summary>
    /// <param name="parameters">Widget and state.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> SetStateAsync(WidgetStateParameters parameters, CommandContext context) =>
        ValueTask.FromResult(services.Ui.Dashboard.TrySetState(parameters.Widget, JsonSerializer.SerializeToUtf8Bytes(
            parameters.State),
            out CommandError? error)
            ? CommandResult.Ok<Done>(new())
            : CommandResult.Fail<Done>(error.Value));

    /// <summary>Sets the palette color of a widget.</summary>
    /// <param name="parameters">Widget and color.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> SetColorAsync(WidgetColorParameters parameters, CommandContext context) =>
        ValueTask.FromResult(services.Ui.Dashboard.TrySetColor(parameters.Widget, parameters.Color,
            out CommandError? error)
            ? CommandResult.Ok<Done>(new())
            : CommandResult.Fail<Done>(error.Value));

    /// <summary>Sets the status line of a widget through the web package's route; refused without one.</summary>
    /// <param name="parameters">Widget, state, and parts (checked by the definition).</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or the route's refusal (<c>NotFound</c> for a widget that does not exist, <c>InvalidState</c> for
    /// a type without
    /// a status line).</returns>
    internal ValueTask<CommandResult<Done>> SetStatusAsync(WidgetStatusParameters parameters, CommandContext context)
    {
        if (services.Ui.Dashboard.Registry.StatusRoute is not { } route)
        {
            return ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.InvalidState,
                "This application shows no widget status lines.")));
        }

        WidgetStatusItem status = new(parameters.State, parameters.Parts ?? []);
        return ValueTask.FromResult(route.TrySet(new WidgetId(parameters.Widget), status, out CommandError? error)
            ? CommandResult.Ok<Done>(new())
            : CommandResult.Fail<Done>(error.Value));
    }

    /// <summary>Closes a widget, cancels its widget popup (its opener receives not answered), and drops its status
    /// line; a dry run
    /// only checks it. The close
    /// never asks: the question of a header close is the frame's (agents and commands close at once).</summary>
    /// <param name="parameters">The widget.</param>
    /// <param name="context">The call (dry run).</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> CloseAsync(WidgetIdParameters parameters, CommandContext context)
    {
        if (!services.Ui.Dashboard.TryClose(parameters.Widget, context.DryRun, out CommandError? error))
        {
            return ValueTask.FromResult(CommandResult.Fail<Done>(error.Value));
        }

        if (!context.DryRun)
        {
            services.Ui.Popups.CancelForWidget(new WidgetId(parameters.Widget));
            services.Ui.Dashboard.Registry.StatusRoute?.Forget(new WidgetId(parameters.Widget));
        }

        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>The answer of a layout change.</summary>
    /// <param name="layout">The layout, or null on a refusal.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>The answer.</returns>
    private ValueTask<CommandResult<DashboardReadResult>> _Answer(DashboardLayout? layout, CommandError? error) =>
        layout is null
        ? ValueTask.FromResult(CommandResult.Fail<DashboardReadResult>(error ?? new CommandError(CommandErrorCode
            .Failed, "The dashboard did not change.")))
        : _Ok(layout);

    /// <summary>The dashboard read of a layout: shown widgets and the count kept for missing plugins.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The answer.</returns>
    private ValueTask<CommandResult<DashboardReadResult>> _Ok(DashboardLayout layout)
    {
        DashboardState dashboard = services.Ui.Dashboard;
        IWidgetStatusRoute? statuses = dashboard.Registry.StatusRoute;
        List<DashboardItem> items = [];
        int kept = 0;
        int index = -1;
        foreach (DashboardColumn column in layout.Columns)
        {
            // The stored index counts every column, also the hidden ones, because dashboard.move takes the stored
            // index.
            index++;
            if (!dashboard.TryFindType(column.TypeId, out WidgetType? type))
            {
                kept++;
                continue;
            }

            // No state yet means the default: a plain widget of a plugin whose kept states were not restored (the run
            // was refused).
            using JsonDocument state = JsonDocument.Parse(string.IsNullOrEmpty(column.StateJson)
                ? type.DefaultStateJson
                : column.StateJson);

            // A type without a status line answers none, whatever the route holds.
            WidgetStatusItem? status = type.HasStatusLine
                ? statuses?.Read(column.Widget)
                : null;
            items.Add(new DashboardItem(column.Widget.Value, index, column.TypeId, type.Title.Resolve(services.Texts,
                "en"), column.WidthShare,
                column.Placement, state.RootElement.Clone(), type.MinWidthRem, column.Color, status));
        }

        return ValueTask.FromResult(CommandResult.Ok(new DashboardReadResult(items, kept)));
    }
}
