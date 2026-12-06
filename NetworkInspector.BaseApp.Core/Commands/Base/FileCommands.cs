// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>files.list</c>.</summary>
/// <param name="Path">A fully qualified folder path.</param>
/// <param name="Filter">Simple patterns split by <c>;</c> (for example <c>*.json;*.txt</c>); files match any, folders
/// always show;
/// null lists every file.</param>
/// <param name="Cursor">The cursor of a previous page, or null.</param>
/// <param name="PageSize">Rows per page, 1 to the ceiling of <c>agent.pageRows</c>; null for that ceiling.</param>
public sealed record FilesListParameters(string Path, string? Filter = null, string? Cursor = null, int? PageSize =
    null);

/// <summary>One entry of a folder.</summary>
/// <param name="Name">The file or folder name (from the file system: untrusted).</param>
/// <param name="Folder">Whether it is a folder.</param>
/// <param name="Size">The size in bytes of a file; null for a folder.</param>
/// <param name="Modified">The last write time (UTC).</param>
public sealed record FileEntry([property: UntrustedText] string Name, bool Folder, long? Size, DateTimeOffset Modified);

/// <summary>The answer of <c>files.list</c>: one page of a folder.</summary>
/// <param name="Path">The listed folder.</param>
/// <param name="Entries">Folders first, then files, by name ignoring case.</param>
/// <param name="Total">Entries of the whole filtered listing.</param>
/// <param name="Cursor">The cursor of the next page, or null.</param>
/// <param name="FilteredOut">Files of the folder that the filter left out, the same on every page; 0 without a filter.
/// Folders and
/// the files the listing skips anyway (hidden, system, inaccessible) never count. The file browser says how many files
/// its type
/// filter hides from this count.</param>
public sealed record FilesListResult(string Path, [property: UntrustedText] IReadOnlyList<FileEntry> Entries,
    long Total, string? Cursor,
    long FilteredOut = 0);

/// <summary>The command of the file browser: list a folder.</summary>
public static class FileCommands
{
    /// <summary>The longest path or filter.</summary>
    private const int _MaxText = 4096;

    /// <summary><c>files.list</c>: one page of a folder's entries.</summary>
    public static CommandDefinition<FilesListParameters, FilesListResult> List { get; } = new("files.list",
        "Lists a folder: folders first, then files matching the filter, one page at a time, with the count of files the filter left out; "
        + "a folder above ui.fileListEntries is refused.",
        CommandKind.Read,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Path, _MaxText, "path")
            ?? (parameters.Filter is { } filter ? BaseCommandSet.CheckLength(filter, _MaxText, "filter") : null),
        examples: [new CommandExample("A folder's JSON files", "{\"path\":\"C:\\\\data\",\"filter\":\"*.json\"}")]);
}
