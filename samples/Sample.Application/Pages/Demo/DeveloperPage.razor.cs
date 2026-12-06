// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Pages.Demo;

/// <summary>One line of the developer page's Plugin faults section.</summary>
/// <param name="UiName">The plugin's UI name.</param>
/// <param name="Line">What the section shows for it.</param>
internal sealed record PluginFault(string UiName, string Line);

/// <summary>The sample's developer page, last of the Demo group: the UI state as <c>ui.state</c> answers it, the log
/// file and the log
/// level (changed with <c>settings.set</c> and <c>settings.apply</c>), the latest Errors with their exceptions, the
/// latest changing
/// commands of the command log with a replay of the last three, and the plugins with faults, a failed state, or a
/// latest Error.</summary>
/// <remarks>
/// <para>Every fact is read through a command with origin ui, the way an agent reads it, so what the page shows is what
/// agents read;
/// only the log file path has no base command and is read from the settings folder, the way the sample's status field
/// <c>sampleLogFile</c> reads it for agents (<see cref="SampleLogFile"/>). The base packages carry no developer page:
/// this one lives in
/// the sample. Help ▸ Debugging guide opens this page, whose link leads to the debugging guide
/// (<see cref="GuideLink"/>).</para>
/// <para>Refresh: on the first interactive render, on the Refresh tool, after its own changes, and coalesced after a
/// message or plugin
/// change (at most one pending refresh, 250 ms after the first change); the UI state part follows the open page, the
/// popups, and the
/// dashboard through their watches (at most ten deliveries a second). The page never refreshes on a command log change:
/// its own
/// reads are entries of that log, so it would refresh itself forever. Render mode: the shell's (Interactive
/// Server).</para>
/// <para>Thread safety: the fields are written on the renderer's dispatcher only (event handlers enter it through
/// <see cref="ComponentBase.InvokeAsync(Func{Task})"/>); <see cref="_Scheduled"/> is the one field changed from other
/// threads, through
/// <see cref="Interlocked"/>.</para>
/// </remarks>
public partial class DeveloperPage : IAsyncDisposable
{
    #region Configuration and state

    /// <summary>The most Errors and commands the page lists: a display rule (one screen), not a bound on
    /// input.</summary>
    internal const int Shown = 20;

    /// <summary>How many of the newest changing commands one replay repeats.</summary>
    internal const int ReplayCount = 3;

    /// <summary>The log folder below the settings folder, where the base writes one log file per start.</summary>
    /// <remarks>
    /// Sync: <c>BaseFolders.Logs</c> of NetworkInspector.BaseApp.Core (internal there, so the sample names it again).
    /// </remarks>
    internal const string LogFolder = "logs";

    /// <summary>The address of the debugging guide in the repository, which the page links; it opens in a new tab (web)
    /// or through the
    /// external opener in the default browser (desktop).</summary>
    /// <remarks>
    /// Sync: the path of docs/guides/debugging.md; <c>_DebuggingGuideAddress</c> of NetworkInspector.BaseApp.UiTest
    /// SampleTryoutTests (the same address, written out there because the sample's internals are not visible to the UI
    /// tests).</remarks>
    internal const string GuideLink = SampleApplication.RepositoryLink + "/blob/main/docs/guides/debugging.md";

    /// <summary>The page size of the command log and plugin reads: wide enough to find <see cref="Shown"/> changing
    /// commands among the
    /// page's own reads. Internal tuning; the base caps it at <c>agent.pageRows</c>.</summary>
    private const int _ReadPage = 100;

    /// <summary>The delay that coalesces a burst of message or plugin changes into one refresh.</summary>
    private static readonly TimeSpan _Coalesce = TimeSpan.FromMilliseconds(250);

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Options = new();

    /// <summary>The indented form of the UI state.</summary>
    private static readonly JsonSerializerOptions _Indented = new() { WriteIndented = true };

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The sample's texts in the window language.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the page.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>Ends the coalesced refreshes when the page goes.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>Whether a commands' kind is a change (true) or a read (false), by name; filled from
    /// <c>commands.describe</c>.</summary>
    private readonly Dictionary<string, bool> _Changing = new(StringComparer.Ordinal);

    /// <summary>The watches of the UI state parts, after the first interactive render.</summary>
    private readonly List<IDisposable> _Watches = [];

    /// <summary>1 while a coalesced refresh waits; changed with <see cref="Interlocked"/> only.</summary>
    private int _Scheduled;

    /// <summary>Whether the subscriptions run (after the first interactive render).</summary>
    private bool _Started;

    /// <summary>The UI state as indented JSON.</summary>
    private string _UiState = string.Empty;

    /// <summary>The newest log file, or null when the log folder holds none.</summary>
    private string? _LogPath;

    /// <summary>The log level the select shows.</summary>
    private string _Level = string.Empty;

    /// <summary>The log level the application uses now (after the last apply).</summary>
    private string _AppliedLevel = string.Empty;

    /// <summary>The log level choices.</summary>
    private IReadOnlyList<string> _Levels = [];

    /// <summary>The refusal of the last level change, or null.</summary>
    private string? _LevelProblem;

    /// <summary>The latest Errors, newest first.</summary>
    private IReadOnlyList<MessageItem> _Errors = [];

    /// <summary>The latest changing commands that ended ok, newest first.</summary>
    private List<CommandLogItem> _Commands = [];

    /// <summary>The plugins with faults, a failed state, or a latest Error, in load order
    /// (<see cref="FaultsOf"/>).</summary>
    private IReadOnlyList<PluginFault> _Faults = [];

    /// <summary>The result of the last replay, or null.</summary>
    private string? _ReplayText;

    /// <summary>The refusal of the last read, or null.</summary>
    private string? _ReadProblem;

    #endregion

    #region Lifecycle and refresh

    /// <summary>Reads everything and subscribes after the first interactive render (a prerender runs no
    /// command).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Started)
        {
            return;
        }

        _Started = true;
        _Watches.Add(_Composition.UiState.Watch(_Composition.Pages.OpenPage, page => _ = InvokeAsync(
            _RefreshUiStateAsync)));
        _Watches.Add(_Composition.UiState.Watch(_Composition.Popups.Stack, stack => _ = InvokeAsync(
            _RefreshUiStateAsync)));
        _Watches.Add(_Composition.UiState.Watch(_Composition.Dashboard, layout => _ = InvokeAsync(
            _RefreshUiStateAsync)));
        _Composition.Messages.Changed += _OnSourceChanged;
        _Composition.Plugins.Changed += _OnSourceChanged;
        await _RefreshAsync().ConfigureAwait(true);
        StateHasChanged();
    }

    /// <summary>The top row's one tool, Refresh (<c>data-tool=dev-refresh</c>), built per render in the window
    /// language.</summary>
    private IReadOnlyList<Tool> _Tools => [new("dev-refresh", _T.Current.Refresh, Icons.Rotate, _T.Current.RefreshTip,
        _RefreshAsync)];

    /// <summary>Reads every section again.</summary>
    /// <returns>A task.</returns>
    private async Task _RefreshAsync()
    {
        _ReadProblem = null;
        await _ReadUiStateAsync().ConfigureAwait(true);
        _LogPath = NewestLog(Path.Combine(_Composition.SettingsFolder, LogFolder));
        await _ReadLevelAsync().ConfigureAwait(true);
        await _ReadErrorsAsync().ConfigureAwait(true);
        await _ReadCommandsAsync().ConfigureAwait(true);
        await _ReadFaultsAsync().ConfigureAwait(true);
    }

    /// <summary>Reads the UI state again and re-renders (a watch delivery).</summary>
    /// <returns>A task.</returns>
    private async Task _RefreshUiStateAsync()
    {
        await _ReadUiStateAsync().ConfigureAwait(true);
        StateHasChanged();
    }

    /// <summary>A message or plugin change (any thread): one refresh after <see cref="_Coalesce"/>, however many
    /// changes come.</summary>
    /// <param name="sender">The source.</param>
    /// <param name="args">The event.</param>
    private void _OnSourceChanged(object? sender, EventArgs args)
    {
        if (Interlocked.Exchange(ref _Scheduled, 1) == 1)
        {
            return;
        }

        _ = _RefreshLaterAsync(_Stop.Token);
    }

    /// <summary>Waits <see cref="_Coalesce"/>, then refreshes on the dispatcher; a page that went refreshes
    /// nothing.</summary>
    /// <param name="cancellationToken">Ends the wait when the page goes.</param>
    /// <returns>A task that never fails.</returns>
    private async Task _RefreshLaterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_Coalesce, cancellationToken).ConfigureAwait(false);
            _ = Interlocked.Exchange(ref _Scheduled, 0);
            await InvokeAsync(async () =>
            {
                await _RefreshAsync().ConfigureAwait(true);
                StateHasChanged();
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The page went while the refresh waited: nothing to show.
        }
        catch (ObjectDisposedException)
        {
            // The renderer of a closed window ended between the wait and the refresh.
        }
    }

    /// <summary>Ends the watches, the subscriptions, and a waiting refresh.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        await _Stop.CancelAsync().ConfigureAwait(true);
        _Stop.Dispose();
        if (_Started)
        {
            _Composition.Messages.Changed -= _OnSourceChanged;
            _Composition.Plugins.Changed -= _OnSourceChanged;
            foreach (IDisposable watch in _Watches)
            {
                watch.Dispose();
            }
        }

        GC.SuppressFinalize(this);
    }

    #endregion

    #region Reads

    /// <summary>Reads <c>ui.state</c> as JSON (the answer agents get) and indents it.</summary>
    /// <returns>A task.</returns>
    private async Task _ReadUiStateAsync()
    {
        JsonCommandAnswer answer = await _Composition.Commands.RunJsonAsync(UiCommands.State.Name, "{}"u8.ToArray(),
            CommandOrigin.Ui, _Options,
            CancellationToken.None).ConfigureAwait(true);
        if (!answer.Ok || answer.ResultJson is null)
        {
            _ReadProblem = answer.Error?.Message;
            return;
        }

        _UiState = JsonNode.Parse(answer.ResultJson)?.ToJsonString(_Indented) ?? answer.ResultJson;
    }

    /// <summary>Reads <c>log.level</c> of the application scope: its value and its choices.</summary>
    /// <returns>A task.</returns>
    private async Task _ReadLevelAsync()
    {
        CommandResult<SettingsReadResult> read = await _Composition.Commands.RunAsync(SettingsCommands.Read,
            new SettingsReadParameters(SettingScopeId.Application.ToString(), Key: "log.level"), CommandOrigin.Ui, _Options,
                CancellationToken.None)
            .ConfigureAwait(true);
        if (!read.IsOk || read.Value.Rows.Count == 0)
        {
            _ReadProblem = read.IsOk
                ? null
                : read.Error.Message;
            return;
        }

        SettingRow row = read.Value.Rows[0];
        _Level = row.PendingText ?? row.ValueText;
        _AppliedLevel = row.ValueText;
        _Levels = row.Choices ?? [row.ValueText];
    }

    /// <summary>Reads the newest <see cref="Shown"/> Errors with <c>messages.list</c>.</summary>
    /// <returns>A task.</returns>
    private async Task _ReadErrorsAsync()
    {
        CommandResult<ReadPage<MessageItem>> read = await _Composition.Commands.RunAsync(MessageCommands.List,
            new MessageListParameters([MessageType.Error], PageSize: Shown), CommandOrigin.Ui, _Options,
                CancellationToken.None).ConfigureAwait(true);
        if (read.IsOk)
        {
            _Errors = read.Value.Entries;
        }
        else
        {
            _ReadProblem = read.Error.Message;
        }
    }

    /// <summary>Reads the newest changing commands that ended ok with <c>commands.log</c>; the kind of each name comes
    /// from
    /// <c>commands.describe</c>, once per name and page.</summary>
    /// <returns>A task.</returns>
    /// <remarks>Reads are left out: the page's own reads would hide everything else. Refused and failed entries are
    /// left out too,
    /// because the replay repeats what this list shows (see <see cref="_ReplayAsync"/>).</remarks>
    private async Task _ReadCommandsAsync()
    {
        CommandResult<ReadPage<CommandLogItem>> read = await _Composition.Commands.RunAsync(CatalogCommands.Log,
            new CommandLogParameters(PageSize: _ReadPage),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        if (!read.IsOk)
        {
            _ReadProblem = read.Error.Message;
            return;
        }

        List<CommandLogItem> changing = new(Shown);
        foreach (CommandLogItem entry in read.Value.Entries)
        {
            if (entry.Outcome == CommandOutcome.Ok && entry.Origin != CommandOrigin.Replay && await _IsChangingAsync(
                entry.Name).ConfigureAwait(true))
            {
                changing.Add(entry);
                if (changing.Count == Shown)
                {
                    break;
                }
            }
        }

        _Commands = changing;
    }

    /// <summary>Whether a command changes something (its kind is not Read), from <c>commands.describe</c>; cached per
    /// page.</summary>
    /// <param name="name">The command name.</param>
    /// <returns><see langword="true"/> for a change or destructive command; <see langword="false"/> for a read or an
    /// unknown name.</returns>
    private async Task<bool> _IsChangingAsync(string name)
    {
        if (_Changing.TryGetValue(name, out bool known))
        {
            return known;
        }

        CommandResult<CommandDescriptor> described = await _Composition.Commands.RunAsync(CatalogCommands.Describe,
            new CommandNameParameters(name),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        bool changing = described.IsOk && described.Value.Kind != CommandKind.Read;
        _Changing[name] = changing;
        return changing;
    }

    /// <summary>Reads the plugins with <c>plugins.list</c> and combines them with the latest Errors
    /// (<see cref="FaultsOf"/>); runs after
    /// <see cref="_ReadErrorsAsync"/>.</summary>
    /// <returns>A task.</returns>
    private async Task _ReadFaultsAsync()
    {
        CommandResult<ReadPage<PluginItem>> read = await _Composition.Commands.RunAsync(PluginCommands.List,
            new PageParameters(_ReadPage),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        if (read.IsOk)
        {
            _Faults = FaultsOf(read.Value.Entries, _Errors, _T.Current);
        }
        else
        {
            _ReadProblem = read.Error.Message;
        }
    }

    /// <summary>The plugins the Plugin faults section names, each once, in load order: (a) the plugins with contained
    /// faults or a failed
    /// state, with their state, fault count, and reason; (b) the plugins named as source of one of the latest Errors,
    /// with that Error's
    /// text (the newest one).</summary>
    /// <param name="plugins">The rows of <c>plugins.list</c>.</param>
    /// <param name="errors">The latest Errors, newest first.</param>
    /// <param name="texts">The texts of the window language.</param>
    /// <returns>The plugin's UI name and its line.</returns>
    /// <remarks>Why (b): the base counts faults of calls into a plugin, not a failing render of its page or status
    /// item, which it reports
    /// as an Error only. An Error names a plugin by its source: <c>plugin {UI name}</c> (with <c>: {own source}</c>
    /// after it) for a
    /// message the plugin emits, or the plugin's UI name itself for a failing page of the plugin.</remarks>
    internal static IReadOnlyList<PluginFault> FaultsOf(IReadOnlyList<PluginItem> plugins,
        IReadOnlyList<MessageItem> errors, SampleTexts texts)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(texts);
        List<PluginFault> faults = [];
        HashSet<string> named = new(StringComparer.Ordinal);
        foreach (PluginItem plugin in plugins)
        {
            // A name skipped as a duplicate copy appears twice in plugins.list: the section names it once.
            if (named.Contains(plugin.UiName))
            {
                continue;
            }

            string? line = null;
            if (plugin.Faults > 0 || plugin.State == NetworkInspector.Plugins.Loader.PluginState.Failed)
            {
                line = Invariant($"{plugin.UiName} · {plugin.State} · {texts.FaultCount(plugin.Faults)}");
                if (plugin.Reason is { Length: > 0 } reason)
                {
                    line += " · " + reason;
                }
            }
            else if (errors.FirstOrDefault(error => NamesPlugin(error.Source, plugin.UiName)) is { } error)
            {
                line = plugin.UiName + " · " + error.Text;
            }

            if (line is not null)
            {
                _ = named.Add(plugin.UiName);
                faults.Add(new PluginFault(plugin.UiName, line));
            }
        }

        return faults;
    }

    /// <summary>Whether a message source names a plugin: its UI name, <c>plugin {UI name}</c>, or
    /// <c>plugin {UI name}: …</c>.</summary>
    /// <param name="source">The message source.</param>
    /// <param name="uiName">The plugin's UI name.</param>
    /// <returns><see langword="true"/> when the source is the plugin's.</returns>
    /// <remarks>
    /// Sync: the source the base gives a plugin's messages (<c>BasePluginBuilder</c>, <c>plugin {UiName}</c>) and its
    /// pages'
    /// failures (<c>PageHost</c>, the UI name).</remarks>
    internal static bool NamesPlugin(string source, string uiName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(uiName);
        if (uiName.Length == 0)
        {
            return false;
        }

        string prefixed = "plugin " + uiName;
        return string.Equals(source, uiName, StringComparison.Ordinal) || string.Equals(source, prefixed,
            StringComparison.Ordinal)
            || source.StartsWith(prefixed + ":", StringComparison.Ordinal);
    }

    /// <summary>The newest <c>*.log</c> file directly in a folder, by last write time.</summary>
    /// <param name="folder">The log folder.</param>
    /// <returns>Its full path, or null when the folder is missing or holds no log file.</returns>
    /// <remarks>No command names the log file, so this one fact comes from the settings folder (the log folder of the
    /// base).</remarks>
    internal static string? NewestLog(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return null;
        }

        string? newest = null;
        DateTime newestTime = DateTime.MinValue;
        foreach (string file in Directory.EnumerateFiles(folder, "*.log", SearchOption.TopDirectoryOnly))
        {
            DateTime written = File.GetLastWriteTimeUtc(file);
            if (newest is null || written > newestTime)
            {
                (newest, newestTime) = (file, written);
            }
        }

        return newest;
    }

    #endregion

    #region Changes

    /// <summary>Sets <c>log.level</c> (application scope) with <c>settings.set</c> and applies it; a refusal shows next
    /// to the select.</summary>
    /// <param name="args">The change of the select.</param>
    /// <returns>A task.</returns>
    private async Task _OnLevelAsync(ChangeEventArgs args)
    {
        string level = args.Value as string ?? string.Empty;
        string scope = SettingScopeId.Application.ToString();
        CommandResult<SettingRow> set = await _Composition.Commands.RunAsync(SettingsCommands.Set,
            new SettingsSetParameters(scope, "log.level", level),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        if (set.IsOk)
        {
            CommandResult<ApplyResult> applied = await _Composition.Commands.RunAsync(SettingsCommands.Apply,
                new SettingsScopeParameters(scope),
                CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
            _LevelProblem = applied.IsOk
                ? null
                : applied.Error.Message;
        }
        else
        {
            _LevelProblem = set.Error.Message;
        }

        await _RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>Why the replay button is disabled, or null while it can replay.</summary>
    /// <param name="listed">How many changing commands the page lists.</param>
    /// <param name="texts">The texts of the window language.</param>
    /// <returns><see cref="SampleTexts.ReplayNeedsEntries"/> when the list is empty; null otherwise.</returns>
    internal static string? ReplayDisabledReason(int listed, SampleTexts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return listed < 1
            ? texts.ReplayNeedsEntries
            : null;
    }

    /// <summary>Writes the last <see cref="ReplayCount"/> listed commands as a journal file, oldest first, and replays
    /// it with
    /// <c>journal.replay</c>; the result, or where and why it stopped, shows.</summary>
    /// <returns>A task.</returns>
    /// <remarks>Security: the replay runs on behalf of this window (origin ui). Threat: an agent submits a command it
    /// may not run, the
    /// log keeps the refused entry, and a replay would run it with the person's rights. Mitigation: the list, and so
    /// the replay, holds
    /// only entries that ended ok, which their origin was allowed to run; secrets stay masked in the log, and the
    /// replay stops at a
    /// masked secret. Rejected: replaying every entry (the escalation above). Residual risk: a replay repeats changes
    /// the person sees
    /// listed above the button, nothing else.</remarks>
    private async Task _ReplayAsync()
    {
        if (_Commands.Count == 0)
        {
            return;
        }

        string folder = Path.Combine(_Composition.SettingsFolder, "developer");
        _ = Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "replay.jsonl");
        await WriteJournalAsync(path, [.. _Commands.Take(ReplayCount).Reverse()]).ConfigureAwait(true);
        CommandResult<ReplayResult> replayed = await _Composition.Commands.RunAsync(JournalCommands.Replay,
            new JournalReplayParameters(path),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        _ReplayText = !replayed.IsOk
            ? replayed.Error.Message
            : replayed.Value.StoppedError is { } stopped
                ? _T.Current.Replayed(replayed.Value.Replayed, replayed.Value.Total) + ": " + stopped.Message
                : _T.Current.Replayed(replayed.Value.Replayed, replayed.Value.Total);
        await _RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>Writes command log entries as journal lines (the format <c>journal.replay</c> reads): time, origin ui,
    /// target, name,
    /// no confirmation, and the logged parameters as they are.</summary>
    /// <param name="path">The file; replaced.</param>
    /// <param name="entries">The entries, oldest first.</param>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Sync: <c>CommandJournal.FormatLine</c> of NetworkInspector.BaseApp.Core (the members a replay reads). The
    /// parameters are
    /// written without a check: a logged text that is no JSON makes the replay stop at its line with the replay's own
    /// sentence.</remarks>
    internal static async Task WriteJournalAsync(string path, IReadOnlyList<CommandLogItem> entries)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(entries);
        await using FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        foreach (CommandLogItem entry in entries)
        {
            using (Utf8JsonWriter writer = new(stream))
            {
                writer.WriteStartObject();
                writer.WriteString("time", entry.Time);
                writer.WriteString("origin", "ui");
                writer.WriteString("target", entry.Target);
                writer.WriteString("name", entry.Name);
                writer.WriteBoolean("confirm", false);
                writer.WritePropertyName("parameters");
                writer.WriteRawValue(entry.ParametersJson, skipInputValidation: true);
                writer.WriteEndObject();
            }

            stream.WriteByte((byte)'\n');
        }
    }

    #endregion
}
