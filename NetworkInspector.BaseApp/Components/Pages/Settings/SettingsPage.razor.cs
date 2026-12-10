// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages.Settings;

/// <summary>The base page Settings: one tab per scope (Profile first and shown by default, Application, and every live
/// instance
/// scope, shown as its instance badge) with a mark on every tab whose scope holds values waiting for Apply, a search
/// over name,
/// description, and key with a hint of the groups or hits below it (and a sentence when nothing matches), groups with
/// their setting
/// count and edited count (the Appearance group open until the person closes it, the others closed), one compact row
/// per setting
/// with the shared editor (the description cut to one line, its tooltip holding the full text, the default, and the
/// range) and, for a
/// setting that does not take effect at once, a mark that says when it does, the limits in one group split by owner,
/// limit facts, the
/// token row, the profile management on the Profile tab, a refusal line that says what Apply does, and an Apply bar
/// acting on the
/// shown tab, at the lower edge of the page (the page fills the page area and only its middle part scrolls). A link
/// (<see cref="SettingsPageParameters"/> from another page, the address, or <c>ui.navigate</c>) opens its tab, only its
/// group with
/// the group's first shown row in view, and its search; an unknown tab shows the first tab (Profile) and an unknown
/// group closes
/// every group, each with a sentence that names the text (cut to <see cref="SettingsPageModel.AddressDisplayCut"/>
/// characters).</summary>
/// <remarks>Every change is a command with origin Ui (<c>settings.set</c>, <c>settings.apply</c>,
/// <c>settings.discard</c>,
/// <c>settings.restoreDefault</c>), so agents see the same pending values. A refused text stays in this window's editor
/// only.
/// Refresh: one <see cref="RefreshCoalescer"/> follows the settings service (rows and tab marks), the profiles, the
/// plugin host, and
/// the instance faces (the tabs' tooltips), at most ten per second, subscribed after the first interactive render.
/// Group open state
/// and search are per window.</remarks>
public partial class SettingsPage : IDisposable
{
    /// <summary>The key of the token setting; the token row follows its row.</summary>
    internal const string RequireTokenKey = "access.requireToken";

    /// <summary>The page parameters.</summary>
    [Parameter]
    public SettingsPageParameters? Parameters { get; set; }

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The web registrations (token state).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The window's session (whether it entered with a session cookie).</summary>
    [Inject]
    private WindowSession _Window { get; set; } = null!;

    /// <summary>Moves this window to a start link.</summary>
    [Inject]
    private NavigationManager _Navigation { get; set; } = null!;

    /// <summary>The window's script calls (tabs, the scroll to a link's group).</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The window's view state (visibility for the coalescer).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's notices of what an Apply left waiting (they outlive the page).</summary>
    [Inject]
    private SettingsNotices _Notices { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The refused texts of this window by key (never shared).</summary>
    private readonly Dictionary<string, string> _Problems = new(StringComparer.Ordinal);

    /// <summary>The groups the person opened (or closed after a search opened them), by key.</summary>
    private readonly Dictionary<string, bool> _Open = new(StringComparer.Ordinal);

    /// <summary>The values waiting for Apply per scope, for the tab marks; only scopes with at least one. Read from the
    /// shared model at
    /// each <see cref="_Read"/>, so every window marks the same tabs.</summary>
    private readonly Dictionary<SettingScopeId, int> _TabEdits = [];

    /// <summary>The ranges of the shown tab's settings by key, for the description tooltips; a setting without a range
    /// has no entry.</summary>
    private readonly Dictionary<string, SettingRange> _Ranges = new(StringComparer.Ordinal);

    /// <summary>The tab list element.</summary>
    private ElementReference _TabList;

    /// <summary>The scopes now.</summary>
    private IReadOnlyList<SettingScopeId> _Scopes = [];

    /// <summary>The shown scope; Profile, the first tab, until a link or the person picks another.</summary>
    private SettingScopeId _Shown = SettingScopeId.Profile;

    /// <summary>The rows of the shown scope.</summary>
    private IReadOnlyList<SettingRow> _Rows = [];

    /// <summary>The groups shown.</summary>
    private IReadOnlyList<SettingsGroupView> _Groups = [];

    /// <summary>The search text.</summary>
    private string _Search = string.Empty;

    /// <summary>The refusal of the last Apply or Discard, or null.</summary>
    private string? _BarProblem;

    /// <summary>Follows the sources.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>Whether the tabs' keys were started.</summary>
    private bool _TabsStarted;

    /// <summary>The parameters applied last (tab, group, and search from a link, the address, or
    /// <c>ui.navigate</c>).</summary>
    private SettingsPageParameters? _Applied;

    /// <summary>The tab text of the last link that no scope has, or null; the link sentence names it until the person
    /// picks a tab.</summary>
    private string? _UnknownTab;

    /// <summary>The group text of the last link that the shown tab does not have, or null; named like
    /// <see cref="_UnknownTab"/>.</summary>
    private string? _UnknownGroup;

    /// <summary>Whether the next interactive render scrolls the first shown row of the link's group into
    /// view.</summary>
    private bool _ScrollToGroup;

    /// <summary>The tab panel, the scroll area the link's row is brought into.</summary>
    private ElementReference _Panel;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The edited rows of the shown tab.</summary>
    private int _Edited => SettingsPageModel.Edited(_Rows);

    /// <summary>Whether a search other than white space is typed (the hint names hits, groups open, no hit says
    /// so).</summary>
    private bool _Searching => _Search.Trim().Length > 0;

    /// <summary>Whether the access token check is on now.</summary>
    private bool _TokenOn => _Web.Token is { IsOn: true };

    /// <inheritdoc/>
    public void Dispose()
    {
        _Composition.Settings.Changed -= _OnSource;
        _Composition.Profiles.ProfilesChanged -= _OnSource;
        _Composition.Profiles.ProfileChanged -= _OnProfile;
        _Composition.Plugins.Changed -= _OnSource;
        _Composition.Targets.Changed -= _OnInstance;
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // Only new parameters move the tab, the open groups, and the search: a parent render passes the same ones
        // again, and the
        // person's choice of tab, groups, and search since then must stay.
        if (Equals(Parameters, _Applied))
        {
            _Read();
            return;
        }

        _Applied = Parameters;
        _UnknownTab = null;
        _UnknownGroup = null;
        _ScrollToGroup = false;

        // The tab: a scope that has a tab now, else the first tab (Profile) and a sentence naming the text (the address
        // may carry any
        // text; an agent's ui.navigate refuses it before it gets here).
        if (Parameters?.Tab is { } tab)
        {
            if (SettingsPageModel.TryFindScope(tab, _Composition.Settings.Scopes(), out SettingScopeId scope))
            {
                _Shown = scope;
            }
            else
            {
                _Shown = SettingScopeId.Profile;
                _UnknownTab = tab;
            }
        }

        if (Parameters?.Search is { } search)
        {
            _Search = search;
        }

        _Read();
        if (Parameters?.Group is { } group)
        {
            _OpenOnly(group);
        }
    }

    /// <summary>Opens only the group a link names and closes every other group of the shown tab; a group the tab does
    /// not have
    /// closes every group and is named in the link sentence.</summary>
    /// <param name="group">The group key of the link (untrusted text; only compared, never rendered except through
    /// <see cref="SettingsPageModel.LinkSentence"/>).</param>
    /// <remarks>The keys come from every row of the tab, not only the rows the search shows, so a group the search
    /// hides now is still
    /// known and stays closed until the person clears the search. A known group scrolls its first shown row into view
    /// after the
    /// next interactive render (<see cref="OnAfterRenderAsync"/>).</remarks>
    private void _OpenOnly(string group)
    {
        IReadOnlyList<PluginRow> plugins = _Composition.Plugins.Rows();
        IReadOnlyList<string> keys = SettingsPageModel.GroupKeys(_Rows, owner => _PluginName(plugins, owner));
        bool known = keys.Contains(group, StringComparer.Ordinal);
        _Open.Clear();
        foreach (string key in keys)
        {
            _Open[key] = known && string.Equals(key, group, StringComparison.Ordinal);
        }

        _UnknownGroup = known
            ? null
            : group;
        _ScrollToGroup = known;
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Refresh is null)
        {
            _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefresh), 10, _Session,
                _Composition.Messages);
            _Composition.Settings.Changed += _OnSource;
            _Composition.Profiles.ProfilesChanged += _OnSource;
            _Composition.Profiles.ProfileChanged += _OnProfile;
            _Composition.Plugins.Changed += _OnSource;
            _Composition.Targets.Changed += _OnInstance;
            _Refresh.Signal();
        }

        if (!_TabsStarted)
        {
            _TabsStarted = true;
            await _Script.InitTabsAsync(_TabList).ConfigureAwait(true);
        }

        // A link opened only its group in the render that just finished: bring that group's first shown row into view
        // once. The
        // script finds the one open group by its expanded head, so no text of the link reaches a selector.
        if (_ScrollToGroup)
        {
            _ScrollToGroup = false;
            await _Script.ScrollToOpenGroupAsync(_Panel).ConfigureAwait(true);
        }
    }

    /// <summary>The text form of a scope (<c>application</c>, <c>profile</c>, <c>counter:1</c>).</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The text.</returns>
    private static string _ScopeText(SettingScopeId scope) => scope.ToString();

    /// <summary>The id of a tab.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The id.</returns>
    private static string _TabId(SettingScopeId scope) => "ni-settings-tab-" + scope.ToString().Replace(':', '-');

    /// <summary>Re-reads after a source changed: scopes, rows, groups.</summary>
    private void _OnRefresh()
    {
        _Read();
        StateHasChanged();
    }

    /// <summary>A source changed on any thread: one coalesced refresh.</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSource(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>The profile changed: this window's refused texts belong to the old profile.</summary>
    /// <param name="sender">The profiles.</param>
    /// <param name="args">The change.</param>
    private void _OnProfile(object? sender, ProfileChangedEventArgs args) => _ = InvokeAsync(() =>
    {
        if (_Shown == SettingScopeId.Profile)
        {
            _Problems.Clear();
        }

        _Refresh?.Signal();
    });

    /// <summary>Reads the scopes, the edit counts of every tab, and the rows and ranges of the shown tab; a shown
    /// instance tab that
    /// ended falls back to the first tab (Profile).</summary>
    private void _Read()
    {
        _Scopes = _Composition.Settings.Scopes();
        if (!_Scopes.Contains(_Shown))
        {
            _Shown = SettingScopeId.Profile;
            _Problems.Clear();
        }

        // The tab marks: the pending values every window and agent shares, so a mark follows an edit made anywhere.
        _TabEdits.Clear();
        foreach (SettingScopeId scope in _Scopes)
        {
            int edits = _Composition.Settings.EditedCount(scope);
            if (edits > 0)
            {
                _TabEdits[scope] = edits;
            }
        }

        _Rows = _Composition.Settings.Read(new SettingsQuery(Scope: _Shown));
        _ReadRanges();
        _Rebuild();
    }

    /// <summary>Reads the range of every row of the shown tab from its settings manager, once per read rather than per
    /// render.</summary>
    /// <remarks>An instance scope can end between <see cref="SettingsService.Scopes"/> and
    /// <see cref="SettingsService.View"/>; the view
    /// then refuses the scope, the tooltips show no range for this read, and the refresh that the ended instance raises
    /// falls back to
    /// the first tab (Profile).</remarks>
    private void _ReadRanges()
    {
        _Ranges.Clear();
        ReadOnlySettingsManagerView view;
        try
        {
            view = _Composition.Settings.View(_Shown);
        }
        catch (ArgumentException)
        {
            // The scope ended after Scopes() listed it: no ranges for this read (see remarks).
            return;
        }

        foreach (SettingRow row in _Rows)
        {
            if (view.GetSetting(row.Key) is { } setting && SettingsPageModel.RangeOf(setting) is { } range)
            {
                _Ranges[row.Key] = range;
            }
        }
    }

    /// <summary>Rebuilds the groups from the last rows and the search.</summary>
    private void _Rebuild()
    {
        IReadOnlyList<PluginRow> plugins = _Composition.Plugins.Rows();
        _Groups = SettingsPageModel.Build(_Rows, _Search, owner => _PluginName(plugins, owner), _T.Limits, _T
            .BaseOwner);
    }

    /// <summary>The tooltip of a row's description in the window's language: full description, default, and
    /// range.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The tooltip text.</returns>
    private string _TipOf(SettingRow row) => SettingsPageModel.Tip(_T, row, _Ranges.TryGetValue(row.Key,
        out SettingRange range)
        ? range
        : null);

    /// <summary>The plugin UI name of an owner, or null when no plugin has that name.</summary>
    /// <param name="plugins">The plugin rows.</param>
    /// <param name="owner">The owner.</param>
    /// <returns>The name or null.</returns>
    private static string? _PluginName(IReadOnlyList<PluginRow> plugins, string owner)
    {
        foreach (PluginRow plugin in plugins)
        {
            if (string.Equals(plugin.UiName, owner, StringComparison.Ordinal))
            {
                return plugin.UiName;
            }
        }

        return null;
    }

    /// <summary>The search changed (per keystroke, locally): the groups follow, no command runs.</summary>
    private void _OnSearch() => _Rebuild();

    /// <summary>Shows a tab.</summary>
    /// <param name="scope">The scope.</param>
    private void _Show(SettingScopeId scope)
    {
        if (scope == _Shown)
        {
            return;
        }

        _Shown = scope;
        _Problems.Clear();
        _BarProblem = null;

        // The person moved on from the link's target: its sentence no longer describes what shows.
        _UnknownTab = null;
        _UnknownGroup = null;
        _Read();
    }

    /// <summary>The title of a tab.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The title.</returns>
    private string _TabTitle(SettingScopeId scope) => scope == SettingScopeId.Application
        ? _T.ApplicationTab
        : scope == SettingScopeId.Profile
            ? _T.ProfileTab
            : scope.ToString();

    /// <summary>The instance of an instance scope, or null for the application and the profile scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The instance; the scope kind of an instance scope is a target kind (checked at build).</returns>
    private static TargetInstanceId? _InstanceOf(SettingScopeId scope) => scope.Instance is { } instance
        ? new TargetInstanceId(scope.Kind, instance)
        : null;

    /// <summary>The tooltip of a tab: explains where its values apply (naming the active profile for Profile, every
    /// profile for Application, and the instance badge tooltip plus the instance scope line for an instance
    /// scope).</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The tooltip text.</returns>
    /// <remarks>Read at each render; a profile switch or instance rename re-renders the tabs.</remarks>
    private string _TabTip(SettingScopeId scope)
    {
        if (scope == SettingScopeId.Profile)
        {
            return _T.ProfileScopeTip(_Composition.Profiles.Active);
        }

        if (scope == SettingScopeId.Application)
        {
            return _T.ApplicationScopeTip;
        }

        TargetInstanceId instance = _InstanceOf(scope)!.Value;
        InstanceFace? face = _Composition.Targets.TryGetFace(instance, out InstanceFace? found)
            ? found
            : null;
        string badgeTip = InstanceBadge.TipOf(_Composition, _View?.Language ?? "en", instance, face);
        return badgeTip + "\n" + _T.InstanceScopeTip;
    }

    /// <summary>An instance changed its name or color on any thread: one coalesced refresh renews the tabs'
    /// tooltips.</summary>
    /// <param name="sender">The registry.</param>
    /// <param name="id">The instance.</param>
    private void _OnInstance(object? sender, TargetInstanceId id) => _Refresh?.Signal();

    /// <summary>The key of the Appearance group, which starts open: it holds theme, UI scale, and language, the
    /// settings a person
    /// looks for first.</summary>
    /// <remarks>
    /// Sync: <c>BaseSettings.AppearanceGroup</c> in NetworkInspector.BaseApp.Core (internal there, so the page repeats
    /// the
    /// value).</remarks>
    private const string _AppearanceGroupKey = "appearance";

    /// <summary>Whether a group is open: the person's choice (or a link's, <see cref="_OpenOnly"/>), else open while a
    /// search
    /// matches it, and the Appearance group open without a search too.</summary>
    /// <param name="group">The group.</param>
    /// <returns>Open or not.</returns>
    private bool _IsOpen(SettingsGroupView group) => _Open.TryGetValue(group.Key, out bool open)
        ? open
        : _Searching || string.Equals(group.Key, _AppearanceGroupKey, StringComparison.Ordinal);

    /// <summary>Opens or closes a group.</summary>
    /// <param name="group">The group.</param>
    private void _Toggle(SettingsGroupView group) => _Open[group.Key] = !_IsOpen(group);

    /// <summary>Whether at least one visible group is currently collapsed.</summary>
    private bool _CanExpandAll => _Groups.Any(group => !_IsOpen(group));

    /// <summary>Whether at least one visible group is currently expanded.</summary>
    private bool _CanCollapseAll => _Groups.Any(_IsOpen);

    /// <summary>Localized disabled reason for Expand all, or <see langword="null"/> when enabled.</summary>
    private string? _ExpandAllDisabledReason => _CanExpandAll
        ? null
        : _Groups.Count == 0
            ? _T.NoGroupsToToggle
            : _T.AllGroupsExpanded;

    /// <summary>Localized disabled reason for Collapse all, or <see langword="null"/> when enabled.</summary>
    private string? _CollapseAllDisabledReason => _CanCollapseAll
        ? null
        : _Groups.Count == 0
            ? _T.NoGroupsToToggle
            : _T.AllGroupsCollapsed;

    /// <summary>Opens every group.</summary>
    private void _ExpandAll()
    {
        if (!_CanExpandAll)
        {
            return;
        }

        foreach (SettingsGroupView group in _Groups)
        {
            _Open[group.Key] = true;
        }
    }

    /// <summary>Closes every group.</summary>
    private void _CollapseAll()
    {
        if (!_CanCollapseAll)
        {
            return;
        }

        foreach (SettingsGroupView group in _Groups)
        {
            _Open[group.Key] = false;
        }
    }

    /// <summary>The refusal line of this window's last refused text for a key: the refusal followed by what Apply does
    /// with the row,
    /// or null.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The line, for example
    /// <c>… is refused: a whole number from 0 to 1000000. Apply keeps the old value.</c>, or null.</returns>
    private string? _ProblemOf(string key) => _Problems.TryGetValue(key, out string? problem)
        ? _T.RefusedApplyKeeps(problem)
        : null;

    /// <summary>Commits a text: <c>settings.set</c>; a refusal stays in this window's editor.</summary>
    /// <param name="row">The row.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    private async Task _CommitAsync(SettingRow row, string text)
    {
        string json = JsonSerializer.Serialize(new SettingsSetParameters(_ScopeText(_Shown), row.Key, text), BaseJson
            .Options);
        JsonCommandAnswer answer = await _Commands.RunAsync(SettingsCommands.Set.Name, json, toastOnRefusal: false)
            .ConfigureAwait(true);
        if (answer.Ok)
        {
            _ = _Problems.Remove(row.Key);
        }
        else
        {
            _Problems[row.Key] = answer.Error?.Message ?? string.Empty;
        }

        _Read();
    }

    /// <summary>Restores a key's default: <c>settings.restoreDefault</c>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>A task.</returns>
    private async Task _RestoreAsync(SettingRow row)
    {
        string json = JsonSerializer.Serialize(new SettingsKeyParameters(_ScopeText(_Shown), row.Key), BaseJson
            .Options);
        _ = await _Commands.RunAsync(SettingsCommands.RestoreDefault.Name, json).ConfigureAwait(true);
        _ = _Problems.Remove(row.Key);
        _Read();
    }

    /// <summary>Whether Restore default has nothing to do.</summary>
    /// <param name="row">The row.</param>
    /// <returns><see langword="true"/> when the value is the default and nothing waits.</returns>
    private static bool _AtDefault(SettingRow row) => row.PendingText is null && string.Equals(row.ValueText, row
        .DefaultText, StringComparison.Ordinal);

    /// <summary>The state chip of a row, or null: only this window shows a refused text as invalid.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The chip text or null.</returns>
    private string? _Chip(SettingRow row)
    {
        if (_Problems.ContainsKey(row.Key))
        {
            return _T.StateInvalid;
        }

        if (row.PendingText is not null)
        {
            return _T.StateEdited;
        }

        return row.State switch
        {
            SettingRowState.WaitingForReset => _T.StateWaitingForReset,
            SettingRowState.WaitingForRestart => _T.StateWaitingForRestart,
            SettingRowState.SetForThisRun => _T.StateSetForThisRun,
            _ => null,
        };
    }

    /// <summary>The activation mark of a row, or null for a setting that takes effect at once.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The text: after a restart; after the reset action of the shown instance tab when its kind declares one;
    /// else at the
    /// next reset.</returns>
    private string? _ActivationText(SettingRow row) => row.Activation switch
    {
        SettingRowActivation.Restart => _T.ActivationRestart,
        SettingRowActivation.Reset when _ResetActionOf(row.Scope) is { } action => _T.ActivationAfter(action),
        SettingRowActivation.Reset => _T.ActivationNextReset,
        _ => null,
    };

    /// <summary>The reset action of an instance scope as its notice button reads it (<c>Reset counter 1</c>), or null
    /// when the scope
    /// has no instance or its kind declares no reset.</summary>
    /// <param name="scope">The scope of the row.</param>
    /// <returns>The action text, or null.</returns>
    /// <remarks>
    /// Sync: <c>SettingsNotices._NoticeOf</c> (the reset notice names the same action for the same instance).
    /// </remarks>
    private string? _ResetActionOf(SettingScopeId scope) =>
        scope.Instance is { } number && _Composition.Targets.TryGetReset(scope.Kind, out _)
            ? _T.ResetInstance(SettingsNotices.InstanceText(new TargetInstanceId(scope.Kind, number)))
            : null;

    /// <summary>Whether a limit row is off now or by its pending value.</summary>
    /// <param name="row">The row.</param>
    /// <returns><see langword="true"/> when off.</returns>
    private static bool _IsOff(SettingRow row) => string.Equals(row.PendingText ?? row.ValueText, "off", StringComparison
        .OrdinalIgnoreCase);

    /// <summary>Applies the shown tab: <c>settings.apply</c>; keys that wait for a restart or a reset become window
    /// notices
    /// (<see cref="SettingsNotices.Show"/>), which stay across tabs and pages.</summary>
    /// <returns>A task.</returns>
    private async Task _ApplyAsync()
    {
        if (_Edited == 0)
        {
            return;
        }

        bool tokenWasOn = _TokenOn;
        string json = JsonSerializer.Serialize(new SettingsScopeParameters(_ScopeText(_Shown)), BaseJson.Options);
        JsonCommandAnswer answer = await _Commands.RunAsync(SettingsCommands.Apply.Name, json, toastOnRefusal: false)
            .ConfigureAwait(true);
        _BarProblem = answer.Ok
            ? null
            : answer.Error?.Message;
        if (answer.Ok && !tokenWasOn && _TokenOn && _Window.SessionId is null && _Web.StartLinks is { } links)
        {
            // Security: the person turned the check on in this window, which needed no proof until now; a one-time
            // start link of
            // this run gives the window a session cookie, so it stays in after a reload. Rejected: putting the token
            // into the
            // window (it would be readable by page script). Residual risk: none beyond the start link's own (one use,
            // short life).
            _Navigation.NavigateTo("start?key=" + Uri.EscapeDataString(links.Issue()), forceLoad: true);
            return;
        }

        if (answer.Ok && answer.ResultJson is { } result)
        {
            ApplyResult applied = JsonSerializer.Deserialize<ApplyResult>(result, BaseJson
                .Options)!; // Non-null: the command's own result.
            _Notices.Show(_Shown, applied);
        }

        _Problems.Clear();
        _Read();
    }

    /// <summary>Discards the shown tab: <c>settings.discard</c>.</summary>
    /// <returns>A task.</returns>
    private async Task _DiscardAsync()
    {
        if (_Edited == 0)
        {
            return;
        }

        string json = JsonSerializer.Serialize(new SettingsScopeParameters(_ScopeText(_Shown)), BaseJson.Options);
        JsonCommandAnswer answer = await _Commands.RunAsync(SettingsCommands.Discard.Name, json, toastOnRefusal: false)
            .ConfigureAwait(true);
        _BarProblem = answer.Ok
            ? null
            : answer.Error?.Message;
        _Problems.Clear();
        _Read();
    }
}
