// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The window notices of Apply on the Settings page: one notice for the values that take effect only after a
/// restart
/// (<c>settings.restart</c>, gathered over every scope this window applied) and one per scope for the values that take
/// effect only
/// after a reset (<c>settings.reset.{scope}</c>). The reset notice of an instance offers the reset its kind declares
/// (<see cref="TargetRegistry.TryGetReset"/>) as its action; a kind without a reset gets no button. A notice goes when
/// its person
/// closes it, when its reset answered ok, or when none of its values waits any more (a reset by an agent or another
/// window, a profile
/// switch, an ended instance).</summary>
/// <remarks>Scoped: one per window (circuit), so a notice stays while the person changes tabs and pages; another window
/// never sees
/// it. Thread safety: the tracked notices and the window's <see cref="ShellSession"/> are touched on the window's
/// dispatcher only.
/// <see cref="Show"/> (the Settings page after Apply), the reset action (a click in the notice strip), and
/// <see cref="Attach"/> (the
/// notice strip) run there. <see cref="SettingsService.Changed"/> arrives on any thread: its handler reads only
/// volatile fields and
/// hands the check to the dispatcher the notice strip attached. Rejected: a lock around the tracked notices, because
/// the session is
/// not thread-safe and must be touched on the dispatcher anyway. While no dispatcher is attached a change removes
/// nothing; the next
/// change after the attach checks again. Architecture: docs/architecture.md § BaseApp (Base page flows).
/// <para>Sync: the texts <c>TakeEffectAfterRestart</c>, <c>TakeEffectAfterReset</c>, <c>TakeEffectAtNextReset</c>, and
/// <c>ResetInstance</c> of <see cref="BaseTexts"/>, the notice ids, and the hooks of NoticeStrip.razor that
/// NetworkInspector.BaseApp.UiTest/Settings/SettingsNoticeTests.cs and PluginPathsTests.cs read.</para></remarks>
/// <seealso cref="ShellSession"/>
/// <seealso cref="NoticeStrip"/>
internal sealed class SettingsNotices : IDisposable
{
    #region Configuration and state

    /// <summary>The id of the restart notice.</summary>
    internal const string RestartId = "settings.restart";

    /// <summary>The start of the id of a reset notice; the scope's text form follows
    /// (<c>settings.reset.counter:1</c>).</summary>
    internal const string ResetIdPrefix = "settings.reset.";

    /// <summary>The composition: the settings rows and the kinds' resets.</summary>
    private readonly CoreComposition _Composition;

    /// <summary>The window's view state that holds the notices.</summary>
    private readonly ShellSession _Session;

    /// <summary>Runs the reset with origin Ui.</summary>
    private readonly ShellCommands _Commands;

    /// <summary>The base texts in the window language.</summary>
    private readonly ITexts<BaseTexts> _Texts;

    /// <summary>The values each shown notice names, by notice id, in the order they were applied. Dispatcher
    /// only.</summary>
    private readonly Dictionary<string, List<WaitingValue>> _Tracked = new(StringComparer.Ordinal);

    /// <summary>The check as one delegate. Perf: created once, so a settings change allocates no delegate per
    /// event.</summary>
    private readonly Action _CheckOnDispatcher;

    /// <summary>Hands work to the window's dispatcher, or null while no notice strip is attached; read on any
    /// thread.</summary>
    private volatile Func<Action, Task>? _Dispatch;

    /// <summary>Whether any notice is tracked; read on any thread so a settings change in a window without settings
    /// notices costs no
    /// dispatcher hop. Written on the dispatcher only.</summary>
    private volatile bool _Watching;

    /// <summary>Whether <see cref="Dispose"/> ran; a check handed over before it does nothing.</summary>
    private volatile bool _Disposed;

    /// <summary>Creates the notices of one window and follows the settings.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="session">The window's view state.</param>
    /// <param name="commands">The window's command runner.</param>
    /// <param name="texts">The base texts.</param>
    /// <exception cref="ArgumentNullException">A parameter is null.</exception>
    internal SettingsNotices(CoreComposition composition, ShellSession session, ShellCommands commands,
        ITexts<BaseTexts> texts)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(texts);
        _Composition = composition;
        _Session = session;
        _Commands = commands;
        _Texts = texts;
        _CheckOnDispatcher = _Check;
        _Composition.Settings.Changed += _OnSettingsChanged;
    }

    /// <summary>Attaches the window's dispatcher, or detaches it with <see langword="null"/>; the notice strip calls it
    /// on the
    /// dispatcher when it starts and when it ends.</summary>
    /// <param name="dispatch">Runs an action on the window's dispatcher (the strip's <c>InvokeAsync</c>), or
    /// null.</param>
    internal void Attach(Func<Action, Task>? dispatch) => _Dispatch = dispatch;

    /// <summary>Stops following the settings.</summary>
    public void Dispose()
    {
        _Disposed = true;
        _Composition.Settings.Changed -= _OnSettingsChanged;
    }

    /// <summary>One value a notice names.</summary>
    /// <param name="Scope">The scope it was applied in.</param>
    /// <param name="Key">The setting key.</param>
    private readonly record struct WaitingValue(SettingScopeId Scope, string Key);

    #endregion

    #region Notices after Apply

    /// <summary>The id of the reset notice of a scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>For example <c>settings.reset.counter:1</c>.</returns>
    internal static string ResetIdOf(SettingScopeId scope) => ResetIdPrefix + scope.ToString();

    /// <summary>Turns what an Apply did into window notices: the restart values join the restart notice, the reset
    /// values the reset
    /// notice of <paramref name="scope"/>; values in effect at once make no notice. Call on the window's
    /// dispatcher.</summary>
    /// <param name="scope">The scope that was applied.</param>
    /// <param name="result">The answer of <c>settings.apply</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The window ended.</exception>
    /// <remarks>A notice already shown keeps its values and gains the new ones (each named once); a notice its person
    /// closed starts
    /// afresh, because its earlier values were read and dismissed.</remarks>
    internal void Show(SettingScopeId scope, ApplyResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        ObjectDisposedException.ThrowIf(_Disposed, this);
        if (result.WaitingForRestart.Count > 0)
        {
            _Add(RestartId, scope, result.WaitingForRestart);
        }

        if (result.WaitingForReset.Count > 0)
        {
            _Add(ResetIdOf(scope), scope, result.WaitingForReset);
        }
    }

    /// <summary>Adds values to a notice and shows it with its new text.</summary>
    /// <param name="id">The notice id.</param>
    /// <param name="scope">The scope of the values.</param>
    /// <param name="keys">The keys, at least one.</param>
    private void _Add(string id, SettingScopeId scope, IReadOnlyList<string> keys)
    {
        // A notice the person closed (or never shown) starts with no values.
        if (!_Tracked.TryGetValue(id, out List<WaitingValue>? values) || !_IsShown(id))
        {
            values = [];
            _Tracked[id] = values;
        }

        foreach (string key in keys)
        {
            WaitingValue value = new(scope, key);
            if (!values.Contains(value))
            {
                values.Add(value);
            }
        }

        _Watching = true;
        _Session.AddNotice(_NoticeOf(id, values));
    }

    /// <summary>The notice for its values in the window language: the restart sentence; for an instance scope the reset
    /// sentence that
    /// names the instance, with the kind's reset as the action when the kind declares one; for the application or the
    /// profile the
    /// reset sentence without an instance.</summary>
    /// <param name="id">The notice id.</param>
    /// <param name="values">Its values, at least one; a reset notice's values share one scope.</param>
    /// <returns>The notice.</returns>
    /// <remarks>
    /// Sync: <c>SettingsPage._ResetActionOf</c> (the row's activation mark names the same reset action before any
    /// edit).
    /// </remarks>
    private ShellNotice _NoticeOf(string id, List<WaitingValue> values)
    {
        BaseTexts t = _Texts.Current;
        string keys = _KeysText(values);
        if (string.Equals(id, RestartId, StringComparison.Ordinal))
        {
            return new ShellNotice(id, t.TakeEffectAfterRestart(keys), null, null);
        }

        SettingScopeId scope = values[0].Scope;
        if (scope.Instance is not { } number)
        {
            return new ShellNotice(id, t.TakeEffectAtNextReset(keys), null, null);
        }

        // Invariant: the scope kind of an instance scope is a target kind (checked when the settings declarations are
        // built).
        TargetInstanceId instance = new(scope.Kind, number);
        string name = InstanceText(instance);
        string text = t.TakeEffectAfterReset(keys, name);
        if (!_Composition.Targets.TryGetReset(scope.Kind, out string? command))
        {
            // No button for a kind without a reset: a button would do nothing the person could see.
            return new ShellNotice(id, text, null, null);
        }

        return new ShellNotice(id, text, t.ResetInstance(name), () => _ResetAsync(id, command, instance));
    }

    /// <summary>The instance as a notice names it: kind and instance with a space, for example
    /// <c>counter 1</c>.</summary>
    /// <param name="instance">The instance.</param>
    /// <returns>The text; the same in every language, like the keys the notice names beside it.</returns>
    internal static string InstanceText(TargetInstanceId instance) => instance.Kind + " " + instance.Instance;

    /// <summary>The keys of a notice, each named once, comma-separated in the order they were applied.</summary>
    /// <param name="values">The values.</param>
    /// <returns>For example <c>plugins.paths, ui.theme</c>.</returns>
    private static string _KeysText(List<WaitingValue> values)
    {
        // The same key may wait in two scopes (restart notice); the sentence names it once. List.Contains compares
        // strings ordinally.
        List<string> keys = new(values.Count);
        foreach (WaitingValue value in values)
        {
            if (!keys.Contains(value.Key))
            {
                keys.Add(value.Key);
            }
        }

        return string.Join(", ", keys);
    }

    /// <summary>Whether a notice is in the window's strip now; the person's close removes it there.</summary>
    /// <param name="id">The notice id.</param>
    /// <returns><see langword="true"/> when shown.</returns>
    private bool _IsShown(string id)
    {
        foreach (ShellNotice notice in _Session.Notices)
        {
            if (string.Equals(notice.Id, id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Reset action

    /// <summary>Runs the kind's reset for the instance with origin Ui; on ok the notice goes. A refusal keeps the
    /// notice: the window's
    /// command runner shows its sentence as a toast, and the values still wait.</summary>
    /// <param name="id">The notice id.</param>
    /// <param name="command">The reset command of the instance's kind.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>A task.</returns>
    /// <remarks>The pipeline activates the waiting values after an ok answer of the reset; the settings change that
    /// raises also
    /// reaches <see cref="_Check"/>, which then finds nothing left. Removing here as well spares the person the wait
    /// for that hop.</remarks>
    private async Task _ResetAsync(string id, string command, TargetInstanceId instance)
    {
        JsonCommandAnswer answer = await _Commands.RunAsync(command, target: instance.ToString()).ConfigureAwait(true);
        if (answer.Ok)
        {
            _Remove(id);
        }
    }

    /// <summary>Forgets a notice and removes it from the strip; nothing when it is gone already.</summary>
    /// <param name="id">The notice id.</param>
    private void _Remove(string id)
    {
        _ = _Tracked.Remove(id);
        _Session.RemoveNotice(id);
        _Watching = _Tracked.Count > 0;
    }

    #endregion

    #region Waits that end

    /// <summary>A settings change on any thread: hands one check to the window's dispatcher.</summary>
    /// <param name="sender">The settings service.</param>
    /// <param name="args">The event.</param>
    private void _OnSettingsChanged(object? sender, EventArgs args)
    {
        // Invariant: this runs on the thread of the change; it touches neither the session nor the tracked notices.
        if (!_Watching || _Dispatch is not { } dispatch)
        {
            return;
        }

        _ = dispatch(_CheckOnDispatcher);
    }

    /// <summary>On the dispatcher: forgets the notices the person closed, removes a notice none of whose values waits
    /// any more, and
    /// renames a notice that lost some of its values.</summary>
    /// <remarks>Cost: one settings read per scope that a notice names (settings lists are small; a cold
    /// path).</remarks>
    private void _Check()
    {
        if (_Disposed)
        {
            return;
        }

        Dictionary<SettingScopeId, IReadOnlyList<SettingRow>> rows = [];
        List<string> gone = [];
        List<string> renamed = [];
        foreach ((string id, List<WaitingValue> values) in _Tracked)
        {
            if (!_IsShown(id))
            {
                gone.Add(id);
                continue;
            }

            SettingRowState wait = string.Equals(id, RestartId, StringComparison.Ordinal)
                ? SettingRowState.WaitingForRestart
                : SettingRowState.WaitingForReset;
            int ended = values.RemoveAll(value => !_StillWaits(rows, value, wait));
            if (values.Count == 0)
            {
                gone.Add(id);
            }
            else if (ended > 0)
            {
                renamed.Add(id);
            }
        }

        foreach (string id in gone)
        {
            _Remove(id);
        }

        foreach (string id in renamed)
        {
            _Session.AddNotice(_NoticeOf(id, _Tracked[id]));
        }

        _Watching = _Tracked.Count > 0;
    }

    /// <summary>Whether a value still waits as its notice says.</summary>
    /// <param name="rows">The rows read in this check, by scope; filled on the first need of a scope.</param>
    /// <param name="value">The value.</param>
    /// <param name="wait">The wait its notice names.</param>
    /// <returns><see langword="true"/> while its row shows that wait, or a pending or refused text that hides the wait
    /// (the mark stays
    /// under an edit, so the notice keeps the value until the edit is applied or discarded); <see langword="false"/>
    /// when its scope or
    /// row is gone or the wait ended.</returns>
    private bool _StillWaits(Dictionary<SettingScopeId, IReadOnlyList<SettingRow>> rows, WaitingValue value,
        SettingRowState wait)
    {
        if (!rows.TryGetValue(value.Scope, out IReadOnlyList<SettingRow>? scopeRows))
        {
            scopeRows = _Composition.Settings.Read(new SettingsQuery(Scope: value.Scope));
            rows[value.Scope] = scopeRows;
        }

        foreach (SettingRow row in scopeRows)
        {
            if (string.Equals(row.Key, value.Key, StringComparison.Ordinal))
            {
                return row.State == wait || row.State is SettingRowState.Edited or SettingRowState.Invalid;
            }
        }

        return false;
    }

    #endregion
}
