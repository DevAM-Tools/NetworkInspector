// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The close question of the desktop main window and of the Exit control at the foot of the page rail and the
/// drawer
/// (<see cref="PopupService.TryAskToClose"/>, the one application-wide popup): shows what closing affects, what would
/// be lost, and
/// what is kept; ends through <c>app.exit</c>, or keeps the run and opens the Settings tab a person wants to review.
/// Registered in
/// every mode, so the Exit control asks the same question in the browser as in the desktop window.</summary>
/// <remarks>One home of the close impact: <see cref="CloseReport"/> builds the question from the same read as the dry
/// run of
/// <c>app.exit</c>, so the person and an agent read the same counts; only the windows section differs (the windows
/// besides the asking
/// one here, every window for an agent). Plugin providers are bounded inside the report, so this flow cannot be held up
/// by a plugin.
/// Thread safety: stateless; runs on a pool thread, never inside a command handler (a handler that waited for a popup
/// answer would
/// block its queue).</remarks>
/// <param name="core">The composition.</param>
/// <param name="web">The registrations: the window count and the agent clients of the report.</param>
/// <param name="texts">The base texts.</param>
/// <seealso cref="CloseQuestionParameters"/>
internal sealed class DesktopCloseFlow(CoreComposition core, WebRegistrations web, ITexts<BaseTexts> texts)
{
    #region Question

    /// <summary>Asks; <see langword="true"/> when the person chose Close and <c>app.exit</c> was accepted. Keep open,
    /// Escape, a cancel,
    /// and Review answer <see langword="false"/>; Review then opens Settings on the reviewed tab in every
    /// window.</summary>
    /// <returns>The answer. A question the popup limit refuses still closes (with a Warning): the person asked to
    /// close.</returns>
    public async ValueTask<bool> ConfirmAsync()
    {
        // 1. What closing affects, read once for the person who closes this window: the windows section counts the
        // others.
        BaseTexts t = texts.Current;
        CloseReport report = await CloseReport.BuildAsync(core, web, t, askingWindow: true).ConfigureAwait(false);

        // 2. Ask the close question: the one application-wide popup, over every window (detached ones too), tied to no
        // page. A second
        //    close request while it is open waits for the same question.
        CloseQuestionParameters question = ToQuestion(t.CloseTitle(core.Identity.DisplayName), report);
        if (!core.Popups.TryAskToClose(question, out PopupHandle<CloseQuestionResult>? asked,
            out CommandError? refused))
        {
            // The popup limit is reached (agents flooded popups) or the open failed otherwise: the person asked to
            // close, so the
            // window closes with a Warning instead of trapping them.
            core.Messages.Emit(MessageType.Warning, "Desktop", Invariant($"Closed without the question: {refused.Value.Message}"));
            return await _ExitAsync().ConfigureAwait(false);
        }

        // 3. Act on the answer: Close ends through the one command every surface uses; Review keeps the run and opens
        // the tab.
        PopupOutcome<CloseQuestionResult> outcome = await asked.Result.ConfigureAwait(false);
        if (!outcome.Answered)
        {
            return false;
        }

        if (string.Equals(outcome.Button, BasePopups.CloseButton, StringComparison.Ordinal))
        {
            return await _ExitAsync().ConfigureAwait(false);
        }

        if (string.Equals(outcome.Button, BasePopups.ReviewButton, StringComparison.Ordinal))
        {
            await _ReviewAsync(outcome.Value?.Tab, report.Lost).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>The parameters of the close question from a report: its sections, lost edits, and saved list copied one
    /// to one.</summary>
    /// <param name="title">The question, for example <c>Close Sample Application?</c>.</param>
    /// <param name="report">The report.</param>
    /// <returns>The parameters.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Sync: <see cref="CloseSection"/> ↔ <see cref="CloseQuestionSection"/> and <see cref="CloseLost"/> ↔
    /// <see cref="CloseQuestionLost"/> (the core cannot reference the web package's records, so each member is copied
    /// here).</remarks>
    internal static CloseQuestionParameters ToQuestion(string title, CloseReport report)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(report);
        CloseQuestionSection[] sections = new CloseQuestionSection[report.Sections.Count];
        for (int index = 0; index < sections.Length; index++)
        {
            CloseSection section = report.Sections[index];
            sections[index] = new CloseQuestionSection(section.Kind, section.Count, section.Title, section.Consequence,
                section.Items);
        }

        CloseQuestionLost[] lost = new CloseQuestionLost[report.Lost.Count];
        for (int index = 0; index < lost.Length; index++)
        {
            CloseLost tab = report.Lost[index];
            lost[index] = new CloseQuestionLost(tab.Tab, tab.TabName, tab.Count, tab.FirstKey);
        }

        return new CloseQuestionParameters(title, sections, lost, report.Saved);
    }

    #endregion

    #region Answers

    /// <summary>Runs <c>app.exit</c> as the person (origin ui, confirmed).</summary>
    /// <returns>Whether the command was accepted.</returns>
    private async ValueTask<bool> _ExitAsync()
    {
        CommandResult<AppExitResult> exit = await core.Commands.RunAsync(AppExitCommand.Exit, new(), CommandOrigin.Ui,
            new CommandCallOptions(Confirm: true), CancellationToken.None).ConfigureAwait(false);
        return exit.IsOk;
    }

    /// <summary>The review answer: opens Settings on the tab in every window (<c>ui.navigate</c>, origin ui), with the
    /// tab's first edited
    /// key as the search when the question listed the tab, so the edit is in view.</summary>
    /// <param name="tab">The tab of the answer; null or empty opens Settings on its first tab.</param>
    /// <param name="lost">The lost edits the question showed; the first key of the tab comes from here.</param>
    /// <returns>A task.</returns>
    /// <remarks>A tab that no longer exists (its instance ended while the question was open) is refused by
    /// <c>ui.navigate</c>; Settings
    /// then opens on its first tab and the refusal's sentence (<c>There is no settings tab "counter:1".</c>) becomes
    /// one Warning, the
    /// link rule of Settings. A refused open of Settings itself becomes one Warning too; the run keeps running either
    /// way.</remarks>
    private async Task _ReviewAsync(string? tab, IReadOnlyList<CloseLost> lost)
    {
        // The first edited key of the tab as the question listed it; a tab the question did not list gets no search.
        string? search = null;
        foreach (CloseLost entry in lost)
        {
            if (string.Equals(entry.Tab, tab, StringComparison.Ordinal))
            {
                search = entry.FirstKey;
                break;
            }
        }

        // The tab first, with its first edited key as the search; an unknown tab falls back to the first tab with its
        // sentence.
        string? reviewed = string.IsNullOrEmpty(tab)
            ? null
            : tab;
        CommandResult<PageRef> opened = await _OpenSettingsAsync(reviewed, search).ConfigureAwait(false);
        if (!opened.IsOk && string.Equals(opened.Error.Parameter, "tab", StringComparison.Ordinal))
        {
            core.Messages.Emit(MessageType.Warning, "Desktop", opened.Error.Message);
            opened = await _OpenSettingsAsync(null, null).ConfigureAwait(false);
        }

        if (!opened.IsOk)
        {
            core.Messages.Emit(MessageType.Warning, "Desktop", Invariant($"The review could not open Settings: {opened.Error.Message}"));
        }
    }

    /// <summary>Runs <c>ui.navigate</c> to Settings as the person (origin ui), so every window follows.</summary>
    /// <param name="tab">The tab, or null for the first tab.</param>
    /// <param name="search">The search text, or null.</param>
    /// <returns>The command's answer.</returns>
    /// <remarks>Security: the tab comes from the answer of a popup any agent may answer. The page parameters are built
    /// as a JSON object,
    /// never by string concatenation, and <c>ui.navigate</c> checks the tab against the scopes; rejected: passing the
    /// answer through
    /// unchecked. Residual risk: none beyond what <c>ui.navigate</c> allows every agent.</remarks>
    private async Task<CommandResult<PageRef>> _OpenSettingsAsync(string? tab, string? search)
    {
        JsonObject parameters = [];
        if (tab is not null)
        {
            parameters["tab"] = tab;
        }

        if (search is not null)
        {
            parameters["search"] = search;
        }

        NavigateParameters navigate = new("settings", JsonSerializer.SerializeToElement(parameters, BaseJson.Options));
        return await core.Commands.RunAsync(UiCommands.Navigate, navigate, CommandOrigin.Ui, new(), CancellationToken
            .None)
            .ConfigureAwait(false);
    }

    #endregion
}
