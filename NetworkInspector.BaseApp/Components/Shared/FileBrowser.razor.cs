// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The view of <see cref="BasePopups.FileBrowser"/>: a typed path, parent navigation (including the Windows
/// drives view and header drive switcher), a filter with the count of the files it hides, the entries of one folder
/// (folders first) with compact IEC size and local timestamp, multi-select within one parent folder for <c>Open</c>
/// and <c>Folder</c> modes (with touch-operable non-nested checkboxes), async loading with cancellation, a file name
/// for a save, and the choose button of the mode; for a setting the head names the setting
/// (<see cref="SettingTitle"/>).</summary>
/// <remarks>Listing runs <c>files.list</c> and <c>files.drives</c> with origin Ui, bounded by
/// <c>ui.fileListEntries</c> and <c>ui.fileListTimeout</c>; a limit refusal shows its sentence. Every navigation
/// cancels any in-flight load and discards stale responses. The answer is checked by the core (existence, one folder,
/// no duplicates, the agent folders for agents).</remarks>
public partial class FileBrowser
{
    /// <summary>The next id of this process.</summary>
    private static long _NextId;

    /// <summary>The id of the name field.</summary>
    private readonly string _NameId = Invariant($"ni-file-name-{Interlocked.Increment(ref _NextId)}");

    /// <summary>The selected entry names of the current folder.</summary>
    private readonly HashSet<string> _Selected = new(StringComparer.Ordinal);

    /// <summary>Runs <c>files.list</c> and <c>files.drives</c>.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The composition (network path check and OS drive support).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The shell script bridge (coarse-pointer detection).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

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

    /// <summary>Cached display row avoiding per-render size and timestamp reformatting.</summary>
    private sealed record DisplayRow(FileEntry Entry, string SizeText, string ModifiedText);

    /// <summary>The entries of the current folder.</summary>
    private IReadOnlyList<FileEntry> _Entries = [];

    /// <summary>Pre-formatted rows for the current folder.</summary>
    private List<DisplayRow> _Rows = [];

    /// <summary>Permitted Windows drives shown in the header switcher and drives view.</summary>
    private IReadOnlyList<DriveEntry> _Drives = [];

    /// <summary>Whether the drives view is currently displayed instead of a folder listing.</summary>
    private bool _InDrivesView;

    /// <summary>Whether startup drive enumeration failed or timed out.</summary>
    private bool _DrivesLoadFailed;

    /// <summary>Whether a drive or folder listing request is currently in flight.</summary>
    private bool _Loading;

    /// <summary>Whether the browser reports <c>(pointer: coarse)</c> (touch interaction).</summary>
    private bool _CoarsePointer;

    /// <summary>Suppresses the synthetic button click emitted right after Space/Enter keydown handling.</summary>
    private bool _SuppressSyntheticClick;

    /// <summary>Cancels the currently running drive or folder listing request.</summary>
    private CancellationTokenSource? _LoadCts;

    /// <summary>Monotonic generation counter used to discard late responses after a pivot or cancel.</summary>
    private long _LoadGeneration;

    /// <summary>Set once <see cref="Dispose"/> has run so late continuations never mutate UI state.</summary>
    private bool _Disposed;

    /// <summary>The files of the current folder that the chosen filter hides
    /// (<see cref="FilesListResult.FilteredOut"/>); 0 without a filter.</summary>
    private long _FilteredOut;

    /// <summary>The file name of a save.</summary>
    private string _Name = string.Empty;

    /// <summary>A non-blocking note from startup drive-load failure or start-folder fallback, cleared on explicit
    /// navigation.</summary>
    private string? _StartNote;

    /// <summary>A problem of the typed path or of the listing, or null.</summary>
    private string? _Problem;

    /// <summary>The refusal of the last answer, or null.</summary>
    private string? _Refusal;

    /// <summary>Whether the start sequence was initiated.</summary>
    private bool _Started;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Whether Windows drive navigation (header switcher and drives view) is enabled.</summary>
    private bool _ShowDrives => _Composition.Files.SupportsDrives;

    /// <summary>Whether the header drive switcher is disabled because startup drive enumeration failed.</summary>
    private bool _DrivesSwitcherDisabled => _DrivesLoadFailed;

    /// <summary>The drive path currently selected in the header drive switcher, or empty for the Drives
    /// option.</summary>
    private string _SelectedDrive
    {
        get
        {
            if (_InDrivesView || _Folder.Length == 0)
            {
                return string.Empty;
            }

            string? root = Path.GetPathRoot(_Folder);
            if (string.IsNullOrEmpty(root))
            {
                return string.Empty;
            }

            foreach (DriveEntry drive in _Drives)
            {
                if (string.Equals(drive.Path, root, StringComparison.OrdinalIgnoreCase))
                {
                    return drive.Path;
                }
            }

            return string.Empty;
        }
    }

    /// <summary>The label of the choose button.</summary>
    private string _ChooseLabel => Parameters.Mode switch
    {
        FileBrowserMode.Save => _T.Save,
        FileBrowserMode.Folder => _T.ChooseFolder,
        _ => _T.Open,
    };

    /// <summary>The head of a file browser that serves a setting: <c>Choose a folder for {key}</c> in folder mode, else
    /// <c>Choose a file for {key}</c>; null without <see cref="FileBrowserParameters.ForSetting"/> (the frame shows the
    /// type's title).</summary>
    /// <param name="parameters">The popup's parameters.</param>
    /// <param name="texts">The base texts of the window language.</param>
    /// <returns>The head, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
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

    /// <summary>Whether stepping up from the current view reaches a parent folder or the Windows drives view.</summary>
    private bool _CanUp
    {
        get
        {
            if (_InDrivesView || _Folder.Length == 0)
            {
                return false;
            }

            if (Path.GetDirectoryName(_Folder) is { Length: > 0 })
            {
                return true;
            }

            return _ShowDrives;
        }
    }

    /// <summary>Whether the choose button answers now.</summary>
    private bool _CanChoose
    {
        get
        {
            if (_Loading || _InDrivesView || _Problem is not null)
            {
                return false;
            }

            return Parameters.Mode switch
            {
                FileBrowserMode.Open => _Selected.Count > 0,
                FileBrowserMode.Save => _Name.Trim().Length > 0,
                _ => _Folder.Length > 0,
            };
        }
    }

    /// <summary>Localized reason shown in tooltip and <c>aria-description</c> while Choose is disabled.</summary>
    private string _ChooseDisabledReason
    {
        get
        {
            if (_Loading)
            {
                return _T.WaitForLoadToFinish;
            }

            if (_InDrivesView)
            {
                return _T.ChooseDisabledInDrivesView;
            }

            if (_Problem is { Length: > 0 } problem)
            {
                return problem;
            }

            return Parameters.Mode switch
            {
                FileBrowserMode.Open => _T.SelectFileFirst,
                FileBrowserMode.Save => _T.EnterFileNameFirst,
                _ => _T.PathMissing(_Typed),
            };
        }
    }

    /// <summary>Whether <paramref name="entry"/> is disabled in the current mode (files in <c>Folder</c>
    /// mode).</summary>
    private bool _IsDisabledEntry(FileEntry entry) =>
        Parameters.Mode == FileBrowserMode.Folder && !entry.Folder;

    /// <summary>Whether <paramref name="entry"/> is selectable in the current mode.</summary>
    private bool _IsSelectable(FileEntry entry) => Parameters.Mode switch
    {
        FileBrowserMode.Folder => entry.Folder,
        _ => !entry.Folder,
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

    /// <summary>Returns the localized drive kind text for a <c>files.drives</c> wire kind.</summary>
    /// <param name="wireKind">The lowercase wire kind (<c>fixed</c>, <c>removable</c>, <c>network</c>, <c>cdRom</c>,
    /// <c>ram</c>, <c>unknown</c>).</param>
    /// <param name="texts">The active base texts.</param>
    /// <returns>The localized kind text.</returns>
    internal static string DriveKindLabel(string wireKind, BaseTexts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return wireKind switch
        {
            "fixed" => texts.DriveKindFixed,
            "removable" => texts.DriveKindRemovable,
            "network" => texts.DriveKindNetwork,
            "cdRom" => texts.DriveKindCdRom,
            "ram" => texts.DriveKindRam,
            _ => texts.DriveKindUnknown,
        };
    }

    /// <summary>Cancels any in-flight file or drive load when the popup closes.</summary>
    public void Dispose()
    {
        _Disposed = true;
        _CancelInFlight();
        GC.SuppressFinalize(this);
    }

    /// <summary>Detects coarse-pointer touch environments once after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _CoarsePointer = await _Script.IsCoarsePointerAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Loads permitted drives (on Windows) and lists the start folder once, falling back through documents,
    /// home, and the system drive root with a note for the first refusal.</summary>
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

        (long generation, CancellationToken token) = _BeginLoad();
        string? drivesNote = null;
        if (_ShowDrives)
        {
            (bool drivesOk, IReadOnlyList<DriveEntry> drives, CommandError? drivesError) =
                await _TryLoadDrivesAsync(token).ConfigureAwait(true);
            if (!_IsCurrent(generation))
            {
                return;
            }

            if (drivesOk)
            {
                _Drives = drives;
                _DrivesLoadFailed = false;
            }
            else if (drivesError is not { Code: CommandErrorCode.Cancelled })
            {
                _Drives = [];
                _DrivesLoadFailed = true;
                drivesNote = _T.DrivesLoadFailed;
            }
        }

        string? systemRoot = _ShowDrives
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
                await _TryListAsync(candidate, _Filter, token).ConfigureAwait(true);
            if (!_IsCurrent(generation))
            {
                return;
            }

            if (ok)
            {
                _Loading = false;
                string? note = _CombineNotes(firstProblem, drivesNote);
                _ApplyFolder(candidate, entries, filteredOut, note);
                return;
            }

            if (error is { Code: CommandErrorCode.Cancelled })
            {
                return;
            }

            firstProblem ??= error?.Message ?? _T.PathMissing(candidate);
        }

        _Loading = false;
        _StartNote = drivesNote;
        _Problem = firstProblem ?? _T.PathMissing(Parameters.StartFolder ?? string.Empty);
    }

    /// <summary>Combines optional start-folder fallback and drive-load notes into one sentence line.</summary>
    private static string? _CombineNotes(string? first, string? second)
    {
        if (first is null)
        {
            return second;
        }

        if (second is null)
        {
            return first;
        }

        return Invariant($"{first} {second}");
    }

    /// <summary>Starts a new load generation, cancels any previous in-flight load, and shows the loading
    /// status.</summary>
    private (long Generation, CancellationToken Token) _BeginLoad()
    {
        _CancelInFlight();
        _LoadCts = new();
        long generation = Interlocked.Increment(ref _LoadGeneration);
        _Loading = true;
        _Problem = null;
        StateHasChanged();
        return (generation, _LoadCts.Token);
    }

    /// <summary>Cancels and disposes the active load token source.</summary>
    private void _CancelInFlight()
    {
        CancellationTokenSource? previous = _LoadCts;
        _LoadCts = null;
        if (previous is not null)
        {
            try
            {
                previous.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already disposed by a concurrent cancellation or component disposal.
            }

            previous.Dispose();
        }
    }

    /// <summary>Aborts any active load and advances the generation so late responses are discarded.</summary>
    private void _AbortInFlight()
    {
        _CancelInFlight();
        _ = Interlocked.Increment(ref _LoadGeneration);
        _Loading = false;
    }

    /// <summary>Whether <paramref name="generation"/> is still the active load generation and the component is
    /// alive.</summary>
    private bool _IsCurrent(long generation) =>
        !_Disposed && generation == Volatile.Read(ref _LoadGeneration);

    /// <summary>Lists a folder: every page of <c>files.list</c> and the count of files the filter hides; a refusal
    /// shows its sentence and keeps the view shown before; cancellation stays silent.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>A task.</returns>
    private async Task _ListAsync(string folder)
    {
        (long generation, CancellationToken token) = _BeginLoad();
        (bool ok, List<FileEntry> entries, long filteredOut, CommandError? error) =
            await _TryListAsync(folder, _Filter, token).ConfigureAwait(true);
        if (!_IsCurrent(generation))
        {
            return;
        }

        _Loading = false;
        if (!ok)
        {
            if (error is not { Code: CommandErrorCode.Cancelled })
            {
                _Problem = error?.Message ?? _T.PathMissing(folder);
            }

            return;
        }

        _ApplyFolder(folder, entries, filteredOut, startNote: null);
    }

    /// <summary>Enters the Windows drives view, refreshing permitted drives via <c>files.drives</c>.</summary>
    private async Task _EnterDrivesViewAsync()
    {
        if (!_ShowDrives)
        {
            return;
        }

        (long generation, CancellationToken token) = _BeginLoad();
        (bool ok, IReadOnlyList<DriveEntry> drives, CommandError? error) =
            await _TryLoadDrivesAsync(token).ConfigureAwait(true);
        if (!_IsCurrent(generation))
        {
            return;
        }

        _Loading = false;
        if (!ok)
        {
            if (error is not { Code: CommandErrorCode.Cancelled })
            {
                _Problem = error?.Message ?? _T.DrivesLoadFailed;
            }

            return;
        }

        _Drives = drives;
        _DrivesLoadFailed = false;
        _InDrivesView = true;
        _Typed = string.Empty;
        _Selected.Clear();
        _StartNote = null;
        _Problem = null;
        _Refusal = null;
    }

    /// <summary>Applies a successfully listed folder to the view state.</summary>
    private void _ApplyFolder(string folder, List<FileEntry> entries, long filteredOut, string? startNote)
    {
        _InDrivesView = false;
        _Folder = folder;
        _Typed = folder;
        _Entries = entries;
        _Rows = [.. entries.Select(static entry => new DisplayRow(
            entry,
            entry.Folder ? "—" : DisplayFormat.FileSize(entry.Size),
            _FormatModified(entry.Modified)))];
        _FilteredOut = filteredOut;
        _Selected.Clear();
        _StartNote = startNote;
        _Problem = null;
        _Refusal = null;
    }

    /// <summary>Runs <c>files.drives</c> and filters out network drives when caller set
    /// <see cref="NetworkPermission.Deny"/>.</summary>
    private async Task<(bool Ok, IReadOnlyList<DriveEntry> Drives, CommandError? Error)> _TryLoadDrivesAsync(
        CancellationToken cancellationToken)
    {
        JsonCommandAnswer answer = await _Commands.RunAsync("files.drives", "{}",
            toastOnRefusal: false, cancellationToken: cancellationToken).ConfigureAwait(true);
        if (!answer.Ok || answer.ResultJson is null)
        {
            return (false, [], answer.Error);
        }

        // Non-null: a successful files.drives answer always serializes a FilesDrivesResult object.
        FilesDrivesResult parsed = JsonSerializer.Deserialize<FilesDrivesResult>(
            answer.ResultJson, BaseJson.Options)!;
        IReadOnlyList<DriveEntry> drives = FilterDrives(parsed.Drives, Parameters.Network);
        return (true, drives, null);
    }

    /// <summary>Filters enumerated drives for a caller's <see cref="NetworkPermission"/>.</summary>
    /// <param name="drives">Permitted drives from <c>files.drives</c>.</param>
    /// <param name="network">Caller network permission.</param>
    /// <returns>The drives visible to this browser instance.</returns>
    internal static IReadOnlyList<DriveEntry> FilterDrives(IReadOnlyList<DriveEntry> drives, NetworkPermission network)
    {
        ArgumentNullException.ThrowIfNull(drives);
        if (network == NetworkPermission.Deny)
        {
            return [.. drives.Where(static drive => !string.Equals(drive.Kind, "network", StringComparison.Ordinal))];
        }

        return drives;
    }

    /// <summary>Runs <c>files.list</c> for every page of <paramref name="folder"/> after enforcing a caller's
    /// <see cref="NetworkPermission.Deny"/> off the UI thread under <c>ui.fileListTimeout</c>.</summary>
    /// <param name="folder">The folder path.</param>
    /// <param name="filter">The active filter text (empty for all files).</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>Whether the listing succeeded, its entries, filtered-out count, and error on failure.</returns>
    private async Task<(bool Ok, List<FileEntry> Entries, long FilteredOut, CommandError? Error)> _TryListAsync(
        string folder, string filter, CancellationToken cancellationToken)
    {
        if (Parameters.Network == NetworkPermission.Deny)
        {
            CommandError? denied = await _Composition.Files.CheckNetworkAsync(
                folder, NetworkPermission.Deny, cancellationToken).ConfigureAwait(true);
            if (denied is not null)
            {
                return (false, [], 0, denied);
            }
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
                toastOnRefusal: false, cancellationToken: cancellationToken).ConfigureAwait(true);
            if (!answer.Ok || answer.ResultJson is null)
            {
                return (false, [], 0, answer.Error);
            }

            // Non-null: a successful files.list answer always serializes a FilesListResult object.
            FilesListResult page = JsonSerializer.Deserialize<FilesListResult>(
                answer.ResultJson, BaseJson.Options)!;
            entries.AddRange(page.Entries);
            filteredOut = page.FilteredOut;
            cursor = page.Cursor;
        }
        while (cursor is not null);

        return (true, entries, filteredOut, null);
    }

    /// <summary>Steps up to the parent folder, or to the Windows drives view from a drive root or UNC share
    /// root.</summary>
    /// <returns>A task.</returns>
    private async Task _UpAsync()
    {
        if (!_CanUp)
        {
            return;
        }

        if (Path.GetDirectoryName(_Folder) is { Length: > 0 } parent)
        {
            await _ListAsync(parent).ConfigureAwait(true);
            return;
        }

        if (_ShowDrives)
        {
            await _EnterDrivesViewAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Handles a selection in the header drive switcher.</summary>
    private async Task _OnDriveSelectedAsync(ChangeEventArgs args)
    {
        if (_DrivesSwitcherDisabled)
        {
            return;
        }

        string selected = args.Value?.ToString() ?? string.Empty;
        if (selected.Length == 0)
        {
            await _EnterDrivesViewAsync().ConfigureAwait(true);
            return;
        }

        await _ListAsync(selected).ConfigureAwait(true);
    }

    /// <summary>Opens a drive row from the drives view.</summary>
    private Task _OpenDriveAsync(DriveEntry drive) => _ListAsync(drive.Path);

    /// <summary>Opens a drive row on Enter or Space.</summary>
    private async Task _OnDriveKeyAsync(KeyboardEventArgs args, DriveEntry drive)
    {
        if (args.Key is "Enter" or " ")
        {
            await _OpenDriveAsync(drive).ConfigureAwait(true);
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
            _AbortInFlight();
            _Problem = _T.PathMissing(path);
            return;
        }

        (long generation, CancellationToken token) = _BeginLoad();

        // First try listing the typed path as a folder (_TryListAsync enforces NetworkPermission.Deny off-thread).
        (bool folderOk, List<FileEntry> folderEntries, long folderFiltered, CommandError? folderError) =
            await _TryListAsync(path, _Filter, token).ConfigureAwait(true);
        if (!_IsCurrent(generation))
        {
            return;
        }

        if (folderOk)
        {
            _Loading = false;
            _ApplyFolder(path, folderEntries, folderFiltered, startNote: null);
            return;
        }

        if (folderError is { Code: CommandErrorCode.Cancelled })
        {
            return;
        }

        if (folderError is { Code: CommandErrorCode.NotAllowed or CommandErrorCode.LimitExceeded })
        {
            _Loading = false;
            _Problem = folderError.Value.Message;
            return;
        }

        // Otherwise inspect its parent folder via files.list to see if it names an existing file.
        string? parent = Path.GetDirectoryName(path);
        string fileName = Path.GetFileName(path);
        if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(fileName))
        {
            _Loading = false;
            _Problem = folderError?.Message ?? _T.PathMissing(path);
            return;
        }

        (bool parentOk, List<FileEntry> parentEntries, long parentFiltered, CommandError? parentError) =
            await _TryListAsync(parent, _Filter, token).ConfigureAwait(true);
        if (!_IsCurrent(generation))
        {
            return;
        }

        if (!parentOk)
        {
            _Loading = false;
            if (parentError is not { Code: CommandErrorCode.Cancelled })
            {
                _Problem = parentError?.Message ?? _T.PathMissing(path);
            }

            return;
        }

        StringComparison comparison = OperatingSystem.IsLinux()
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        FileEntry? found = _FindExactFile(parentEntries, fileName);
        bool ambiguous = false;
        if (found is null && parentFiltered > 0 && _Filter.Length > 0)
        {
            (bool allOk, List<FileEntry> allEntries, _, _) =
                await _TryListAsync(parent, string.Empty, token).ConfigureAwait(true);
            if (!_IsCurrent(generation))
            {
                return;
            }

            if (allOk)
            {
                found = MatchTypedFile(allEntries, fileName, comparison, out ambiguous);
                if (found is not null && _FindExactFile(parentEntries, found.Name) is null)
                {
                    _Filter = string.Empty;
                    parentEntries = allEntries;
                    parentFiltered = 0;
                }
            }
            else
            {
                found = MatchTypedFile(parentEntries, fileName, comparison, out ambiguous);
            }
        }
        else if (found is null)
        {
            found = MatchTypedFile(parentEntries, fileName, comparison, out ambiguous);
        }

        _Loading = false;
        if (ambiguous)
        {
            _Problem = Invariant($"More than one file matches '{fileName}'; type the exact name.");
            return;
        }

        if (found is not null)
        {
            _ApplyFolder(parent, parentEntries, parentFiltered, startNote: null);
            _Typed = path;
            if (!_IsDisabledEntry(found))
            {
                _ = _Selected.Add(found.Name);
            }

            if (Parameters.Mode == FileBrowserMode.Save)
            {
                _Name = found.Name;
            }

            return;
        }

        _Problem = _T.PathMissing(path);
    }

    /// <summary>Finds an exact ordinal file match in <paramref name="entries"/>.</summary>
    /// <param name="entries">The folder entries.</param>
    /// <param name="fileName">The typed file name.</param>
    /// <returns>The exact matching file, or null.</returns>
    private static FileEntry? _FindExactFile(IReadOnlyList<FileEntry> entries, string fileName) =>
        entries.FirstOrDefault(entry => !entry.Folder && string.Equals(entry.Name, fileName, StringComparison.Ordinal));

    /// <summary>Matches a typed file name against <paramref name="entries"/>: an exact ordinal match always wins; a
    /// case-folded match is accepted only when unambiguous.</summary>
    /// <param name="entries">The folder entries.</param>
    /// <param name="fileName">The typed file name.</param>
    /// <param name="comparison">The platform fallback comparison.</param>
    /// <param name="ambiguous"><see langword="true"/> when multiple case-folded matches exist with no exact
    /// match.</param>
    /// <returns>The matched file entry, or null when missing or ambiguous.</returns>
    internal static FileEntry? MatchTypedFile(IReadOnlyList<FileEntry> entries, string fileName,
        StringComparison comparison, out bool ambiguous)
    {
        FileEntry? exact = _FindExactFile(entries, fileName);
        if (exact is not null)
        {
            ambiguous = false;
            return exact;
        }

        if (comparison == StringComparison.Ordinal)
        {
            ambiguous = false;
            return null;
        }

        FileEntry[] folded = [.. entries.Where(entry => !entry.Folder
            && string.Equals(entry.Name, fileName, comparison)).Take(2)];
        ambiguous = folded.Length > 1;
        return folded.Length == 1
            ? folded[0]
            : null;
    }

    /// <summary>A new filter lists the folder again.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private async Task _OnFilterAsync(ChangeEventArgs args)
    {
        if (_InDrivesView)
        {
            return;
        }

        _Filter = args.Value?.ToString() ?? string.Empty;
        await _ListAsync(_Folder).ConfigureAwait(true);
    }

    /// <summary>Toggles selection of a selectable entry (from checkbox, Ctrl-click, or Space in MultiSelect).</summary>
    private void _ToggleSelection(FileEntry entry)
    {
        if (_IsDisabledEntry(entry) || !_IsSelectable(entry))
        {
            return;
        }

        if (!_Selected.Remove(entry.Name))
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

    /// <summary>Selects a single entry (clearing prior selections).</summary>
    private void _SelectSingle(FileEntry entry)
    {
        if (_IsDisabledEntry(entry))
        {
            return;
        }

        _Selected.Clear();
        if (_IsSelectable(entry))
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

    /// <summary>Handles clicking/tapping an entry row: coarse-pointer folder taps open the folder; fine-pointer clicks
    /// select (Ctrl/Meta toggles in MultiSelect); disabled entries ignore clicks.</summary>
    private async Task _OnRowClickAsync(MouseEventArgs args, FileEntry entry)
    {
        if (_SuppressSyntheticClick && args.Detail == 0)
        {
            _SuppressSyntheticClick = false;
            return;
        }

        _SuppressSyntheticClick = false;
        if (_IsDisabledEntry(entry))
        {
            return;
        }

        if (_CoarsePointer)
        {
            if (entry.Folder)
            {
                await _ListAsync(Path.Combine(_Folder, entry.Name)).ConfigureAwait(true);
                return;
            }

            if (Parameters.MultiSelect)
            {
                _ToggleSelection(entry);
            }
            else
            {
                _SelectSingle(entry);
            }

            return;
        }

        if ((args.CtrlKey || args.MetaKey) && Parameters.MultiSelect && _IsSelectable(entry))
        {
            _ToggleSelection(entry);
            return;
        }

        _SelectSingle(entry);
    }

    /// <summary>Double click: a folder is entered; a file is chosen in Open/Save mode; disabled entries ignore
    /// double-click.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private async Task _OnOpenEntryAsync(FileEntry entry)
    {
        if (_IsDisabledEntry(entry))
        {
            return;
        }

        if (entry.Folder)
        {
            await _ListAsync(Path.Combine(_Folder, entry.Name)).ConfigureAwait(true);
            return;
        }

        _Selected.Clear();
        _ = _Selected.Add(entry.Name);
        if (Parameters.Mode == FileBrowserMode.Save)
        {
            _Name = entry.Name;
        }

        await _ChooseAsync().ConfigureAwait(true);
    }

    /// <summary>Enter opens a folder or chooses a file; Space/Ctrl+Space toggles in MultiSelect (or selects in
    /// single-select); disabled entries ignore both.</summary>
    /// <param name="args">The key.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private async Task _OnKeyAsync(KeyboardEventArgs args, FileEntry entry)
    {
        if (_IsDisabledEntry(entry))
        {
            return;
        }

        if (args.Key == "Enter")
        {
            _SuppressSyntheticClick = true;
            await _OnOpenEntryAsync(entry).ConfigureAwait(true);
        }
        else if (args.Key == " ")
        {
            _SuppressSyntheticClick = true;
            if (Parameters.MultiSelect && _IsSelectable(entry))
            {
                _ToggleSelection(entry);
            }
            else
            {
                _SelectSingle(entry);
            }
        }
    }

    /// <summary>Cancels any in-flight load and closes the popup.</summary>
    private Task _CancelAsync()
    {
        _CancelInFlight();
        _Loading = false;
        return CancelAsync();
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
            FileBrowserMode.Folder => _SelectedFolderPaths(),
            _ => [.. _Entries.Where(entry => !entry.Folder && _Selected.Contains(entry.Name))
                .Select(entry => Path.Combine(_Folder, entry.Name))],
        };
        _Refusal = await AnswerAsync(BasePopups.ChooseButton, new FileBrowserResult(paths)).ConfigureAwait(true);
    }

    /// <summary>Returns the selected subfolder paths in display order, or the current folder when none is
    /// selected.</summary>
    private List<string> _SelectedFolderPaths()
    {
        if (_Selected.Count == 0)
        {
            return [_Folder];
        }

        List<string> chosen = [.. _Entries
            .Where(entry => entry.Folder && _Selected.Contains(entry.Name))
            .Select(entry => Path.Combine(_Folder, entry.Name))];
        if (chosen.Count == 0)
        {
            return [_Folder];
        }

        return chosen;
    }

    /// <summary>Formats one option in the header drive switcher.</summary>
    private static string _DriveOptionText(DriveEntry drive)
    {
        if (drive.Label is { Length: > 0 } label)
        {
            return Invariant($"{drive.Path} ({label})");
        }

        return drive.Path;
    }

    /// <summary>Returns the localized drive kind text for the active window language.</summary>
    private string _DriveKindLabel(string wireKind) => DriveKindLabel(wireKind, _T);

    /// <summary>Formats a nullable UTC modified timestamp in local <c>yyyy-MM-dd HH:mm:ss</c> form.</summary>
    private static string _FormatModified(DateTimeOffset? modified)
    {
        if (modified is { } utc)
        {
            return DisplayFormat.Time(utc, TimeZoneInfo.Local);
        }

        return "—";
    }
}
