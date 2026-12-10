// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>One editor for one setting row, shared by the option forms and the Settings page: a switch, a choice (every
/// row with
/// <see cref="SettingRow.Choices"/>, each choice shown by its name in the window language,
/// <see cref="SettingChoiceLabels"/>), a
/// text field (committed on change, never per keystroke), or an ordered list editor; the label is visible, the
/// description is visible text
/// (one line with a tooltip in a compact row), and the problem sentence sits next to the field. The move tools of a
/// list say why they are
/// disabled at the ends; a path or path-list row gets picker buttons (<see cref="PickersOf"/>) matching its declared
/// <see cref="SettingRow.PathKind"/> and passes its <see cref="SettingRow.PathFilters"/>, start folder, and suggested
/// file name to the file browser. The
/// UI scale choice carries the window's scale note (<see cref="BaseTexts.ScaleShownNote"/>), which the shell script
/// shows while the
/// window is too narrow for the chosen scale.</summary>
/// <remarks>The editor holds a refused text only locally; the owner decides what a committed text does (a pending
/// value, a form
/// field) and passes the problem back.</remarks>
public partial class SettingEditor
{
    /// <summary>The next id of this process.</summary>
    private static long _NextId;

    /// <summary>The key of the UI scale, whose choice carries the scale note of the window.</summary>
    /// <remarks>
    /// Sync: <c>ScaleRule.Key</c> in NetworkInspector.BaseApp.Core/UserSettings/ScaleRule.cs (internal there; the web
    /// package sees no internal of the core).</remarks>
    private const string _ScaleKey = "ui.scale";

    /// <summary>The id stem of this editor.</summary>
    private readonly long _Id = Interlocked.Increment(ref _NextId);

    /// <summary>The row.</summary>
    [Parameter, EditorRequired]
    public SettingRow Row { get; set; } = null!;

    /// <summary>Runs with the text form of a new value.</summary>
    [Parameter]
    public EventCallback<string> Commit { get; set; }

    /// <summary>The owner's problem sentence for this field, or null.</summary>
    [Parameter]
    public string? Problem { get; set; }

    /// <summary>Restores the default; the button shows only with a delegate.</summary>
    [Parameter]
    public EventCallback RestoreDefault { get; set; }

    /// <summary>Whether the editor is one compact row (the Settings page): the description is cut to one line and its
    /// tooltip holds
    /// <see cref="DescriptionTip"/>; the owner's grid places the label, the description, and the control
    /// (<c>ni-field-compact</c>).
    /// Otherwise the description shows in full.</summary>
    [Parameter]
    public bool Compact { get; set; }

    /// <summary>The tooltip of the description in a compact editor, for example the full description with the default
    /// and the range;
    /// null shows the description alone. Ignored when not <see cref="Compact"/>.</summary>
    [Parameter]
    public string? DescriptionTip { get; set; }

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>Opens the file browser for path lists.</summary>
    [Inject]
    private PopupLauncher _Launcher { get; set; } = null!;

    /// <summary>Fills the scale note after it rendered.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The composition (the registered languages, the names of a language choice).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>What kind of editor the row needs.</summary>
    private EditorKind _Kind;

    /// <summary>The shown text (the pending text, else the value).</summary>
    private string _Text = string.Empty;

    /// <summary>The list entries of a list editor.</summary>
    private List<string> _Items = [];

    /// <summary>The last committed text, or null.</summary>
    private string? _Committed;

    /// <summary>The typed new entry of a list editor.</summary>
    private string _NewItem = string.Empty;

    /// <summary>A problem the editor found itself (a duplicate, relative, or network path), or null.</summary>
    private string? _LocalProblem;

    /// <summary>Network-path notes for stored values while <c>access.networkPaths</c> is off.</summary>
    private List<string> _NetworkNotes = [];

    /// <summary>Transient note shown after a multi-pick skipped duplicate paths; cleared on next edit or
    /// browse.</summary>
    private string? _PickNote;

    /// <summary>Last backing setting value observed in <see cref="OnParametersSet"/>.</summary>
    private string? _ObservedBackingValue;

    /// <summary>The scale note template the script filled last, or null before the first fill
    /// (<see cref="ShouldFillScaleNote"/>).</summary>
    private string? _FilledTemplate;

    /// <summary>The kinds of editors.</summary>
    private enum EditorKind : byte
    {
        /// <summary>A text field.</summary>
        Text,

        /// <summary>An on/off switch.</summary>
        Switch,

        /// <summary>A choice of named values: a closed set (<see cref="SettingRow.Choices"/>).</summary>
        Choice,

        /// <summary>An ordered list.</summary>
        List,
    }

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The registered languages now, for the names of a language choice.</summary>
    private IReadOnlyList<TextLanguage> _Languages => _Composition.Texts.Languages;

    /// <summary>The id of the input.</summary>
    private string _InputId => Invariant($"ni-setting-{_Id}");

    /// <summary>The id of the description.</summary>
    private string _DescriptionId => Invariant($"ni-setting-{_Id}-description");

    /// <summary>The id of the problem.</summary>
    private string _ProblemId => Invariant($"ni-setting-{_Id}-problem");

    /// <summary>The problem shown: the editor's own, else the owner's.</summary>
    private string? _Problem => _LocalProblem is { } local
        ? local
        : Problem;

    /// <summary>aria-describedby: the description and the problem when shown.</summary>
    private string? _DescribedBy
    {
        get
        {
            string ids = string.Join(' ', new[] { Row.Description.Length == 0
                ? null
                : _DescriptionId, _Problem is null
                ? null
                : _ProblemId }
                .Where(static id => id is not null));
            return ids.Length == 0
                ? null
                : ids;
        }
    }

    /// <summary>Whether the switch is on.</summary>
    private bool _On => string.Equals(_Text, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the list holds paths.</summary>
    private bool _IsPathList => string.Equals(Row.Type, "PathArray", StringComparison.Ordinal);

    /// <summary>Reads the row.</summary>
    /// <exception cref="ArgumentNullException">No row.</exception>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Row);
        string backingValue = Row.PendingText ?? Row.ValueText;
        if (_ObservedBackingValue is not null
            && !string.Equals(_ObservedBackingValue, backingValue, StringComparison.Ordinal))
        {
            _PickNote = null;
        }

        _ObservedBackingValue = backingValue;

        // A refused text stays in this editor (the owner keeps the old value); any other render shows the row's value.
        _Text = Problem is not null && _Committed is not null
            ? _Committed
            : backingValue;
        _Kind = _KindOf(Row);
        if (_Kind == EditorKind.List)
        {
            _Items = _ReadItems(_Text);
        }

        _RefreshNetworkNotes();
    }

    /// <summary>Updates <see cref="_NetworkNotes"/> for stored network paths while <c>access.networkPaths</c> is
    /// off.</summary>
    private void _RefreshNetworkNotes()
    {
        List<string> notes = [];
        if (string.Equals(Row.Type, "Path", StringComparison.Ordinal))
        {
            string stored = Row.PendingText ?? Row.ValueText;
            if (!string.IsNullOrWhiteSpace(stored)
                && !_Composition.Files.TryCheckNetwork(stored, NetworkPermission.FollowSwitch, out string? note))
            {
                notes.Add(note);
            }
        }
        else if (_IsPathList)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (string item in _Items)
            {
                if (!string.IsNullOrWhiteSpace(item)
                    && !_Composition.Files.TryCheckNetwork(item, NetworkPermission.FollowSwitch, out string? note)
                    && seen.Add(note))
                {
                    notes.Add(note);
                }
            }
        }

        _NetworkNotes = notes;
    }

    /// <summary>The editor a row needs: a switch for a boolean, a choice for every row that lists its choices (an
    /// enumeration, the
    /// language), an ordered list editor for an array type, and a text field for every other row.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The kind.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="row"/> is null.</exception>
    private static EditorKind _KindOf(SettingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Type switch
        {
            "Bool" => EditorKind.Switch,
            _ when row.Choices is not null => EditorKind.Choice,
            _ when row.Type.EndsWith("Array", StringComparison.Ordinal) => EditorKind.List,
            _ => EditorKind.Text,
        };
    }

    /// <summary>Whether a row of <paramref name="key"/> carries the scale note under its choice: only the UI scale
    /// does.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>True for <c>ui.scale</c> (ordinal).</returns>
    internal static bool IsScaleRow(string? key) => string.Equals(key, _ScaleKey, StringComparison.Ordinal);

    /// <summary>Fills the scale note once it is in the document and again when its template changed (another language):
    /// the script
    /// fills it on resize and appearance changes, but a note that renders later (the Settings page opened in a narrow
    /// window) or a
    /// template that arrives after the appearance change needs a fill of its own.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    /// <remarks>Side effect: one script call per new template of the <c>ui.scale</c> row; none for other rows or for
    /// renders with the
    /// same template (Blazor leaves the filled text and <c>hidden</c> alone, because neither changed in the
    /// markup).</remarks>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!ShouldFillScaleNote(_Kind == EditorKind.Choice, Row.Key, _T.ScaleShownNote, _FilledTemplate))
        {
            return;
        }

        _FilledTemplate = _T.ScaleShownNote;
        await _Script.FillScaleNotesAsync().ConfigureAwait(true);
    }

    /// <summary>Whether a render of a row needs a fill of its scale note: a choice of <c>ui.scale</c> whose note
    /// template differs from
    /// the template filled last (none at the first render).</summary>
    /// <param name="isChoice">Whether the row renders as a choice (only a choice carries the note).</param>
    /// <param name="key">The setting key.</param>
    /// <param name="template">The note template now (<see cref="BaseTexts.ScaleShownNote"/> of the window
    /// language).</param>
    /// <param name="filledTemplate">The template filled last, or null before the first fill.</param>
    /// <returns>True when the script must fill the note.</returns>
    internal static bool ShouldFillScaleNote(bool isChoice, string? key, string template, string? filledTemplate) =>
        isChoice && IsScaleRow(key) && !string.Equals(template, filledTemplate, StringComparison.Ordinal);

    /// <summary>The entries of a JSON array text.</summary>
    /// <param name="text">The text, for example <c>["a","b"]</c>.</param>
    /// <returns>The entries as text.</returns>
    private static List<string> _ReadItems(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text.Length == 0 ? "[]" : text);
            return [.. document.RootElement.EnumerateArray().Select(static item => item.ValueKind == JsonValueKind
                .String
                ? item.GetString() ?? string.Empty
                : item.GetRawText())];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Commits a text field, refusing newly typed network paths while <c>access.networkPaths</c> is
    /// off.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private Task _OnTextAsync(ChangeEventArgs args)
    {
        string value = args.Value?.ToString() ?? string.Empty;
        if (string.Equals(Row.Type, "Path", StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(value)
            && !string.Equals(value, Row.ValueText, StringComparison.Ordinal)
            && !string.Equals(value, Row.PendingText, StringComparison.Ordinal)
            && !_Composition.Files.TryCheckNetwork(value, NetworkPermission.FollowSwitch, out string? refusal))
        {
            _LocalProblem = refusal;
            _Text = value;
            return Task.CompletedTask;
        }

        return _CommitAsync(value);
    }

    /// <summary>Commits a choice.</summary>
    /// <param name="args">The change.</param>
    /// <returns>A task.</returns>
    private Task _OnChoiceAsync(ChangeEventArgs args) => _CommitAsync(args.Value?.ToString() ?? string.Empty);

    /// <summary>Toggles a switch.</summary>
    /// <returns>A task.</returns>
    private Task _ToggleAsync() => _CommitAsync(_On ? "false" : "true");

    /// <summary>Toggles a limit's off state.</summary>
    /// <returns>A task.</returns>
    private Task _ToggleOffAsync() => _CommitAsync(_Text == "off" ? Row.DefaultText : "off");

    /// <summary>Enter in the add field adds the typed entry.</summary>
    /// <param name="args">The key.</param>
    /// <returns>A task.</returns>
    private Task _OnAddKeyAsync(KeyboardEventArgs args) => string.Equals(args.Key, "Enter", StringComparison.Ordinal)
        ? _AddTypedAsync()
        : Task.CompletedTask;

    /// <summary>Whether the list editor's Add button has a non-whitespace value to add.</summary>
    private bool _CanAdd => !string.IsNullOrWhiteSpace(_NewItem);

    /// <summary>Adds the typed entry.</summary>
    /// <returns>A task.</returns>
    private Task _AddTypedAsync()
    {
        if (!_CanAdd)
        {
            return Task.CompletedTask;
        }

        _PickNote = null;
        string entry = _NewItem.Trim();
        _NewItem = string.Empty;
        return _AddAsync(entry);
    }

    /// <summary>Adds an entry: no duplicate, and a fully qualified path in a path list.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>A task.</returns>
    private Task _AddAsync(string entry)
    {
        if (entry.Length == 0)
        {
            return Task.CompletedTask;
        }

        if (_IsPathList)
        {
            string key = NormalizePathKey(entry);
            StringComparison comparison = OperatingSystem.IsLinux()
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            if (_Items.Any(existing => string.Equals(NormalizePathKey(existing), key, comparison)))
            {
                _LocalProblem = _T.DuplicateEntry(entry);
                return Task.CompletedTask;
            }
        }
        else if (_Items.Contains(entry, StringComparer.Ordinal))
        {
            _LocalProblem = _T.DuplicateEntry(entry);
            return Task.CompletedTask;
        }

        if (_IsPathList && !Path.IsPathFullyQualified(entry))
        {
            _LocalProblem = _T.RelativePath(entry);
            return Task.CompletedTask;
        }

        if (_IsPathList && !_Composition.Files.TryCheckNetwork(entry, NetworkPermission.FollowSwitch,
            out string? refusal))
        {
            _LocalProblem = refusal;
            return Task.CompletedTask;
        }

        return _CommitListAsync([.. _Items, entry]);
    }

    /// <summary>The state of a move tool of a list entry: Move up of the first entry and Move down of the last are
    /// disabled with their
    /// reasons (<c>Already the first entry</c>, <c>Already the last entry</c>); every other move runs. One entry has
    /// both disabled.</summary>
    /// <param name="index">The entry, 0 to <paramref name="count"/> - 1.</param>
    /// <param name="count">The entries of the list, 1 or more.</param>
    /// <param name="step">-1 for Move up, 1 for Move down.</param>
    /// <param name="texts">The base texts of the window language.</param>
    /// <returns>The state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="texts"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the list, or
    /// <paramref name="step"/> is
    /// neither -1 nor 1.</exception>
    internal static ToolState MoveState(int index, int count, int step, BaseTexts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        if (step is not (-1 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(step), step, "A move is -1 (up) or 1 (down).");
        }

        // The ends: the move would leave the list, so the tool says why it does nothing instead of doing nothing
        // silently.
        if (step < 0 && index == 0)
        {
            return new(false, texts.AlreadyFirstEntry);
        }

        if (step > 0 && index == count - 1)
        {
            return new(false, texts.AlreadyLastEntry);
        }

        return new();
    }

    /// <summary>Moves an entry; a move past an end does nothing (its tool is disabled with the reason,
    /// <see cref="MoveState"/>).</summary>
    /// <param name="index">The entry.</param>
    /// <param name="step">-1 up, 1 down.</param>
    /// <returns>A task.</returns>
    private Task _MoveAsync(int index, int step)
    {
        int target = index + step;
        if (target < 0 || target >= _Items.Count)
        {
            return Task.CompletedTask;
        }

        List<string> items = [.. _Items];
        (items[index], items[target]) = (items[target], items[index]);
        return _CommitListAsync(items);
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="index">The entry.</param>
    /// <returns>A task.</returns>
    private Task _RemoveAsync(int index)
    {
        List<string> items = [.. _Items];
        items.RemoveAt(index);
        return _CommitListAsync(items);
    }

    /// <summary>The picker modes a row's declared <see cref="SettingRow.PathKind"/> offers.</summary>
    /// <param name="pathKind">The declared path kind, or <see langword="null"/> for non-path settings.</param>
    /// <returns>Zero, one, or two file-browser modes in display order.</returns>
    internal static IReadOnlyList<FileBrowserMode> PickersOf(SettingPathKind? pathKind) => pathKind switch
    {
        SettingPathKind.ExistingFile => [FileBrowserMode.Open],
        SettingPathKind.NewFile => [FileBrowserMode.Save],
        SettingPathKind.Folder => [FileBrowserMode.Folder],
        SettingPathKind.FileOrFolder => [FileBrowserMode.Folder, FileBrowserMode.Open],
        _ => [],
    };

    /// <summary>The start folder derived purely lexically from a current path value: the containing folder of a full
    /// path, or <see langword="null"/> for an empty, relative, or root-only path (the file browser then starts in the
    /// documents folder and enforces the network-paths rule). Makes no file-system call.</summary>
    /// <param name="value">The current path value, or <see langword="null"/>.</param>
    /// <returns>The start folder, or <see langword="null"/>.</returns>
    internal static string? StartFolderOf(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        if (!Path.IsPathFullyQualified(trimmed))
        {
            return null;
        }

        string? directory = Path.GetDirectoryName(trimmed);
        return string.IsNullOrEmpty(directory)
            ? null
            : directory;
    }

    /// <summary>The current path value fed to the file browser: the single path text, or the last entry of a path
    /// list.</summary>
    /// <param name="text">The single-value text.</param>
    /// <param name="items">The list entries.</param>
    /// <param name="isList">Whether the editor is a list editor.</param>
    /// <returns>The path text, or <see langword="null"/> when none is present.</returns>
    internal static string? PickerValue(string text, IReadOnlyList<string> items, bool isList)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(items);
        if (isList)
        {
            return items.Count > 0
                ? items[^1]
                : null;
        }

        return string.IsNullOrWhiteSpace(text)
            ? null
            : text;
    }

    /// <summary>The tooltip of a picker button for <paramref name="mode"/> and editor shape.</summary>
    /// <param name="mode">The browser mode.</param>
    /// <param name="isList">Whether the button belongs to a path list.</param>
    /// <param name="texts">The base texts of the window language.</param>
    /// <returns>The localized tooltip.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="texts"/> is null.</exception>
    internal static string PickerTip(FileBrowserMode mode, bool isList, BaseTexts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return (mode, isList) switch
        {
            (FileBrowserMode.Folder, true) => texts.AddFolderTip,
            (FileBrowserMode.Folder, false) => texts.ChooseFolderTip,
            (FileBrowserMode.Save, _) => texts.ChooseNewFileTip,
            (_, true) => texts.AddFileTip,
            (_, false) => texts.ChooseFileTip,
        };
    }

    /// <summary>The parameters of the file browser for <paramref name="row"/>: declared filters, lexical start folder,
    /// suggested file name for save mode, and setting key.</summary>
    /// <param name="row">The setting row.</param>
    /// <param name="mode">The browser mode.</param>
    /// <param name="current">The current value (or last list entry), or <see langword="null"/>.</param>
    /// <returns>The parameters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="row"/> is null.</exception>
    internal static FileBrowserParameters BrowseParameters(SettingRow row, FileBrowserMode mode, string? current)
    {
        ArgumentNullException.ThrowIfNull(row);
        IReadOnlyList<string>? filters = row.PathFilters is { Count: > 0 }
            ? row.PathFilters
            : null;
        string? startFolder = StartFolderOf(current);
        string? suggestedName = mode == FileBrowserMode.Save
            ? _SuggestedNameOf(current)
            : null;
        bool multiSelect = string.Equals(row.Type, "PathArray", StringComparison.Ordinal)
            && mode != FileBrowserMode.Save;
        return new FileBrowserParameters(mode, StartFolder: startFolder, Filters: filters,
            MultiSelect: multiSelect, SuggestedName: suggestedName, ForSetting: row.Key);
    }

    /// <summary>Normalizes a path lexically for duplicate comparison by trimming trailing separators outside a
    /// root.</summary>
    /// <param name="path">The path text.</param>
    /// <returns>The normalized key.</returns>
    internal static string NormalizePathKey(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string trimmed = path.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        if (Path.DirectorySeparatorChar != Path.AltDirectorySeparatorChar)
        {
            trimmed = trimmed.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        }

        string root = Path.GetPathRoot(trimmed) ?? string.Empty;
        if (trimmed.Length > root.Length)
        {
            return trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return trimmed;
    }

    /// <summary>Merges picked paths into a path list: validates every picked path first, adds new entries, skips
    /// lexical duplicates with a skipped count, and refuses when every picked path is already present.</summary>
    /// <param name="existing">Existing entries in the list.</param>
    /// <param name="picked">Picked paths from the file browser.</param>
    /// <param name="checkNetwork">Returns <see langword="null"/> when a path is allowed, or a refusal sentence.</param>
    /// <param name="texts">The active base texts.</param>
    /// <returns>The merged items, skipped count, or refusal sentence.</returns>
    internal static (IReadOnlyList<string>? Merged, int Skipped, string? Refusal) MergePickedPaths(
        IReadOnlyList<string> existing, IReadOnlyList<string> picked, Func<string, string?> checkNetwork,
        BaseTexts texts)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(picked);
        ArgumentNullException.ThrowIfNull(checkNetwork);
        ArgumentNullException.ThrowIfNull(texts);

        // Validate every picked path before modifying the list so a single violation leaves the list untouched.
        foreach (string raw in picked)
        {
            string entry = raw.Trim();
            if (entry.Length == 0)
            {
                continue;
            }

            if (!Path.IsPathFullyQualified(entry))
            {
                return (null, 0, texts.RelativePath(entry));
            }

            if (checkNetwork(entry) is { } networkRefusal)
            {
                return (null, 0, networkRefusal);
            }
        }

        StringComparer comparer = OperatingSystem.IsLinux()
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;
        HashSet<string> seen = new(comparer);
        foreach (string item in existing)
        {
            _ = seen.Add(NormalizePathKey(item));
        }

        List<string> added = [];
        int skipped = 0;
        string? firstSkipped = null;
        foreach (string raw in picked)
        {
            string entry = raw.Trim();
            if (entry.Length == 0)
            {
                continue;
            }

            if (seen.Add(NormalizePathKey(entry)))
            {
                added.Add(entry);
            }
            else
            {
                skipped++;
                firstSkipped ??= entry;
            }
        }

        if (added.Count == 0)
        {
            return (null, skipped, firstSkipped is not null ? texts.DuplicateEntry(firstSkipped) : null);
        }

        return ([.. existing, .. added], skipped, null);
    }

    /// <summary>The button label for a picker mode (<c>Folder…</c> or <c>File…</c>).</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The button text.</returns>
    private string _PickerLabel(FileBrowserMode mode) => mode == FileBrowserMode.Folder
        ? _T.FolderButton
        : _T.FileButton;

    /// <summary>Extracts the suggested file name for save mode, or <see langword="null"/> for an empty or folder-only
    /// value.</summary>
    /// <param name="current">The current value.</param>
    /// <returns>The file name, or <see langword="null"/>.</returns>
    private static string? _SuggestedNameOf(string? current)
    {
        if (string.IsNullOrWhiteSpace(current))
        {
            return null;
        }

        string trimmed = current.Trim();
        if (trimmed[^1] is '\\' or '/')
        {
            return null;
        }

        string name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name)
            ? null
            : name;
    }

    /// <summary>Opens the file browser and commits or adds the chosen path.</summary>
    /// <param name="mode">Folder, open, or save.</param>
    /// <returns>A task.</returns>
    private async Task _BrowseAsync(FileBrowserMode mode)
    {
        _PickNote = null;
        bool isList = _Kind == EditorKind.List;
        string? current = PickerValue(_Text, _Items, isList);
        PopupOutcome<FileBrowserResult> outcome = await _Launcher.OpenAsync(
            BasePopups.FileBrowser, BrowseParameters(Row, mode, current), CancellationToken.None)
            .ConfigureAwait(true);
        if (outcome is { Answered: true, Value.Paths: { Count: > 0 } paths })
        {
            if (isList)
            {
                (IReadOnlyList<string>? merged, int skipped, string? refusal) = MergePickedPaths(
                    _Items,
                    paths,
                    path => _Composition.Files.TryCheckNetwork(path, NetworkPermission.FollowSwitch, out string? err)
                        ? null
                        : err,
                    _T);
                if (refusal is not null)
                {
                    _LocalProblem = refusal;
                    return;
                }

                if (merged is not null)
                {
                    await _CommitListAsync(merged).ConfigureAwait(true);
                    _ObservedBackingValue = _Text;
                    if (skipped > 0)
                    {
                        _PickNote = _T.SkippedDuplicatePaths(skipped);
                    }
                }
            }
            else if (!_Composition.Files.TryCheckNetwork(paths[0], NetworkPermission.FollowSwitch, out string? refusal))
            {
                _LocalProblem = refusal;
            }
            else
            {
                await _CommitAsync(paths[0]).ConfigureAwait(true);
            }
        }
    }

    /// <summary>Commits a list as its JSON array text (strings for a string or path list, numbers and booleans as they
    /// are).</summary>
    /// <param name="items">The entries.</param>
    /// <returns>A task.</returns>
    private Task _CommitListAsync(IReadOnlyList<string> items)
    {
        bool strings = Row.Type is "StringArray" or "PathArray";
        JsonArray array = [];
        foreach (string item in items)
        {
            array.Add(strings
                ? JsonValue.Create(item)
                : JsonNode.Parse(item));
        }

        return _CommitAsync(array.ToJsonString());
    }

    /// <summary>Hands a text to the owner.</summary>
    /// <param name="text">The text form.</param>
    /// <returns>A task.</returns>
    private Task _CommitAsync(string text)
    {
        _LocalProblem = null;
        _PickNote = null;
        _Text = text;
        _Committed = text;
        return Commit.InvokeAsync(text);
    }
}
