// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>Parameters of the confirm popup.</summary>
/// <param name="Title">The title.</param>
/// <param name="Statement">What confirming does.</param>
/// <param name="ConfirmLabel">The confirm button (also the answer's button name).</param>
/// <param name="CancelLabel">The cancel button.</param>
/// <param name="Destructive">Whether confirming removes or destroys something (the button is marked).</param>
public sealed record ConfirmParameters(string Title, string Statement, string ConfirmLabel, string CancelLabel,
    bool Destructive);

/// <summary>The answer of the confirm popup.</summary>
/// <param name="Confirmed">Whether the person confirmed.</param>
public sealed record ConfirmResult(bool Confirmed);

/// <summary>What the file browser chooses.</summary>
public enum FileBrowserMode : byte
{
    /// <summary>One or more existing files.</summary>
    Open,

    /// <summary>One file name in an existing folder.</summary>
    Save,

    /// <summary>One existing folder.</summary>
    Folder,
}

/// <summary>Parameters of the file browser.</summary>
/// <param name="Mode">What it chooses.</param>
/// <param name="StartFolder">The folder it starts in, or null for the person's documents folder.</param>
/// <param name="Filters">Simple patterns such as <c>*.json</c>; files match any; folders always show. Empty means all
/// files.</param>
/// <param name="MultiSelect">Whether Open may choose several files of one folder.</param>
/// <param name="SuggestedName">The name a Save starts with, or null.</param>
/// <param name="ForSetting">The key of the setting the chosen path goes to (for example <c>plugins.paths</c>), or null;
/// the head then
/// names it (<c>Choose a file for plugins.paths</c>, <c>Choose a folder for plugins.paths</c>). Shown as text, never as
/// markup.</param>
public sealed record FileBrowserParameters(FileBrowserMode Mode, string? StartFolder = null,
    IReadOnlyList<string>? Filters = null,
    bool MultiSelect = false, string? SuggestedName = null, string? ForSetting = null)
{
    /// <summary>Whether network paths follow <c>access.networkPaths</c> or are denied outright by the caller; defaults
    /// to <see cref="NetworkPermission.FollowSwitch"/>. An agent's value is ignored when opening through
    /// <c>ui.popup.open</c>.</summary>
    public NetworkPermission Network { get; init; } = NetworkPermission.FollowSwitch;
}

/// <summary>The answer of the file browser.</summary>
/// <param name="Paths">Full paths; one entry except an Open with MultiSelect, whose entries share one folder.</param>
public sealed record FileBrowserResult(IReadOnlyList<string> Paths);

/// <summary>The answer values of a popup that answers nothing but its button: on the wire <c>{}</c>.</summary>
public sealed record NoResult;

/// <summary>One kind of thing that closing the application affects, as the close question shows it: a card with the
/// count in words,
/// what happens, and the affected things by name.</summary>
/// <param name="Kind"><c>jobs</c>, <c>agents</c>, <c>windows</c>, or <c>closeLine</c> (one group of the close lines of
/// the application
/// and its plugins); the view marks the card with it.</param>
/// <param name="Count">How many things of the kind are affected; 1 or more.</param>
/// <param name="Title">The count in words, for example <c>1 running job</c>; the group name of a <c>closeLine</c> card.
/// Shown as text.</param>
/// <param name="Consequence">What closing does to them, for example <c>Cancelled when the application closes.</c>; the
/// line's text of a
/// <c>closeLine</c> card. Shown as text.</param>
/// <param name="Items">One entry per affected thing where the kind names them (a job, an agent client); empty
/// otherwise. Shown as
/// text.</param>
/// <remarks>The same facts as a section of <c>app.exit</c> (<c>CloseSection</c> of NetworkInspector.BaseApp, which the
/// core cannot
/// reference); the desktop close flow copies one into the other.
/// Sync: <c>DesktopCloseFlow</c> of NetworkInspector.BaseApp.
/// </remarks>
public sealed record CloseQuestionSection(string Kind, int Count, string Title, string Consequence,
    IReadOnlyList<string> Items);

/// <summary>The unapplied edits of one Settings tab, as the close question shows them: one line with a review
/// button.</summary>
/// <param name="Tab">The tab as <c>ui.navigate</c> takes it: <c>application</c>, <c>profile</c>, or an instance such as
/// <c>counter:1</c>; a review answer names it.</param>
/// <param name="TabName">The name the tab shows, for example <c>Profile</c> or <c>1 Front door</c>. Shown as
/// text.</param>
/// <param name="Count">How many values of the tab wait for Apply; 1 or more.</param>
/// <param name="FirstKey">The key of the first edited setting of the tab; the review searches for it.</param>
/// <remarks>
/// The same facts as <c>CloseLost</c> of <c>app.exit</c> in NetworkInspector.BaseApp. Sync: <c>DesktopCloseFlow</c> of
/// NetworkInspector.BaseApp.</remarks>
public sealed record CloseQuestionLost(string Tab, string TabName, int Count, string FirstKey);

/// <summary>Parameters of the close question of the desktop main window.</summary>
/// <param name="Title">The question, for example <c>Close Sample Application?</c>; the frame's title.</param>
/// <param name="Sections">One card per affected kind, in the order the question shows them; empty when nothing else is
/// affected.</param>
/// <param name="Lost">One line per Settings tab with unapplied edits, each with a review button; empty when nothing
/// would be lost.</param>
/// <param name="Saved">What is saved and restored at the next start, one entry each.</param>
/// <remarks>The view takes its headings and button labels from the base texts of its window; every value here is shown
/// as text, never
/// as markup.</remarks>
public sealed record CloseQuestionParameters(string Title, IReadOnlyList<CloseQuestionSection> Sections,
    IReadOnlyList<CloseQuestionLost> Lost,
    IReadOnlyList<string> Saved);

/// <summary>The answer values of the close question; the button says which answer it is
/// (<see cref="BasePopups.CloseButton"/>,
/// <see cref="BasePopups.KeepButton"/>, <see cref="BasePopups.ReviewButton"/>).</summary>
/// <param name="Tab">The tab to review (<see cref="CloseQuestionLost.Tab"/>) with
/// <see cref="BasePopups.ReviewButton"/>; null with the
/// other buttons. On the wire <c>{}</c> or <c>{"tab":"counter:1"}</c>.</param>
public sealed record CloseQuestionResult(string? Tab = null);

/// <summary>The popup types every application has.</summary>
/// <remarks>Immutable; thread-safe. The web package registers them with their views.</remarks>
public static class BasePopups
{
    /// <summary>The button name of a confirm answer (the shown label is the parameters' <c>ConfirmLabel</c>).</summary>
    public const string ConfirmButton = "Confirm";

    /// <summary>The button name of a file browser answer (the shown label follows the mode).</summary>
    public const string ChooseButton = "Choose";

    /// <summary>The button name of the answer of a popup whose one button is Close (the shown label is the base text
    /// <c>Close</c>), and of the close question's answer that closes the application (the shown label is the base text
    /// <c>CloseConfirm</c>).</summary>
    public const string CloseButton = "Close";

    /// <summary>The button name of the close question's answer that keeps the application open (the shown label is the
    /// base text
    /// <c>CloseKeepOpen</c>).</summary>
    public const string KeepButton = "Keep";

    /// <summary>The button name of the close question's answer that keeps the application open and shows one Settings
    /// tab (the shown
    /// label is the base text <c>ReviewTab</c>); the values name the tab.</summary>
    public const string ReviewButton = "Review";

    /// <summary><c>base.confirm</c>: a statement with a cancel and a confirm button.</summary>
    public static PopupType<ConfirmParameters, ConfirmResult> Confirm { get; } = new("base.confirm",
        LocalText.Of<BaseTexts>(static t => t.ConfirmTitle), BasePages.Owner, [ConfirmButton]);

    /// <summary><c>base.fileBrowser</c>: open files, save one file, or choose one folder; answers are checked by the
    /// file rules
    /// (existence, one folder, agent folders) with the answerer's origin.</summary>
    public static PopupType<FileBrowserParameters, FileBrowserResult> FileBrowser { get; } = new("base.fileBrowser",
        LocalText.Of<BaseTexts>(static t => t.FileBrowserTitle), BasePages.Owner, [ChooseButton]);

    /// <summary><c>base.closeQuestion</c>: the close question of the desktop main window, the one application-wide
    /// popup
    /// (<see cref="PopupService.TryAskToClose"/>): what closing affects, what would be lost with a review button per
    /// Settings tab, and
    /// what is kept; answered with Close, Keep, or Review and a tab.</summary>
    /// <remarks>The frame shows the parameters' own title; the type title names the popup in lists. An agent may open
    /// one through
    /// <c>ui.popup.open</c> like any popup; no flow waits for its answer then, so it ends nothing.</remarks>
    public static PopupType<CloseQuestionParameters, CloseQuestionResult> CloseQuestion { get; } = new("base.closeQuestion",
        LocalText.Of<BaseTexts>(static t => t.CloseQuestionTitle), BasePages.Owner, [CloseButton, KeepButton,
            ReviewButton],
        checkParameters: CheckCloseQuestion);

    /// <summary>The parameters check of <see cref="CloseQuestion"/>: every list and entry is present and every count is
    /// 1 or more, so
    /// the view never meets a missing list or reads "0 running jobs" as affected.</summary>
    /// <param name="parameters">The parameters after the strict read.</param>
    /// <returns>Null when the view can show them; else <c>InvalidParameters</c> naming the member.</returns>
    /// <remarks>Security: an agent can open the type through <c>ui.popup.open</c> with any parameters. Threat: a
    /// missing list or entry
    /// that breaks the view of every window. Mitigation: this check before the stack. Rejected: a check in the view
    /// only, which every
    /// window would repeat. Residual risk: none; texts are shown as text and the strict read bounds the size.</remarks>
    internal static CommandError? CheckCloseQuestion(CloseQuestionParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (string.IsNullOrEmpty(parameters.Title))
        {
            return _Refuse("The close question needs a title.", "title");
        }

        if (parameters.Sections is null || !parameters.Sections.All(_IsShowable))
        {
            return _Refuse("Each section of the close question needs a kind, a count of 1 or more, a title, a consequence, and items.", "sections");
        }

        if (parameters.Lost is null || !parameters.Lost.All(_IsShowable))
        {
            return _Refuse("Each lost entry of the close question needs a tab, its name, a count of 1 or more, and a first key.", "lost");
        }

        return parameters.Saved is null || parameters.Saved.Any(static entry => entry is null)
            ? _Refuse("The saved list of the close question needs its entries.", "saved")
            : null;
    }

    /// <summary>Whether the view can show a section: every member present, a count of 1 or more, no missing
    /// item.</summary>
    /// <param name="section">The section as read; null when the JSON held <c>null</c>.</param>
    /// <returns><see langword="true"/> when showable.</returns>
    private static bool _IsShowable(CloseQuestionSection? section) =>
        section is { Count: >= 1, Kind: not null, Title: not null, Consequence: not null, Items: not null }
        && section.Items.All(static item => item is not null);

    /// <summary>Whether the view can show a lost entry: a tab, its name, a count of 1 or more, and a first
    /// key.</summary>
    /// <param name="lost">The entry as read; null when the JSON held <c>null</c>.</param>
    /// <returns><see langword="true"/> when showable.</returns>
    private static bool _IsShowable(CloseQuestionLost? lost) => lost is { Count: >= 1, Tab
        .Length: > 0, TabName: not null, FirstKey: not null };

    /// <summary>A refusal of the close question's parameters.</summary>
    /// <param name="message">The sentence.</param>
    /// <param name="parameter">The member.</param>
    /// <returns>The error.</returns>
    private static CommandError _Refuse(string message, string parameter) => new(CommandErrorCode.InvalidParameters,
        message, parameter);
}

/// <summary>The checks of a file browser answer: shape, existence, and the agent folders.</summary>
/// <remarks>Pure apart from the file system reads; thread-safe.
/// <para>Security: the answer is untrusted (any agent can answer an open file browser). Threat — an agent chooses a
/// path outside the
/// folders the user allowed and lets the application read or write it. Mitigation — the paths must be fully qualified,
/// the shape
/// must match the mode, and every path passes <see cref="AgentFileAccess"/> with the answerer's origin (read for Open
/// and Folder,
/// write for Save). Residual risk — as <see cref="AgentFileAccess"/>.</para></remarks>
internal static class FileBrowserRules
{
    /// <summary>Checks an answer.</summary>
    /// <param name="parameters">The popup's parameters, or null when they cannot be read.</param>
    /// <param name="result">The answer.</param>
    /// <param name="origin">The answerer's origin.</param>
    /// <param name="files">The agent file rule.</param>
    /// <returns>The refusal, or null.</returns>
    internal static CommandError? Check(FileBrowserParameters? parameters, FileBrowserResult result,
        CommandOrigin origin, AgentFileAccess files)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(files);
        FileBrowserMode mode = parameters?.Mode ?? FileBrowserMode.Open;
        IReadOnlyList<string> paths = result.Paths ?? [];
        if (paths.Count == 0)
        {
            return _Refuse("Choose at least one path.");
        }

        if (paths.FirstOrDefault(static path => string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(
            path)) is { } relative)
        {
            return _Refuse(Invariant($"{AgentFileAccess.ClipPath(relative ?? string.Empty)} is no fully qualified path."));
        }

        if (paths.Count > 1 && (mode != FileBrowserMode.Open || parameters?.MultiSelect != true))
        {
            return _Refuse("This file browser takes one path.");
        }

        string? folder = Path.GetDirectoryName(Path.GetFullPath(paths[0]));
        if (paths.Any(path => !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), folder, StringComparison
            .OrdinalIgnoreCase)))
        {
            return _Refuse("The chosen files must lie in one folder.");
        }

        NetworkPermission permission = parameters?.Network ?? NetworkPermission.FollowSwitch;
        IFileProbe probe = files.Probe;
        foreach (string path in paths)
        {
            // Security: network check before any existence probe so a disallowed share is never contacted.
            if (!files.TryCheckNetworkAs(origin, path, permission, out string? networkRefusal))
            {
                return new CommandError(CommandErrorCode.NotAllowed, networkRefusal, "paths");
            }

            string clipped = AgentFileAccess.ClipPath(path);
            switch (mode)
            {
                case FileBrowserMode.Open when !probe.FileExists(path):
                    return _Refuse(Invariant($"{clipped} does not exist."));
                case FileBrowserMode.Save when Path.GetDirectoryName(path) is not { } parent || !probe.FolderExists(
                    parent):
                    return _Refuse(Invariant($"The folder of {clipped} does not exist."));
                case FileBrowserMode.Folder when !probe.FolderExists(path):
                    return _Refuse(Invariant($"{clipped} does not exist."));
                default:
                    break;
            }

            bool allowed = mode == FileBrowserMode.Save
                ? files.TryCheckWrite(path, origin, "paths", out CommandError? refused)
                : files.TryCheckRead(path, origin, "paths", out refused);
            if (!allowed)
            {
                return refused;
            }
        }

        return null;
    }

    /// <summary>A refusal naming <c>paths</c>.</summary>
    /// <param name="message">The sentence.</param>
    /// <returns>The error.</returns>
    private static CommandError _Refuse(string message) => new(CommandErrorCode.InvalidParameters, message, "paths");
}
