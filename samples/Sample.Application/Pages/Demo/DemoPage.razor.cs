// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Pages.Demo;

/// <summary>The sample's Demo page: one page with a section per base feature a person tries from the UI. Messages
/// creates an Info, a
/// Warning, an Error, an Error with an exception, and a burst of one hundred messages (<c>sample.messages.emit</c>);
/// Jobs starts a
/// counting job (<c>sample.job.count</c>), stops every running job of the sample (<c>jobs.cancel</c> each), starts a
/// job that fails
/// (<c>sample.job.fail</c>) and one with a status of 1,000,000 characters (<c>sample.job.longStatus</c>); Popups opens
/// three page
/// popups on top of each other on this page and the counter widget's rename popup on the dashboard. Every call runs
/// with origin ui, so
/// the Messages and Jobs pages, the status bar, and the command log show what an agent would see.</summary>
/// <remarks>Render mode: the shell's (Interactive Server). The texts of the messages are data of the command (English),
/// the buttons
/// are texts of the sample. The page opens popups and forgets them: each popup answers to its own type. Not
/// thread-safe: the renderer
/// calls it on its dispatcher.</remarks>
public partial class DemoPage
{
    #region Configuration and state

    /// <summary>One Info message.</summary>
    internal static readonly SampleMessagesEmitParameters Info = new("Info from the Messages demo", 1, Type: "info");

    /// <summary>One Warning message.</summary>
    internal static readonly SampleMessagesEmitParameters Warning = new("Warning from the Messages demo", 1, Type: "warning");

    /// <summary>One Error message.</summary>
    internal static readonly SampleMessagesEmitParameters Error = new("Error from the Messages demo", 1, Type: "error");

    /// <summary>One Error message with an exception.</summary>
    internal static readonly SampleMessagesEmitParameters ErrorWithException = new("Error with an exception from the Messages demo", 1,
        Type: "error", Exception: true);

    /// <summary>One hundred distinct Info messages.</summary>
    internal static readonly SampleMessagesEmitParameters Burst = new("Burst message", 100, Distinct: true);

    /// <summary>The counting job: 100 steps, one per 100 ms (about ten seconds, long enough to stop it).</summary>
    internal static readonly SampleCountParameters Count = new(100, 100);

    /// <summary>
    /// The sample's dashboard page. Sync: <c>SampleWidgets.Configure</c> (<c>Widgets.DashboardPageId</c>).
    /// </summary>
    private const string _Dashboard = "dashboard";

    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Options = new();

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The sample's popups and view state (the rename popup starts with the current title).</summary>
    [Inject]
    private SamplePopups _Popups { get; set; } = null!;

    /// <summary>The sample's texts in the window language.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the page.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The refusal of the last call of any section, or null.</summary>
    private string? _Problem;

    #endregion

    #region Messages

    /// <summary>Runs <c>sample.messages.emit</c> with origin ui and shows a refusal.</summary>
    /// <param name="parameters">The messages to create.</param>
    /// <returns>A task.</returns>
    private async Task _EmitAsync(SampleMessagesEmitParameters parameters)
    {
        CommandResult<Done> emitted = await _Composition.Commands.RunAsync(SampleExtraCommands.MessagesEmit, parameters,
            CommandOrigin.Ui, _Options,
            CancellationToken.None).ConfigureAwait(true);
        _Problem = emitted.IsOk
            ? null
            : emitted.Error.Message;
    }

    #endregion

    #region Jobs

    /// <summary>Starts the counting job.</summary>
    /// <returns>A task.</returns>
    private async Task _StartJobAsync() => _Show(await _Composition.Commands.RunAsync(SamplePopupCommands.JobCount,
        Count, CommandOrigin.Ui,
        _Options, CancellationToken.None).ConfigureAwait(true));

    /// <summary>Starts the job that fails after three steps.</summary>
    /// <returns>A task.</returns>
    private async Task _FailJobAsync() => _Show(await _Composition.Commands.RunAsync(SampleExtraCommands.JobFail, new(),
        CommandOrigin.Ui,
        _Options, CancellationToken.None).ConfigureAwait(true));

    /// <summary>Starts the job that reports a status of 1,000,000 characters for five seconds.</summary>
    /// <returns>A task.</returns>
    private async Task _LongStatusJobAsync() => _Show(await _Composition.Commands.RunAsync(SamplePopupCommands
        .JobLongStatus, new(),
        CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true));

    /// <summary>Asks every pending or running job of the sample to stop, one <c>jobs.cancel</c> each; the first refusal
    /// shows.</summary>
    /// <returns>A task.</returns>
    /// <remarks>The snapshot is read once: a job that starts meanwhile keeps running, as it would for an agent that
    /// read the list.</remarks>
    private async Task _StopAllAsync()
    {
        _Problem = null;
        foreach (JobSnapshot job in _Composition.Jobs.Read())
        {
            if (job.State is not (JobState.Pending or JobState.Running) || !string.Equals(job.Request.Owner, SampleOwner
                .Name, StringComparison.Ordinal))
            {
                continue;
            }

            CommandResult<JobItem> cancelled = await _Composition.Commands.RunAsync(JobCommands.Cancel,
                new JobIdParameters(job.Id.Value), CommandOrigin.Ui,
                _Options, CancellationToken.None).ConfigureAwait(true);
            if (!cancelled.IsOk)
            {
                _Problem ??= cancelled.Error.Message;
            }
        }
    }

    /// <summary>Keeps the refusal of a start, or clears it.</summary>
    /// <param name="started">The answer.</param>
    private void _Show(CommandResult<DemoStarted> started) => _Problem = started.IsOk
        ? null
        : started.Error.Message;

    #endregion

    #region Popups

    /// <summary>Opens three popups of three types in sequence on this page (the sample's rename popup, the base confirm
    /// popup, the base
    /// file browser; the top one's trail names all three); the first refusal stops the sequence and shows.</summary>
    /// <returns>A task.</returns>
    private async Task _OpenStackAsync()
    {
        SampleTexts t = _T.Current;
        ConfirmParameters confirm = new(t.StackConfirmTitle, t.StackConfirmStatement, t.StackConfirm, t.StackCancel,
            Destructive: false);
        (string Type, JsonElement Parameters)[] stack =
        [
            (SamplePopups.Rename.Id, JsonSerializer.SerializeToElement(new RenameParameters(_Popups.View.Value.Title),
                BaseJson.Options)),
            (BasePopups.Confirm.Id, JsonSerializer.SerializeToElement(confirm, BaseJson.Options)),
            (BasePopups.FileBrowser.Id, JsonSerializer.SerializeToElement(new FileBrowserParameters(FileBrowserMode
                .Open), BaseJson.Options)),
        ];
        _Problem = null;
        foreach ((string type, JsonElement parameters) in stack)
        {
            CommandResult<PopupOpened> opened = await _Composition.Commands.RunAsync(PopupCommands.Open,
                new PopupOpenParameters(type, parameters, Page: SamplePages.Demo.Id), CommandOrigin.Ui, _Options,
                    CancellationToken.None)
                .ConfigureAwait(true);
            if (!opened.IsOk)
            {
                _Problem = opened.Error.Message;
                return;
            }
        }
    }

    /// <summary>Opens the dashboard and the counter widget's rename popup on its first counter widget; without a
    /// counter widget the
    /// page says how to add one.</summary>
    /// <returns>A task.</returns>
    private async Task _OpenWidgetPopupAsync()
    {
        _Problem = null;
        CommandResult<DashboardReadResult> read = await _Composition.Commands.RunAsync(DashboardCommands.Read, new(),
            CommandOrigin.Ui,
            _Options, CancellationToken.None).ConfigureAwait(true);
        if (!read.IsOk)
        {
            _Problem = read.Error.Message;
            return;
        }

        DashboardItem? counter = read.Value.Widgets.FirstOrDefault(static item => item.Type == SampleWidgets.Counter
            .Id);
        if (counter is null)
        {
            _Problem = _T.Current.NoCounterWidget;
            return;
        }

        // The widget popup belongs to the dashboard page: navigate first, so the person sees it open.
        CommandResult<PageRef> shown = await _Composition.Commands.RunAsync(UiCommands.Navigate, new NavigateParameters(
            _Dashboard),
            CommandOrigin.Ui, _Options, CancellationToken.None).ConfigureAwait(true);
        if (!shown.IsOk)
        {
            _Problem = shown.Error.Message;
            return;
        }

        JsonElement parameters = JsonSerializer.SerializeToElement(new RenameParameters(counter.Title), BaseJson
            .Options);
        CommandResult<PopupOpened> opened = await _Composition.Commands.RunAsync(PopupCommands.Open,
            new PopupOpenParameters(SampleWidgets.Rename.Id, parameters, counter.Widget, _Dashboard), CommandOrigin.Ui,
                _Options,
            CancellationToken.None).ConfigureAwait(true);
        if (!opened.IsOk)
        {
            _Problem = opened.Error.Message;
        }
    }

    #endregion
}
