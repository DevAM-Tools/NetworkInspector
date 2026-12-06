// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The view of <see cref="BasePopups.FileBrowser"/>: a typed path, the parent folder, a filter with the count
/// of the files it
/// hides, the entries of one folder (folders first), multi-select within one folder, a file name for a save, and the
/// choose button of
/// the mode; for a setting the head names the setting (<see cref="SettingTitle"/>).</summary>
/// <remarks>Listing runs <c>files.list</c> with origin Ui (every page of a folder, at most <c>ui.fileListEntries</c>
/// entries); a
/// limit refusal shows its sentence. The answer is checked by the core (existence, one folder, the agent folders for
/// agents).</remarks>
public partial class FileBrowser
{
    /// <summary>The next id of this process.</summary>
    private static long _NextId;

    /// <summary>The id of the name field.</summary>
    private readonly string _NameId = Invariant($"ni-file-name-{Interlocked.Increment(ref _NextId)}");

    /// <summary>The selected entry names of the current folder.</summary>
    private readonly HashSet<string> _Selected = new(StringComparer.Ordinal);

    /// <summary>Runs <c>files.list</c>.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The current folder.</summary>
    private string _Folder = string.Empty;

    /// <summary>The text of the path field.</summary>
    private string _Typed = string.Empty;

    /// <summary>The filter patterns of the parameters.</summary>
    private IReadOnlyList<string> _Filters = [];

    /// <summary>The chosen filter; empty for all files.</summary>
    private string _Filter = string.Empty;

    /// <summary>The entries of the current folder.</summary>
    private IReadOnlyList<FileEntry> _Entries = [];

    /// <summary>The files of the current folder that the chosen filter hides
    /// (<see cref="FilesListResult.FilteredOut"/>); 0 without a
    /// filter. Above 0 the browser shows the line <c>3 files are hidden by the type filter *.dll</c>.</summary>
    private long _FilteredOut;

    /// <summary>The file name of a save.</summary>
    private string _Name = string.Empty;

    /// <summary>A problem of the typed path or of the listing, or null.</summary>
    private string? _Problem;

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <summary>Whether the start folder was listed.</summary>
    private bool _Started;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The label of the choose button.</summary>
    private string _ChooseLabel => Parameters.Mode switch
    {
        FileBrowserMode.Save => _T.Save,
        FileBrowserMode.Folder => _T.ChooseFolder,
        _ => _T.Open,
    };

    /// <summary>The head of a file browser that serves a setting: <c>Choose a folder for {key}</c> in folder mode, else
    /// <c>Choose a file for {key}</c>; null without <see cref="FileBrowserParameters.ForSetting"/> (the frame shows the
    /// type's title).
    /// The popup frame's title reads it, so the header and the trail name the same.</summary>
    /// <param name="parameters">The popup's parameters.</param>
    /// <param name="texts">The base texts of the window language.</param>
    /// <returns>The head, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Security: the key comes from the parameters, which an agent may set through <c>ui.popup.open</c>;
    /// Blazor shows it as
    /// text, never as markup, like the confirm popup's own title. Residual risk: a long text wraps in the
    /// header.</remarks>
    internal static string? SettingTitle(FileBrowserParameters parameters, BaseTexts texts)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(texts);
        if (parameters.ForSetting is not { Length: > 0 } key)
        {
            return null;
        }

        return parameters.Mode == FileBrowserMode.Folder
            ? texts.FolderBrowserForSetting(key)
            : texts.FileBrowserForSetting(key);
    }

    /// <summary>Whether the choose button answers now.</summary>
    private bool _CanChoose => _Problem is null && Parameters.Mode switch
    {
        FileBrowserMode.Open => _Selected.Count > 0,
        FileBrowserMode.Save => _Name.Trim().Length > 0,
        _ => _Folder.Length > 0,
    };

    /// <summary>Lists the start folder once.</summary>
    /// <returns>A task.</returns>
    protected override async Task OnParametersSetAsync()
    {
        ArgumentNullException.ThrowIfNull(Parameters);
        if (_Started)
        {
            return;
        }

        _Started = true;
        _Filters = Parameters.Filters ?? [];
        _Filter = _Filters.Count > 0
            ? _Filters[0]
            : string.Empty;
        _Name = Parameters.SuggestedName ?? string.Empty;
        string start = Parameters.StartFolder is { Length: > 0 } given
            ? given
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        await _ListAsync(start).ConfigureAwait(true);
    }

    /// <summary>Lists a folder: every page of <c>files.list</c> and the count of files the filter hides; a refusal
    /// shows its sentence
    /// and keeps the folder shown before.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>A task.</returns>
    private async Task _ListAsync(string folder)
    {
        List<FileEntry> entries = [];
        long filteredOut = 0;
        string? cursor = null;
        do
        {
            JsonObject parameters = new() { ["path"] = folder };
            if (_Filter.Length > 0)
            {
                parameters["filter"] = _Filter;
            }

            if (cursor is not null)
            {
                parameters["cursor"] = cursor;
            }

            JsonCommandAnswer answer = await _Commands.RunAsync("files.list", parameters.ToJsonString(), toastOnRefusal: false)
                .ConfigureAwait(true);
            if (!answer.Ok || answer.ResultJson is null)
            {
                _Problem = answer.Error?.Message ?? _T.PathMissing(folder);
                return;
            }

            FilesListResult page = JsonSerializer.Deserialize<FilesListResult>(answer.ResultJson, BaseJson.Options)!;
            entries.AddRange(page.Entries);
            // Every page carries the count of the whole listing; the last page read is the one shown.
            filteredOut = page.FilteredOut;
            cursor = page.Cursor;
        }
        while (cursor is not null);

        _Folder = folder;
        _Typed = folder;
        _Entries = entries;
        _FilteredOut = filteredOut;
        _Selected.Clear();
        _Problem = null;
        _Refusal = null;
    }

    /// <summary>The parent folder.</summary>
    /// <returns>A task.</returns>
    private async Task _UpAsync()
    {
        if (Path.GetDirectoryName(_Folder) is { Length: > 0 } parent)
        {
            await _ListAsync(parent).ConfigureAwait(true);
        }
    }

    /// <summary>A typed path: a folder is entered, a file is selected in its folder, a missing path shows a
    /// problem.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private async Task _OnTypedAsync(ChangeEventArgs args)
    {
        string path = (args.Value?.ToString() ?? string.Empty).Trim();
        _Typed = path;
        if (path.Length > 0 && Path.IsPathFullyQualified(path) && Directory.Exists(path))
        {
            await _ListAsync(path).ConfigureAwait(true);
            return;
        }

        if (path.Length > 0 && Path.IsPathFullyQualified(path) && File.Exists(path) && Path.GetDirectoryName(
            path) is { } folder)
        {
            await _ListAsync(folder).ConfigureAwait(true);
            _Typed = path;
            _ = _Selected.Add(Path.GetFileName(path));
            if (Parameters.Mode == FileBrowserMode.Save)
            {
                _Name = Path.GetFileName(path);
            }

            return;
        }

        _Problem = _T.PathMissing(path);
    }

    /// <summary>A new filter lists the folder again.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private async Task _OnFilterAsync(ChangeEventArgs args)
    {
        _Filter = args.Value?.ToString() ?? string.Empty;
        await _ListAsync(_Folder).ConfigureAwait(true);
    }

    /// <summary>A click selects; Ctrl or Meta adds to the selection (Open with MultiSelect).</summary>
    /// <param name="args">The click.</param>
    /// <param name="entry">The entry.</param>
    private void _OnClick(MouseEventArgs args, FileEntry entry)
    {
        bool add = (args.CtrlKey || args.MetaKey) && Parameters.MultiSelect && Parameters.Mode == FileBrowserMode.Open
            && !entry.Folder;
        if (!add)
        {
            _Selected.Clear();
        }

        if (add && _Selected.Contains(entry.Name))
        {
            _ = _Selected.Remove(entry.Name);
        }
        else if (entry.Folder == (Parameters.Mode == FileBrowserMode.Folder) || !entry.Folder)
        {
            _ = _Selected.Add(entry.Name);
        }

        if (!entry.Folder && Parameters.Mode == FileBrowserMode.Save)
        {
            _Name = entry.Name;
        }

        _Problem = null;
        _Typed = Path.Combine(_Folder, entry.Name);
    }

    /// <summary>Double click: a folder is entered; a file is chosen.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private async Task _OnOpenEntryAsync(FileEntry entry)
    {
        if (entry.Folder)
        {
            await _ListAsync(Path.Combine(_Folder, entry.Name)).ConfigureAwait(true);
            return;
        }

        _Selected.Clear();
        _ = _Selected.Add(entry.Name);
        await _ChooseAsync().ConfigureAwait(true);
    }

    /// <summary>Enter on an entry opens it; Space selects it.</summary>
    /// <param name="args">The key.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private async Task _OnKeyAsync(KeyboardEventArgs args, FileEntry entry)
    {
        if (args.Key == "Enter")
        {
            await _OnOpenEntryAsync(entry).ConfigureAwait(true);
        }
        else if (args.Key == " ")
        {
            _OnClick(new MouseEventArgs { CtrlKey = args.CtrlKey, MetaKey = args.MetaKey }, entry);
        }
    }

    /// <summary>Answers with the chosen paths; a refusal shows its sentence.</summary>
    /// <returns>A task.</returns>
    private async Task _ChooseAsync()
    {
        if (!_CanChoose)
        {
            return;
        }

        IReadOnlyList<string> paths = Parameters.Mode switch
        {
            FileBrowserMode.Save => [Path.Combine(_Folder, _Name.Trim())],
            FileBrowserMode.Folder => [_Selected.Count == 1 ? Path.Combine(_Folder, _Selected.First()) : _Folder],
            _ => [.. _Entries.Where(entry => _Selected.Contains(entry.Name)).Select(entry => Path.Combine(_Folder, entry
                .Name))],
        };
        _Refusal = await AnswerAsync(BasePopups.ChooseButton, new FileBrowserResult(paths)).ConfigureAwait(true);
    }
}
