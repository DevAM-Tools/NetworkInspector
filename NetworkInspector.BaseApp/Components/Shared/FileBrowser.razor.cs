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

    /// <summary>The composition (network path check for caller Deny).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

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

    /// <summary>A note from a start-folder fallback (for example a missing or network start folder), cleared on the
    /// next navigation.</summary>
    private string? _StartNote;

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

    /// <summary>Builds the ordered, de-duplicated start folder fallback chain: caller's start folder, documents,
    /// home, and the system drive root.</summary>
    /// <param name="callerStart">Caller's requested start folder, or <see langword="null"/>.</param>
    /// <param name="documents">User's documents folder, or <see langword="null"/>.</param>
    /// <param name="home">User's home folder, or <see langword="null"/>.</param>
    /// <param name="systemRoot">System drive root (for example <c>C:\</c> or <c>/</c>), or
    /// <see langword="null"/>.</param>
    /// <returns>The non-empty candidate folders without duplicates.</returns>
    internal static IReadOnlyList<string> StartFolders(string? callerStart, string? documents, string? home,
        string? systemRoot)
    {
        StringComparer comparer = OperatingSystem.IsLinux()
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;
        List<string> result = [];
        HashSet<string> seen = new(comparer);
        foreach (string? candidate in new[] { callerStart, documents, home, systemRoot })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string trimmed = candidate.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    /// <summary>Lists the start folder once, falling back through documents, home, and the system drive root with a
    /// note for the first refusal.</summary>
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
        string? systemRoot = OperatingSystem.IsWindows()
            ? Path.GetPathRoot(Environment.SystemDirectory)
            : "/";
        IReadOnlyList<string> candidates = StartFolders(
            Parameters.StartFolder,
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            systemRoot);
        string? firstProblem = null;
        foreach (string candidate in candidates)
        {
            (bool ok, List<FileEntry> entries, long filteredOut, CommandError? error) =
                await _TryListAsync(candidate, _Filter).ConfigureAwait(true);
            if (ok)
            {
                _ApplyFolder(candidate, entries, filteredOut, firstProblem);
                return;
            }

            firstProblem ??= error?.Message ?? _T.PathMissing(candidate);
        }

        _Problem = firstProblem ?? _T.PathMissing(Parameters.StartFolder ?? string.Empty);
    }

    /// <summary>Lists a folder: every page of <c>files.list</c> and the count of files the filter hides; a refusal
    /// shows its sentence and keeps the folder shown before.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>A task.</returns>
    private async Task _ListAsync(string folder)
    {
        (bool ok, List<FileEntry> entries, long filteredOut, CommandError? error) =
            await _TryListAsync(folder, _Filter).ConfigureAwait(true);
        if (!ok)
        {
            _Problem = error?.Message ?? _T.PathMissing(folder);
            return;
        }

        _ApplyFolder(folder, entries, filteredOut, startNote: null);
    }

    /// <summary>Applies a successfully listed folder to the view state.</summary>
    private void _ApplyFolder(string folder, List<FileEntry> entries, long filteredOut, string? startNote)
    {
        _Folder = folder;
        _Typed = folder;
        _Entries = entries;
        _FilteredOut = filteredOut;
        _Selected.Clear();
        _StartNote = startNote;
        _Problem = null;
        _Refusal = null;
    }

    /// <summary>Runs <c>files.list</c> for every page of <paramref name="folder"/> after enforcing a caller's
    /// <see cref="NetworkPermission.Deny"/>.</summary>
    /// <param name="folder">The folder path.</param>
    /// <param name="filter">The active filter text (empty for all files).</param>
    /// <returns>Whether the listing succeeded, its entries, filtered-out count, and error on failure.</returns>
    private async Task<(bool Ok, List<FileEntry> Entries, long FilteredOut, CommandError? Error)> _TryListAsync(
        string folder, string filter)
    {
        if (Parameters.Network == NetworkPermission.Deny
            && !_Composition.Files.TryCheckNetwork(folder, NetworkPermission.Deny, out string? denied))
        {
            return (false, [], 0, new CommandError(CommandErrorCode.NotAllowed, denied, "path"));
        }

        List<FileEntry> entries = [];
        long filteredOut = 0;
        string? cursor = null;
        do
        {
            JsonObject parameters = new() { ["path"] = folder };
            if (filter.Length > 0)
            {
                parameters["filter"] = filter;
            }

            if (cursor is not null)
            {
                parameters["cursor"] = cursor;
            }

            JsonCommandAnswer answer = await _Commands.RunAsync("files.list", parameters.ToJsonString(),
                toastOnRefusal: false).ConfigureAwait(true);
            if (!answer.Ok || answer.ResultJson is null)
            {
                return (false, [], 0, answer.Error);
            }

            FilesListResult page = JsonSerializer.Deserialize<FilesListResult>(answer.ResultJson, BaseJson.Options)!;
            entries.AddRange(page.Entries);
            filteredOut = page.FilteredOut;
            cursor = page.Cursor;
        }
        while (cursor is not null);

        return (true, entries, filteredOut, null);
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

    /// <summary>A typed path: checked by the network rule and listed through <c>files.list</c> without touching the
    /// file system directly; a folder is entered, a file is selected in its parent folder (retrying unfiltered if the
    /// filter hides it), and a missing or refused path shows its problem.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private async Task _OnTypedAsync(ChangeEventArgs args)
    {
        string path = (args.Value?.ToString() ?? string.Empty).Trim();
        _Typed = path;
        if (path.Length == 0 || !Path.IsPathFullyQualified(path))
        {
            _Problem = _T.PathMissing(path);
            return;
        }

        if (Parameters.Network == NetworkPermission.Deny
            && !_Composition.Files.TryCheckNetwork(path, NetworkPermission.Deny, out string? denied))
        {
            _Problem = denied;
            return;
        }

        // First try listing the typed path as a folder.
        (bool folderOk, List<FileEntry> folderEntries, long folderFiltered, CommandError? folderError) =
            await _TryListAsync(path, _Filter).ConfigureAwait(true);
        if (folderOk)
        {
            _ApplyFolder(path, folderEntries, folderFiltered, startNote: null);
            return;
        }

        if (folderError is { Code: CommandErrorCode.NotAllowed or CommandErrorCode.LimitExceeded })
        {
            _Problem = folderError.Value.Message;
            return;
        }

        // Otherwise inspect its parent folder via files.list to see if it names an existing file.
        string? parent = Path.GetDirectoryName(path);
        string fileName = Path.GetFileName(path);
        if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(fileName))
        {
            _Problem = folderError?.Message ?? _T.PathMissing(path);
            return;
        }

        (bool parentOk, List<FileEntry> parentEntries, long parentFiltered, CommandError? parentError) =
            await _TryListAsync(parent, _Filter).ConfigureAwait(true);
        if (!parentOk)
        {
            _Problem = parentError?.Message ?? _T.PathMissing(path);
            return;
        }

        StringComparison comparison = OperatingSystem.IsLinux()
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        FileEntry? found = parentEntries.FirstOrDefault(entry => !entry.Folder
            && string.Equals(entry.Name, fileName, comparison));
        if (found is null && parentFiltered > 0 && _Filter.Length > 0)
        {
            (bool allOk, List<FileEntry> allEntries, _, _) =
                await _TryListAsync(parent, string.Empty).ConfigureAwait(true);
            if (allOk)
            {
                found = allEntries.FirstOrDefault(entry => !entry.Folder
                    && string.Equals(entry.Name, fileName, comparison));
                if (found is not null)
                {
                    _Filter = string.Empty;
                    parentEntries = allEntries;
                    parentFiltered = 0;
                }
            }
        }

        if (found is not null)
        {
            _ApplyFolder(parent, parentEntries, parentFiltered, startNote: null);
            _Typed = path;
            _ = _Selected.Add(found.Name);
            if (Parameters.Mode == FileBrowserMode.Save)
            {
                _Name = found.Name;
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
