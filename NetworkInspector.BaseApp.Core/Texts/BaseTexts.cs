// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Texts;

/// <summary>The English texts of the base: page titles, the shell, the license popup, and the base pages. Immutable;
/// thread-safe.</summary>
/// <remarks>
/// Every member has a German override in <see cref="BaseTextsGerman"/> (the coverage test checks it). Sync: the
/// reconnect
/// texts <see cref="Reconnecting"/> and <see cref="Ended"/> with the static notice of the web package.</remarks>
/// <seealso cref="BaseTextsGerman"/>
public class BaseTexts : TextSet
{
    #region Page titles

    /// <summary>The title of the start page.</summary>
    public virtual string WelcomeTitle => "Welcome";

    /// <summary>The title of the Settings page.</summary>
    public virtual string SettingsTitle => "Settings";

    /// <summary>The title of the Messages page.</summary>
    public virtual string MessagesTitle => "Messages";

    /// <summary>The title of the Jobs page.</summary>
    public virtual string JobsTitle => "Jobs";

    /// <summary>The title of the Commands page.</summary>
    public virtual string CommandsTitle => "Commands";

    /// <summary>The title of the Plugins page.</summary>
    public virtual string PluginsTitle => "Plugins";

    /// <summary>The title of the licenses: the name of the licenses part of About (the components) and of the links to
    /// it.</summary>
    public virtual string LicensesTitle => "Licenses";

    /// <summary>The title of the About page.</summary>
    public virtual string AboutTitle => "About";

    /// <summary>Short description of the Welcome page.</summary>
    public virtual string WelcomeDescription => "Overview and agent addresses of this application";

    /// <summary>Short description of the Settings page.</summary>
    public virtual string SettingsDescription => "Configure profile, application, and instance settings";

    /// <summary>Short description of the Messages page.</summary>
    public virtual string MessagesDescription => "View notices, warnings, and errors reported during this run";

    /// <summary>Short description of the Jobs page.</summary>
    public virtual string JobsDescription => "Monitor running and completed background jobs";

    /// <summary>Short description of the Commands page.</summary>
    public virtual string CommandsDescription => "Inspect the command catalog and journal of executed commands";

    /// <summary>Short description of the Plugins page.</summary>
    public virtual string PluginsDescription => "Inspect loaded, skipped, and failed plugins";

    /// <summary>Short description of the About page.</summary>
    public virtual string AboutDescription => "Program information, version, and third-party licenses";

    #endregion

    #region Shell frame

    /// <summary>The accessible name of the page rail and the drawer.</summary>
    public virtual string MainNavigation => "Main navigation";

    /// <summary>The scrim behind the drawer.</summary>
    public virtual string CloseMenu => "Close menu";

    /// <summary>The collapse button at the foot of the page rail.</summary>
    public virtual string CollapseMenu => "Collapse menu";

    /// <summary>The expand button of the collapsed page rail.</summary>
    public virtual string ExpandMenu => "Expand menu";

    /// <summary>The button at the end of a page's top row that holds the page tools that do not fit the row.</summary>
    public virtual string MoreTools => "More tools";

    /// <summary>The accessible name of the one app-menu button and its menu (in the rail, and on phones the button that
    /// opens the
    /// drawer).</summary>
    public virtual string AppMenu => "App menu";

    /// <summary>The app menu branch of the application's guides (left out without guides).</summary>
    public virtual string AppMenuHelp => "Help";

    /// <summary>Tooltip of the Help branch in the app menu.</summary>
    public virtual string AppMenuHelpTip => "Guides and reference pages for this application";

    /// <summary>The app menu branch with one entry per profile and Manage profiles.</summary>
    /// <remarks>Its own text, not <see cref="Profiles"/>: the German plural "Profile" reads like the English
    /// <see cref="ProfileTab"/>
    /// and would show an English-looking word in the German drawer.</remarks>
    public virtual string AppMenuProfiles => "Profiles";

    /// <summary>Tooltip of the Profiles branch in the app menu.</summary>
    public virtual string AppMenuProfilesTip => "Switch the active profile or manage profiles";

    /// <summary>Tooltip of the active profile entry in the app menu.</summary>
    /// <param name="name">The active profile name.</param>
    /// <returns>The tooltip.</returns>
    public virtual string AppMenuProfileActiveTip(string name) => Invariant($"Active profile: {name}");

    /// <summary>Tooltip of an inactive profile entry in the app menu.</summary>
    /// <param name="name">The profile name.</param>
    /// <returns>The tooltip.</returns>
    public virtual string AppMenuProfileSwitchTip(string name) => Invariant($"Switch to profile {name}");

    /// <summary>Tooltip of the Manage profiles entry in the app menu.</summary>
    public virtual string ManageProfilesTip => "Create, rename, copy, or delete profiles on Settings";

    /// <summary>Tooltip of the top-level Menu node in the phone drawer.</summary>
    public virtual string AppMenuDrawerTip => "Open the application menu";

    /// <summary>Tooltip description of the Exit control.</summary>
    public virtual string ExitDescription => "Ask for confirmation and close the application";

    /// <summary>The one node of the phone drawer that holds the app menu's top level, above the pages.</summary>
    public virtual string Menu => "Menu";

    /// <summary>The heading of the pages in the phone drawer, below the menu node.</summary>
    public virtual string Pages => "Pages";

    /// <summary>The word for ending the application, without the application's name (the Exit control names it:
    /// <see cref="ExitApplication"/>).</summary>
    public virtual string Exit => "Exit";

    /// <summary>The label of the Exit control at the foot of the page rail and the drawer (its tooltip while the rail
    /// is collapsed):
    /// it ends the application after the close question.</summary>
    /// <param name="name">The display name of the application.</param>
    /// <returns>For example <c>Exit Sample Application</c>.</returns>
    public virtual string ExitApplication(string name) => Invariant($"Exit {name}");

    /// <summary>A close button of a notice or popover.</summary>
    public virtual string Close => "Close";

    /// <summary>The accessible name of the status bar.</summary>
    public virtual string StatusBar => "Status bar";

    /// <summary>The accessible name of a context menu.</summary>
    public virtual string ContextMenu => "Actions";

    /// <summary>The note on its own line at the end of a tooltip whose text goes on past the tooltip's bound (600
    /// characters or 12
    /// lines).</summary>
    public virtual string TooltipContinues => "… the text continues.";

    #endregion

    #region License gate

    /// <summary>The title of the license popup.</summary>
    /// <param name="displayName">The application's display name.</param>
    /// <returns>The title.</returns>
    public virtual string LicensesOf(string displayName) => Invariant($"Licenses of {displayName}");

    /// <summary>The statement of the license popup: what to read and that acceptance comes before use; it promises no
    /// page before
    /// acceptance, because none opens.</summary>
    public virtual string LicenseStatement => "Read the licenses of this application and its components, then accept them to use it.";

    /// <summary>The accessible name of the license popup's scrolling list of entries.</summary>
    public virtual string LicenseList => "License list";

    /// <summary>The number of entries that starts the license popup's summary line
    /// (<c>312 entries · MIT 190 · …</c>).</summary>
    /// <param name="entries">The entries of the list, 0 or more.</param>
    /// <returns>The text, for example <c>1 entry</c> or <c>312 entries</c> (display counts: a space groups the
    /// thousands).</returns>
    public virtual string EntryCount(int entries) => entries == 1
        ? "1 entry"
        : Invariant($"{DisplayFormat.Count(entries)} entries");

    /// <summary>The accept button.</summary>
    public virtual string Accept => "Accept";

    /// <summary>The loading screen while plugins start.</summary>
    public virtual string StartingPlugins => "Starting plugins…";

    #endregion

    #region Connection and page notices

    /// <summary>The notice while the window reconnects.</summary>
    public virtual string Reconnecting => "Reconnecting…";

    /// <summary>The notice after the application ended.</summary>
    /// <param name="displayName">The application's display name.</param>
    /// <returns>The text.</returns>
    public virtual string Ended(string displayName) => Invariant($"{displayName} has ended.");

    /// <summary>The notice after the open page was removed.</summary>
    /// <param name="title">The page title.</param>
    /// <returns>The text.</returns>
    public virtual string PageRemoved(string title) => Invariant($"Page {title} was removed");

    /// <summary>The reason on the fault card of a page.</summary>
    /// <param name="title">The page title.</param>
    /// <returns>The text.</returns>
    public virtual string PageFault(string title) => Invariant($"The page {title} failed to show. The Messages page has the details.");

    /// <summary>Shown in a popup whose view failed; the popup stays open so it can be closed.</summary>
    /// <param name="title">The popup title.</param>
    /// <returns>The text.</returns>
    public virtual string PopupFault(string title) => Invariant($"The popup {title} failed to show. The Messages page has the details.");

    /// <summary>The retry button of the fault card.</summary>
    public virtual string TryAgain => "Try again";

    #endregion

    #region Base pages

    /// <summary>The toast after a copy.</summary>
    public virtual string Copied => "Copied";

    /// <summary>The toast when the browser refused the copy.</summary>
    public virtual string CopyRefused => "The browser refused to copy.";

    /// <summary>The copy button of the About page.</summary>
    public virtual string CopyProgramInfo => "Copy program information";

    /// <summary>The title of the agent card on Welcome.</summary>
    public virtual string AgentCardTitle => "For agents and scripts";

    /// <summary>The text of the agent card.</summary>
    /// <param name="displayName">The application's display name.</param>
    /// <returns>The text.</returns>
    public virtual string AgentCardText(string displayName) =>
        Invariant($"Agents and scripts work with {displayName} through these addresses; every action of this window is a command there.");

    /// <summary>The token line of the agent card while the token check is on.</summary>
    /// <param name="displayName">The application's display name.</param>
    /// <returns>The text.</returns>
    public virtual string TokenRequired(string displayName) =>
        Invariant($"An access token is required. {displayName} printed it on standard output when it started, and the Settings page shows it.");

    /// <summary>The address row of the agent card.</summary>
    public virtual string Address => "Address";

    /// <summary>The command line row of the agent card.</summary>
    public virtual string CommandLine => "Command line";

    /// <summary>The version row.</summary>
    public virtual string Version => "Version";

    /// <summary>The application name row.</summary>
    public virtual string ApplicationName => "Application";

    /// <summary>The display name row.</summary>
    public virtual string DisplayName => "Display name";

    /// <summary>The runtime row.</summary>
    public virtual string Runtime => "Runtime";

    /// <summary>The operating system row.</summary>
    public virtual string OperatingSystem => "Operating system";

    /// <summary>The start mode row.</summary>
    public virtual string StartMode => "Start mode";

    /// <summary>The license state row.</summary>
    public virtual string LicenseState => "License state";

    /// <summary>The license state of About's license row: the only state a window shows a page in (accepted for good or
    /// for this
    /// run alike).</summary>
    public virtual string Accepted => "Accepted";

    /// <summary>The plugin counts row.</summary>
    /// <param name="loaded">Loaded plugins.</param>
    /// <param name="failed">Failed plugins.</param>
    /// <param name="skipped">Skipped plugins.</param>
    /// <returns>The text.</returns>
    public virtual string PluginCounts(int loaded, int failed, int skipped) => Invariant($"{loaded} loaded · {failed} failed · {skipped} skipped");

    /// <summary>The summary of About's preview of the copied program information.</summary>
    public virtual string WhatIsCopied => "What is copied";

    /// <summary>The sentence next to About's preview: what the copied program information never holds.</summary>
    public virtual string NeverCopied => "Never copied: paths, user and machine names, tokens.";

    /// <summary>The title of About's card with the application's own license.</summary>
    /// <param name="license">The license expression, or <c>—</c> when the inventory names no application entry.</param>
    /// <returns>The title.</returns>
    public virtual string ApplicationLicense(string license) => Invariant($"License · {license}");

    /// <summary>The license of a plugin without inventory.</summary>
    public virtual string NotStated => "not stated";

    /// <summary>The license group of the application.</summary>
    public virtual string GroupApplication => "Application";

    /// <summary>The license group of the components.</summary>
    public virtual string GroupComponents => "Components";

    /// <summary>The license group of the runtime.</summary>
    public virtual string GroupRuntime => "Runtime";

    /// <summary>The license group of the bundled assets.</summary>
    public virtual string GroupAssets => "Assets";

    /// <summary>The license group of the plugins.</summary>
    public virtual string GroupPlugins => "Plugins";

    /// <summary>How many entries of the component list the filter text matches, shown while a text filters
    /// it.</summary>
    /// <param name="matching">The matching entries, 1 or more.</param>
    /// <param name="total">Every entry of the list, at least <paramref name="matching"/>.</param>
    /// <returns>The text, for example <c>3 of 312 entries match</c> (display counts: a space groups the
    /// thousands).</returns>
    public virtual string EntriesMatch(int matching, int total) => total == 1
        ? Invariant($"{DisplayFormat.Count(matching)} of 1 entry matches")
        : Invariant($"{DisplayFormat.Count(matching)} of {DisplayFormat.Count(total)} entries match");

    /// <summary>What the component list says while its filter text matches no entry.</summary>
    /// <param name="text">The filter text as typed (untrusted; the list renders the sentence as text).</param>
    /// <returns>The sentence, for example <c>No entry matches "zzz".</c></returns>
    public virtual string NoEntryMatches(string text) => "No entry matches \"" + text + "\".";

    #endregion

    #region Popups and forms

    /// <summary>The title of a confirm popup without its own.</summary>
    public virtual string ConfirmTitle => "Confirm";

    /// <summary>The accessible name of the trail that names the popups stacked on a page, bottom first.</summary>
    public virtual string PopupStack => "Popup stack";

    /// <summary>The title of the file browser.</summary>
    public virtual string FileBrowserTitle => "Choose a file";

    /// <summary>The title of a file browser that chooses a file (or a file name) for a setting.</summary>
    /// <param name="key">The setting key, shown as text.</param>
    /// <returns>The title, for example <c>Choose a file for plugins.paths</c>.</returns>
    public virtual string FileBrowserForSetting(string key) => "Choose a file for " + key;

    /// <summary>The title of a file browser that chooses a folder for a setting.</summary>
    /// <param name="key">The setting key, shown as text.</param>
    /// <returns>The title, for example <c>Choose a folder for plugins.paths</c>.</returns>
    public virtual string FolderBrowserForSetting(string key) => "Choose a folder for " + key;

    /// <summary>The line of a file browser whose type filter hides files of the shown folder.</summary>
    /// <param name="count">The hidden files, 1 or more.</param>
    /// <param name="filter">The active filter, for example <c>*.dll</c>.</param>
    /// <returns>The line, for example <c>3 files are hidden by the type filter *.dll</c> (singular for one).</returns>
    public virtual string FilesHiddenByFilter(long count, string filter) => count == 1
        ? "1 file is hidden by the type filter " + filter
        : Invariant($"{DisplayFormat.Count(count)} files are hidden by the type filter {filter}");

    /// <summary>A cancel button.</summary>
    public virtual string Cancel => "Cancel";

    /// <summary>An OK button.</summary>
    public virtual string Ok => "OK";

    /// <summary>The Open button of the file browser.</summary>
    public virtual string Open => "Open";

    /// <summary>The Save button of the file browser.</summary>
    public virtual string Save => "Save";

    /// <summary>The button of the file browser in folder mode.</summary>
    public virtual string ChooseFolder => "Choose folder";

    /// <summary>The button to the parent folder.</summary>
    public virtual string Up => "Up one folder";

    /// <summary>Why the Up button of the file browser is disabled at the top-most level.</summary>
    public virtual string AlreadyAtTopLevel => "Already at the top level";

    /// <summary>Why the Choose button of the file browser is disabled in Open mode when no file is selected.</summary>
    public virtual string SelectFileFirst => "Select a file first";

    /// <summary>Why the Save button of the file browser is disabled when the file name is empty.</summary>
    public virtual string EnterFileNameFirst => "Enter a file name first";

    /// <summary>The Windows drives view title and header switcher option.</summary>
    public virtual string Drives => "Drives";

    /// <summary>The accessible label of the header drive switcher.</summary>
    public virtual string DriveSwitcherLabel => "Drive";

    /// <summary>The path input placeholder while the drives view is shown.</summary>
    public virtual string DrivesPlaceholder => "Drives — type a full path";

    /// <summary>Shown in the drives view when zero drives are permitted.</summary>
    public virtual string NoDrivesPermitted => "No drives are available.";

    /// <summary>Non-blocking note shown when startup drive enumeration fails or times out.</summary>
    public virtual string DrivesLoadFailed => "Drives could not be loaded; you can still browse by typing a path.";

    /// <summary>Why the drive switcher is disabled when startup drive enumeration failed.</summary>
    public virtual string DrivesUnavailable => "Drives are not available";

    /// <summary>Why the Choose button is disabled while the drives view is shown.</summary>
    public virtual string ChooseDisabledInDrivesView => "Open a drive first";

    /// <summary>Why the type filter is disabled while the drives view is shown.</summary>
    public virtual string FilterDisabledInDrivesView => "Filter applies inside a folder";

    /// <summary>Status text shown beside the busy pulse while a drive or folder load is in flight.</summary>
    public virtual string LoadingFolder => "Loading…";

    /// <summary>Why the Choose button is disabled while a drive or folder load is in flight.</summary>
    public virtual string WaitForLoadToFinish => "Wait for the current load to finish";

    /// <summary>Drive kind label for a fixed local disk.</summary>
    public virtual string DriveKindFixed => "Fixed";

    /// <summary>Drive kind label for removable media.</summary>
    public virtual string DriveKindRemovable => "Removable";

    /// <summary>Drive kind label for a mapped network drive.</summary>
    public virtual string DriveKindNetwork => "Network";

    /// <summary>Drive kind label for an optical drive.</summary>
    public virtual string DriveKindCdRom => "CD-ROM";

    /// <summary>Drive kind label for a RAM disk.</summary>
    public virtual string DriveKindRam => "RAM";

    /// <summary>Drive kind label for an unknown drive type.</summary>
    public virtual string DriveKindUnknown => "Unknown";

    /// <summary>Why a file row is disabled while the file browser is in Folder mode.</summary>
    public virtual string FileNotSelectableInFolderMode => "Only folders can be selected here";

    /// <summary>Accessible label of a multi-select row checkbox.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>The label.</returns>
    public virtual string SelectItem(string name) => Invariant($"Select {name}");

    /// <summary>Note shown when a multi-pick into a path list added new entries and skipped existing
    /// duplicates.</summary>
    /// <param name="count">Number of skipped duplicates (1 or more).</param>
    /// <returns>The note sentence.</returns>
    public virtual string SkippedDuplicatePaths(int count) => count == 1
        ? "1 duplicate path was already in the list and skipped."
        : Invariant($"{DisplayFormat.Count(count)} duplicate paths were already in the list and skipped.");

    /// <summary>The filter entry that shows every file.</summary>
    public virtual string AllFiles => "All files";

    /// <summary>The problem of a typed path that does not exist.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The sentence.</returns>
    public virtual string PathMissing(string path) => Invariant($"{path} does not exist.");

    /// <summary>The file name field of a save.</summary>
    public virtual string FileName => "File name";

    /// <summary>The path field.</summary>
    public virtual string Folder => "Folder";

    /// <summary>The button that adds a file path to a list.</summary>
    public virtual string FileButton => "File…";

    /// <summary>The button that adds a folder path to a list.</summary>
    public virtual string FolderButton => "Folder…";

    /// <summary>The tooltip of the button that adds a file path to a list.</summary>
    public virtual string AddFileTip => "Add a file";

    /// <summary>The tooltip of the button that adds a folder path to a list.</summary>
    public virtual string AddFolderTip => "Add a folder";

    /// <summary>The tooltip of the button that chooses an existing file for a single path setting.</summary>
    public virtual string ChooseFileTip => "Choose a file";

    /// <summary>The tooltip of the button that chooses a folder for a single path setting.</summary>
    public virtual string ChooseFolderTip => "Choose a folder";

    /// <summary>The tooltip of the button that chooses a new file to save for a single path setting.</summary>
    public virtual string ChooseNewFileTip => "Choose where to save";

    /// <summary>The placeholder of the add field of a path list.</summary>
    public virtual string PathPlaceholder => "Type a path or choose one";

    /// <summary>The button that adds an entry to a list.</summary>
    public virtual string Add => "Add";

    /// <summary>Why the Add button of a list editor is disabled when the input is empty.</summary>
    public virtual string EnterValueFirst => "Enter a value first";

    /// <summary>Moves a list entry up.</summary>
    public virtual string MoveUp => "Move up";

    /// <summary>Moves a list entry down.</summary>
    public virtual string MoveDown => "Move down";

    /// <summary>Why Move up of the first list entry is disabled.</summary>
    public virtual string AlreadyFirstEntry => "Already the first entry";

    /// <summary>Why Move down of the last list entry is disabled.</summary>
    public virtual string AlreadyLastEntry => "Already the last entry";

    /// <summary>Removes a list entry.</summary>
    public virtual string Remove => "Remove";

    /// <summary>The problem of an entry that is in the list already.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The sentence.</returns>
    public virtual string DuplicateEntry(string entry) => Invariant($"{entry} is in the list already.");

    /// <summary>The problem of a relative path in a path list.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The sentence.</returns>
    public virtual string RelativePath(string entry) => Invariant($"{entry} is no fully qualified path.");

    /// <summary>The title of the discard confirmation of a form.</summary>
    public virtual string DiscardChanges => "Discard changes?";

    /// <summary>The statement of the discard confirmation.</summary>
    public virtual string DiscardStatement => "The values you changed in this form are lost.";

    /// <summary>The discard button.</summary>
    public virtual string Discard => "Discard";

    /// <summary>The button that keeps the form open.</summary>
    public virtual string KeepEditing => "Keep editing";

    /// <summary>The hidden description of a destructive button.</summary>
    public virtual string DestructiveAction => "This cannot be undone.";

    /// <summary>A switch that is on.</summary>
    public virtual string On => "On";

    /// <summary>A switch that is off.</summary>
    public virtual string Off => "Off";

    #endregion

    #region Lists and clipboard

    /// <summary>Shown by a list without rows.</summary>
    public virtual string ListEmpty => "No rows";

    /// <summary>The accessible name of a row that is still read.</summary>
    public virtual string ListLoading => "Loading row";

    /// <summary>Shown on the rows of a range the source failed to read; <paramref name="reason"/> is the source's
    /// message.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The sentence.</returns>
    public virtual string ListReadFailed(string reason) => Invariant($"Could not read rows: {reason}");

    /// <summary>The button that reads a failed row again.</summary>
    public virtual string ListRetry => "Retry";

    /// <summary>The label of the go-to input.</summary>
    public virtual string ListGoTo => "Go to row";

    /// <summary>The problem of a go-to number outside the list.</summary>
    /// <param name="count">The rows of the list.</param>
    /// <returns>The sentence.</returns>
    public virtual string ListGoToRange(long count) => Invariant($"Enter a row from 1 to {count:N0}.");

    /// <summary>The selection count of a list.</summary>
    /// <param name="count">The selected rows.</param>
    /// <returns>The text.</returns>
    public virtual string ListSelected(long count) => Invariant($"{count:N0} selected");

    /// <summary>The note of a list whose selected rows left it in a refresh: their items were gone or never read, so
    /// the list could
    /// not find them again.</summary>
    /// <param name="count">The selected rows that left, at least 1.</param>
    /// <returns>The note, for example <c>3 selected rows left the list</c> (singular for one).</returns>
    public virtual string ListSelectionLeft(long count) => count == 1
        ? "1 selected row left the list"
        : Invariant($"{count:N0} selected rows left the list");

    /// <summary>The position of the keyboard row for assistive technology (1-based).</summary>
    /// <param name="row">The 1-based row.</param>
    /// <param name="count">The rows of the list.</param>
    /// <returns>The text.</returns>
    public virtual string ListRowOf(long row, long count) => Invariant($"Row {row:N0} of {count:N0}");

    /// <summary>The copy entry of a row menu.</summary>
    public virtual string Copy => "Copy";

    /// <summary>The entry of the row menu's Copy submenu that copies the text of the selected rows.</summary>
    public virtual string CopyTextEntry => "Text";

    /// <summary>The header line of a row menu.</summary>
    /// <param name="row">The 1-based row number.</param>
    /// <returns>The text.</returns>
    public virtual string RowHeader(long row) => Invariant($"Row {row:N0}");

    /// <summary>The detail of a copy entry: how many characters it copies.</summary>
    /// <param name="count">The characters (UTF-16 code units).</param>
    /// <returns>The text.</returns>
    public virtual string CharacterCount(long count) => Invariant($"{count:N0} ch");

    /// <summary>The detail of a copy entry: how many rows it copies.</summary>
    /// <param name="count">The rows, 2 or more.</param>
    /// <returns>The text.</returns>
    public virtual string RowCount(long count) => Invariant($"{count:N0} rows");

    /// <summary>The toast after an action ran whose result names nothing of its own.</summary>
    /// <param name="action">The action's label.</param>
    /// <returns>The sentence.</returns>
    public virtual string ActionDone(string action) => Invariant($"{action}: done");

    /// <summary>The accessible name of the More button of a card, which opens the row menu.</summary>
    public virtual string MoreActions => "More";

    /// <summary>The tooltip of the More button of a card.</summary>
    public virtual string MoreActionsTip => "More actions";

    /// <summary>The toast after a list copy: the singular for one row, the plural otherwise.</summary>
    /// <param name="count">The copied rows.</param>
    /// <returns>The sentence (<c>Copied 1 row.</c>, <c>Copied 2 rows.</c>).</returns>
    public virtual string ListCopied(long count) => count == 1
        ? "Copied 1 row."
        : Invariant($"Copied {count:N0} rows.");

    /// <summary>The toast when the browser refused a clipboard write.</summary>
    public virtual string ClipboardWriteFailed => "The browser refused to write the clipboard.";

    /// <summary>The paste button.</summary>
    public virtual string Paste => "Paste";

    /// <summary>Shown when a clipboard read did not come from a click on the paste button.</summary>
    public virtual string PasteNeedsUserAction => "The clipboard is read only when you click Paste.";

    /// <summary>Shown when the browser refused a clipboard read or the read failed.</summary>
    public virtual string ClipboardReadFailed => "The browser refused to read the clipboard.";

    /// <summary>Shown when a paste finds no text on the clipboard: nothing is pasted.</summary>
    public virtual string ClipboardEmpty => "The clipboard holds no text.";

    /// <summary>Shown when the pasted bytes are not valid UTF-8 text.</summary>
    public virtual string PasteInvalidText => "The clipboard text is not valid UTF-8.";

    /// <summary>The accessible name of a column's resize handle.</summary>
    /// <param name="title">The column title.</param>
    /// <returns>The name.</returns>
    public virtual string ListColumnWidth(string title) => Invariant($"Width of {title}");

    /// <summary>The label of the sort choice in card form.</summary>
    public virtual string ListSortBy => "Sort by";

    /// <summary>The direction button for ascending.</summary>
    public virtual string ListSortAscending => "Ascending";

    /// <summary>The direction button for descending.</summary>
    public virtual string ListSortDescending => "Descending";

    /// <summary>The accessible name and tooltip of an entry's expand button while the entry is collapsed.</summary>
    public virtual string EntryShowDetails => "Show details";

    /// <summary>The accessible name and tooltip of an entry's expand button while the entry is expanded.</summary>
    public virtual string EntryHideDetails => "Hide details";

    /// <summary>The state word of an entry whose owner could not build it.</summary>
    public virtual string EntryFailedWord => "failed";

    /// <summary>The main line of an entry whose owner could not build it (the Error on Messages names the
    /// reason).</summary>
    public virtual string EntryFailed => "This entry could not be shown.";

    /// <summary>The placeholder and accessible name of the filter field of an entry list (the filter bar's text box and
    /// the Licenses
    /// filter).</summary>
    public virtual string FilterPlaceholder => "Filter";

    /// <summary>The accessible name and tooltip of the filter's mode button: it names the mode in use.</summary>
    /// <param name="mode">The mode's word in the window language (<see cref="FilterContains"/>, …).</param>
    /// <returns>The text, for example <c>Filter mode: Contains</c>.</returns>
    public virtual string FilterMode(string mode) => Invariant($"Filter mode: {mode}");

    /// <summary>The accessible name of the menu of the filter modes.</summary>
    public virtual string FilterModes => "Filter modes";

    /// <summary>The filter mode that keeps an entry whose shown text holds the filter text anywhere (the
    /// default).</summary>
    public virtual string FilterContains => "Contains";

    /// <summary>The filter mode that keeps an entry whose shown text begins with the filter text.</summary>
    public virtual string FilterStartsWith => "Starts with";

    /// <summary>The filter mode that keeps an entry whose shown text ends with the filter text.</summary>
    public virtual string FilterEndsWith => "Ends with";

    /// <summary>The filter mode that reads the filter text as a regular expression.</summary>
    public virtual string FilterPattern => "Pattern";

    /// <summary>The tooltip of the Pattern mode: what the text is and that case does not count.</summary>
    public virtual string FilterPatternTip => "A regular expression; case is ignored";

    /// <summary>The accessible name of the filter bar's clear tool (and of the Licenses filter's clear tool).</summary>
    public virtual string NarrowClear => "Clear filter";

    /// <summary>The tooltip of the filter bar's clear tool while something is filtered.</summary>
    public virtual string NarrowClearTip => "Show every entry again";

    /// <summary>The reason of the disabled clear tool while nothing is filtered.</summary>
    public virtual string NothingNarrowed => "Nothing is filtered";

    /// <summary>How many entries the filter hides, shown while something is filtered.</summary>
    /// <param name="count">The hidden entries, 0 or more.</param>
    /// <returns>The text, for example <c>6 hidden</c> (the display count: a space groups the thousands).</returns>
    public virtual string Hidden(long count) => Invariant($"{DisplayFormat.Count(count)} hidden");

    /// <summary>The filter bar's accessible name and its tool that shows the folded bar on a phone.</summary>
    public virtual string NarrowTool => "Filter";

    /// <summary>What a filtered list says while the filter hides every entry.</summary>
    /// <param name="entries">The list's entries in a word of the window language, plural, as in a sentence
    /// (<c>messages</c>).</param>
    /// <returns>The sentence, for example <c>No messages match; clear the filter to see all.</c></returns>
    public virtual string NoMatch(string entries) => Invariant($"No {entries} match; clear the filter to see all.");

    /// <summary>The line after a chip group of the filter bar that shows only its first chips (the bar's chip
    /// cap).</summary>
    /// <param name="count">The chips not shown, 1 or more.</param>
    /// <returns>The line, for example <c>12 more — filter to reach them</c> (the display count: a space groups the
    /// thousands).</returns>
    public virtual string MoreChoices(int count) => count == 1
        ? "1 more — filter to reach it"
        : Invariant($"{DisplayFormat.Count(count)} more — filter to reach them");

    #endregion

    #region Settings page and profiles

    /// <summary>The accessible name of the scope tabs.</summary>
    public virtual string SettingsScopes => "Setting scopes";

    /// <summary>The Application tab.</summary>
    public virtual string ApplicationTab => "Application";

    /// <summary>The Profile tab.</summary>
    public virtual string ProfileTab => "Profile";

    /// <summary>Tooltip of the Profile tab on Settings, naming the active profile.</summary>
    /// <param name="activeProfile">The active profile name.</param>
    /// <returns>The tooltip.</returns>
    public virtual string ProfileScopeTip(string activeProfile) =>
        Invariant($"Values apply to the active profile ({activeProfile}).");

    /// <summary>Tooltip of the Application tab on Settings.</summary>
    public virtual string ApplicationScopeTip => "Values apply to every profile of this application.";

    /// <summary>Scope line added to an instance tab's tooltip on Settings.</summary>
    public virtual string InstanceScopeTip => "Values apply to this instance only.";

    /// <summary>The name of the dark theme in the theme choice of the Settings page.</summary>
    /// <remarks>
    /// Sync: the theme name <c>dark</c> of <c>BaseSettings</c>; <c>settings.read</c> carries the English text as the
    /// row's
    /// choice label.</remarks>
    public virtual string ThemeDark => "Dark";

    /// <summary>The name of the light theme in the theme choice of the Settings page.</summary>
    /// <remarks>
    /// Sync: the theme name <c>light</c> of <c>BaseSettings</c>; <c>settings.read</c> carries the English text as the
    /// row's
    /// choice label.</remarks>
    public virtual string ThemeLight => "Light";

    /// <summary>The label of the settings search.</summary>
    public virtual string SearchSettings => "Search settings";

    /// <summary>The placeholder of the settings search.</summary>
    public virtual string SearchPlaceholder => "Name, description, or key";

    /// <summary>Opens every group.</summary>
    public virtual string ExpandAll => "Expand all";

    /// <summary>Why Expand all on Settings is disabled when every group is open.</summary>
    public virtual string AllGroupsExpanded => "All groups are already expanded";

    /// <summary>Closes every group.</summary>
    public virtual string CollapseAll => "Collapse all";

    /// <summary>Why Collapse all on Settings is disabled when every group is closed.</summary>
    public virtual string AllGroupsCollapsed => "All groups are already collapsed";

    /// <summary>Why Expand all and Collapse all on Settings are disabled when no groups are shown.</summary>
    public virtual string NoGroupsToToggle => "No groups to expand or collapse";

    /// <summary>The group of the limits.</summary>
    public virtual string Limits => "Limits";

    /// <summary>The edited count of a group.</summary>
    /// <param name="count">The edited rows.</param>
    /// <returns>The text.</returns>
    public virtual string Edited(int count) => Invariant($"{count} edited");

    /// <summary>The edited count of the shown tab.</summary>
    /// <param name="count">The edited rows.</param>
    /// <returns>The text.</returns>
    public virtual string EditedInTab(int count) => Invariant($"{count} edited in this tab");

    /// <summary>Why Apply and Discard are disabled.</summary>
    public virtual string NothingEdited => "Nothing edited in this tab";

    /// <summary>The Apply button.</summary>
    public virtual string Apply => "Apply";

    /// <summary>The Restore default button.</summary>
    public virtual string RestoreDefault => "Restore default";

    /// <summary>Why Restore default is disabled.</summary>
    public virtual string AlreadyDefault => "The value is the default";

    /// <summary>The chip of an edited row.</summary>
    public virtual string StateEdited => "edited";

    /// <summary>The chip of a refused row.</summary>
    public virtual string StateInvalid => "invalid";

    /// <summary>The chip of a row that waits for a reset.</summary>
    public virtual string StateWaitingForReset => "waiting for reset";

    /// <summary>The chip of a row that waits for a restart.</summary>
    public virtual string StateWaitingForRestart => "waiting for restart";

    /// <summary>The chip of a row set by <c>--set</c>.</summary>
    public virtual string StateSetForThisRun => "set for this run";

    /// <summary>The range label of a limit.</summary>
    public virtual string Range => "Range";

    /// <summary>The default label of a limit.</summary>
    public virtual string Default => "Default";

    /// <summary>The scope label of a limit.</summary>
    public virtual string Scope => "Scope";

    /// <summary>The label of a limit's off effect.</summary>
    public virtual string OffEffect => "When off";

    /// <summary>The hint under the settings search while no search is typed: how many groups the tab shows.</summary>
    /// <param name="groups">The groups shown, 0 or more.</param>
    /// <returns>The text, for example <c>3 groups</c> (singular for one).</returns>
    public virtual string SettingsGroupsHint(int groups) => groups == 1
        ? "1 group"
        : Invariant($"{DisplayFormat.Count(groups)} groups");

    /// <summary>The hint under the settings search while a search is typed: the matching settings and the groups they
    /// are in.</summary>
    /// <param name="hits">The matching settings, 0 or more.</param>
    /// <param name="groups">The groups that hold them, 0 or more.</param>
    /// <returns>The text, for example <c>4 hits in 2 groups</c> (singular for one).</returns>
    public virtual string SettingsHitsHint(int hits, int groups)
    {
        string hitText = hits == 1
            ? "1 hit"
            : Invariant($"{DisplayFormat.Count(hits)} hits");
        string groupText = groups == 1
            ? "1 group"
            : Invariant($"{DisplayFormat.Count(groups)} groups");
        return hitText + " in " + groupText;
    }

    /// <summary>The sentence of a settings search without a hit.</summary>
    /// <param name="search">The search as typed; the page shows it as text, never as markup.</param>
    /// <returns>The sentence, for example <c>No setting matches "zzz".</c></returns>
    public virtual string NoSettingMatches(string search) => "No setting matches \"" + search + "\".";

    /// <summary>The sentence of a link to Settings whose tab no scope has now; the page shows the first tab (Profile)
    /// under it.</summary>
    /// <param name="tab">The tab text of the link, already cut for display; the page shows it as text, never as
    /// markup.</param>
    /// <returns>The sentence, for example <c>There is no settings tab "nope".</c></returns>
    /// <remarks>
    /// Sync: <c>PageRegistry.UnknownSettingsTab</c> (the same English sentence in the refusal of <c>ui.navigate</c>).
    /// </remarks>
    public virtual string NoSettingsTab(string tab) => "There is no settings tab \"" + tab + "\".";

    /// <summary>The sentence of a link to Settings whose group the shown tab does not have; the page closes every
    /// group.</summary>
    /// <param name="group">The group text of the link, already cut for display; the page shows it as text, never as
    /// markup.</param>
    /// <returns>The sentence, for example <c>There is no settings group "nothing".</c></returns>
    public virtual string NoSettingsGroup(string group) => "There is no settings group \"" + group + "\".";

    /// <summary>The count on a settings group head.</summary>
    /// <param name="count">The settings the group shows, 1 or more.</param>
    /// <returns>The text, for example <c>3 settings</c> (singular for one).</returns>
    public virtual string SettingCount(int count) => count == 1
        ? "1 setting"
        : Invariant($"{DisplayFormat.Count(count)} settings");

    /// <summary>The default line of a setting's tooltip.</summary>
    /// <param name="value">The default in its display form.</param>
    /// <returns>The line, for example <c>Default: 0</c>.</returns>
    public virtual string DefaultIs(string value) => "Default: " + value;

    /// <summary>The range line of a setting's tooltip.</summary>
    /// <param name="min">The smallest accepted value in its display form.</param>
    /// <param name="max">The largest accepted value in its display form.</param>
    /// <returns>The line, for example <c>Range: 0 to 1 000 000</c>.</returns>
    public virtual string RangeIs(string min, string max) => "Range: " + min + " to " + max;

    /// <summary>The note under the UI scale choice while this window shows a smaller scale than the profile holds,
    /// because the
    /// window is too narrow for the chosen one: a template the window's script fills, <c>{0}</c> with the shown scale
    /// and
    /// <c>{1}</c> with the chosen one (each like <c>120 %</c>).</summary>
    /// <remarks>A template, not a method: the window knows its width and the shown scale only in the browser, and the
    /// scale changes
    /// with every resize without a round trip.
    /// Sync: <c>fillScaleNotes</c> in NetworkInspector.BaseApp/wwwroot/shell.js (the
    /// placeholders) and the note of NetworkInspector.BaseApp/Components/Shared/SettingEditor.razor.</remarks>
    public virtual string ScaleShownNote => "This window shows {0} because it is too narrow for {1}.";

    /// <summary>The refusal line of a typed value: the refusal and what Apply does with the row.</summary>
    /// <param name="problem">The refusal sentence, ending with a period.</param>
    /// <returns>The line, for example
    /// <c>… is refused: a whole number from 0 to 1000000. Apply keeps the old value.</c></returns>
    public virtual string RefusedApplyKeeps(string problem) => problem + " Apply keeps the old value.";

    /// <summary>The tooltip of a tab's edit mark: how many values of its scope wait for Apply.</summary>
    /// <param name="count">The waiting values, 1 or more.</param>
    /// <returns>The text, for example <c>2 edits waiting for Apply</c> (singular for one).</returns>
    public virtual string TabEdits(int count) => count == 1
        ? "1 edit waiting for Apply"
        : Invariant($"{DisplayFormat.Count(count)} edits waiting for Apply");

    /// <summary>The title of the sub-group of the base's own limits in the Limits group.</summary>
    public virtual string BaseOwner => "Base";

    /// <summary>The window notice after Apply for the values that take effect only after a restart.</summary>
    /// <param name="keys">The setting keys, comma-separated.</param>
    /// <returns>The sentence, for example <c>plugins.paths take effect after a restart.</c></returns>
    public virtual string TakeEffectAfterRestart(string keys) => Invariant($"{keys} take effect after a restart.");

    /// <summary>The window notice after Apply for the values of an instance that take effect only after a reset of that
    /// instance.</summary>
    /// <param name="keys">The setting keys, comma-separated.</param>
    /// <param name="instance">The instance as kind and instance, for example <c>counter 1</c>.</param>
    /// <returns>The sentence, for example
    /// <c>sample.counter.resetValue take effect after a reset of counter 1.</c></returns>
    public virtual string TakeEffectAfterReset(string keys, string instance) => Invariant($"{keys} take effect after a reset of {instance}.");

    /// <summary>The window notice after Apply for values of the application or the profile that wait for a reset: no
    /// instance
    /// exists to name, so the notice names the values only.</summary>
    /// <param name="keys">The setting keys, comma-separated.</param>
    /// <returns>The sentence, for example <c>reassembly.maxSegments take effect at their next reset.</c></returns>
    public virtual string TakeEffectAtNextReset(string keys) => Invariant($"{keys} take effect at their next reset.");

    /// <summary>The action of a reset notice: runs the reset the instance's kind declares.</summary>
    /// <param name="instance">The instance as kind and instance, for example <c>counter 1</c>.</param>
    /// <returns>The button text, for example <c>Reset counter 1</c>.</returns>
    public virtual string ResetInstance(string instance) => "Reset " + instance;

    /// <summary>The mark of a setting row whose value takes effect after a restart.</summary>
    public virtual string ActivationRestart => "Takes effect after a restart";

    /// <summary>The mark of a setting row whose value takes effect after the named reset action.</summary>
    /// <param name="action">The reset action as its button reads, for example <c>Reset counter 1</c>
    /// (<see cref="ResetInstance"/>).</param>
    /// <returns>The mark, for example <c>Takes effect after Reset counter 1</c>.</returns>
    public virtual string ActivationAfter(string action) => "Takes effect after " + action;

    /// <summary>The mark of a setting row whose value takes effect at the next reset, with no reset action to name (the
    /// application,
    /// the profile, or an instance whose kind declares no reset).</summary>
    public virtual string ActivationNextReset => "Takes effect at the next reset";

    /// <summary>The token row.</summary>
    public virtual string Token => "Access token";

    /// <summary>The note of the token row.</summary>
    public virtual string TokenMemoryOnly => "Exists only while the application runs";

    /// <summary>Reveals the token.</summary>
    public virtual string ShowToken => "Show";

    /// <summary>Copies the token.</summary>
    public virtual string CopyToken => "Copy";

    /// <summary>Rotates the token.</summary>
    public virtual string RotateToken => "Rotate";

    /// <summary>The title of the rotate confirmation.</summary>
    public virtual string RotateTokenTitle => "Rotate the access token?";

    /// <summary>The statement of the rotate confirmation.</summary>
    public virtual string RotateStatement =>
        "Agents with the old token lose access, and every other window must enter the new token.";

    /// <summary>The profile management card.</summary>
    public virtual string Profiles => "Profiles";

    /// <summary>The chip of the active profile.</summary>
    public virtual string Current => "current";

    /// <summary>Why the switch tool of the active profile is disabled.</summary>
    public virtual string ProfileIsActive => "This profile is active";

    /// <summary>The tooltip and accessible name of a profile's switch tool.</summary>
    /// <param name="name">The profile.</param>
    /// <returns>The text, for example <c>Switch to profile work</c>.</returns>
    public virtual string SwitchToProfile(string name) => "Switch to profile " + name;

    /// <summary>The tooltip and accessible name of a profile's rename tool, and the accessible name of its rename
    /// field.</summary>
    /// <param name="name">The profile.</param>
    /// <returns>The text, for example <c>Rename profile work</c>.</returns>
    public virtual string RenameProfile(string name) => "Rename profile " + name;

    /// <summary>The tooltip and accessible name of a profile's delete tool.</summary>
    /// <param name="name">The profile.</param>
    /// <returns>The text, for example <c>Delete profile work</c>.</returns>
    public virtual string DeleteProfile(string name) => "Delete profile " + name;

    /// <summary>Creates a profile.</summary>
    public virtual string Create => "Create";

    /// <summary>The label of the copy source.</summary>
    public virtual string CopyFrom => "Copy from";

    /// <summary>No copy source.</summary>
    public virtual string None => "none";

    /// <summary>The label of a new profile's name.</summary>
    public virtual string ProfileName => "Profile name";

    /// <summary>Deletes a profile.</summary>
    public virtual string Delete => "Delete";

    /// <summary>The title of the delete confirmation.</summary>
    /// <param name="name">The profile.</param>
    /// <returns>The title.</returns>
    public virtual string DeleteProfileTitle(string name) => Invariant($"Delete profile {name}?");

    /// <summary>The statement of the delete confirmation.</summary>
    public virtual string DeleteProfileStatement => "Its settings are deleted from the settings folder.";

    /// <summary>The menu entry that opens the profile management.</summary>
    public virtual string ManageProfiles => "Manage profiles";

    /// <summary>Explanation of profiles shown on the Profile tab while plugins are enabled.</summary>
    public virtual string ProfileExplanationWithPlugins =>
        "Profiles store personal settings such as appearance and layout separately. "
        + "Application-wide settings, plugins, the dashboard, and the command journal are shared across every profile.";

    /// <summary>Explanation of profiles shown on the Profile tab while plugins are off.</summary>
    public virtual string ProfileExplanationWithoutPlugins =>
        "Profiles store personal settings such as appearance and layout separately. "
        + "Application-wide settings, the dashboard, and the command journal are shared across every profile.";

    /// <summary>The notice after a switch dropped pending values.</summary>
    /// <param name="count">The dropped values.</param>
    /// <param name="active">The new profile.</param>
    /// <returns>The sentence.</returns>
    public virtual string PendingDiscarded(int count, string active) => count == 1
        ? Invariant($"1 pending value was discarded when profile {active} became active.")
        : Invariant($"{count} pending values were discarded when profile {active} became active.");

    #endregion

    #region List pages and status items

    /// <summary>Why the Cancel tool of a job entry is disabled.</summary>
    public virtual string JobEnded => "The job has ended";

    /// <summary>Why the Remove tool of a job entry is disabled.</summary>
    public virtual string JobStillRunning => "The job is still running";

    /// <summary>The mark of a job's status text or failure reason that <c>jobs.textLength</c> shortened: how many
    /// characters are kept
    /// of how many, and the key that sets the bound. Agents read the English text in the job answers; the Jobs page
    /// shows it in the
    /// window language.</summary>
    /// <param name="kept">The characters kept (UTF-16 units).</param>
    /// <param name="original">The characters of the whole text.</param>
    /// <returns>For example <c>shortened · 2 000 of 1 000 000 characters kept · jobs.textLength</c> (digit groups as
    /// every count).</returns>
    public virtual string JobTextShortened(long kept, long original) =>
        Invariant($"shortened · {DisplayFormat.Count(kept)} of {DisplayFormat.Count(original)} characters kept · jobs.textLength");

    /// <summary>Why Clear ended (the Jobs page) and the base action <c>base.jobs.clearEnded</c> are disabled.</summary>
    public virtual string NoEndedJobs => "No ended jobs";

    /// <summary>The tooltip of Cancel in a job entry's menu: what cancelling does to the job's work.</summary>
    public virtual string JobCancelTip => "Cancel this job; its partial result is dropped";

    /// <summary>The tooltip of Remove in a job entry's menu.</summary>
    public virtual string JobRemoveTip => "Remove this job from the list";

    /// <summary>The progress text of a running job that knows no total, beside its pulse.</summary>
    public virtual string ProgressNoTotal => "no total";

    /// <summary>The tooltip of <see cref="ProgressNoTotal"/>.</summary>
    public virtual string NoTotalTip => "The job does not know how much is left";

    /// <summary>The hint line above the Jobs list: the order and how often progress follows.</summary>
    public virtual string JobsHint => "Running first, then ended newest first · progress every quarter second";

    /// <summary>The sentence of the empty Jobs list: what appears there.</summary>
    public virtual string JobsEmpty => "No jobs. Started jobs appear here; the Jobs entry of the page rail counts the running ones.";

    /// <summary>The entries of the Jobs list as a plural word in a sentence, for <see cref="NoMatch"/>.</summary>
    public virtual string JobsWord => "jobs";

    /// <summary>The hint line above the Commands list: the order, the two bounds of the log, and how many calls it
    /// holds now.</summary>
    /// <param name="entries">The ceiling of <c>commands.logEntries</c> as shown (<c>1 000</c>), or <c>off</c>.</param>
    /// <param name="entrySize">The ceiling of <c>commands.logEntrySize</c> in its unit form (<c>4 KiB</c>), or
    /// <c>off</c>.</param>
    /// <param name="count">The calls the log holds now.</param>
    /// <returns>The hint, for example <c>Newest first · keeps the last 1 000 calls, 4 KiB each · 37 now</c>.</returns>
    /// <remarks>
    /// The two bounds come formatted, so the texts stay free of limit types. Sync: the UI tests (CommandsPageTests,
    /// the
    /// hint's form).</remarks>
    public virtual string CommandsHint(string entries, string entrySize, long count) =>
        Invariant($"Newest first · keeps the last {entries} calls, {entrySize} each · {DisplayFormat.Count(count)} now");

    /// <summary>The mark of a log entry whose parameters the log shortened: how much it kept of how much, and that the
    /// call itself was
    /// not cut.</summary>
    /// <param name="kept">The size the log keeps per entry in its unit form (<c>4 KiB</c>).</param>
    /// <param name="original">The compact size of the parameters before the cut in its unit form
    /// (<c>10 KiB</c>).</param>
    /// <returns>The mark, for example
    /// <c>shortened · 4 KiB of 10 KiB kept · The command ran with its full parameters.</c></returns>
    /// <remarks>Sync: the UI tests (CommandsPageTests, the sizes part and the full-run sentence).</remarks>
    public virtual string ParametersShortened(string kept, string original) =>
        Invariant($"shortened · {kept} of {original} kept · The command ran with its full parameters.");

    /// <summary>The tooltip of the Copy tool of an expanded command log entry.</summary>
    public virtual string CommandCopyParametersTip => "Copy the parameters as the log keeps them";

    /// <summary>The entries of the Commands list as a plural word in a sentence, for <see cref="NoMatch"/>.</summary>
    public virtual string CommandsWord => "calls";

    /// <summary>The tooltip of the idle Clear ended tool of the Jobs page (its first press arms it).</summary>
    /// <param name="count">The ended jobs, at least 1.</param>
    /// <returns>The tooltip.</returns>
    public virtual string ClearEndedIdle(long count) => count == 1
        ? "Remove 1 ended job (asks once more)"
        : Invariant($"Remove {DisplayFormat.Count(count)} ended jobs (asks once more)");

    /// <summary>The tooltip of the armed Clear ended tool of the Jobs page (its next press removes the ended
    /// jobs).</summary>
    /// <param name="count">The ended jobs, at least 1.</param>
    /// <returns>The tooltip.</returns>
    public virtual string ClearEndedArmed(long count) => count == 1
        ? "Click again to remove 1 ended job; running jobs stay"
        : Invariant($"Click again to remove {DisplayFormat.Count(count)} ended jobs; running jobs stay");

    /// <summary>Shows the details of the selected row: the label of a page's Details tool and of the row menu entry,
    /// and the title of
    /// the details panel without a selected entry.</summary>
    public virtual string Details => "Details";

    /// <summary>The name of a message's details (the details panel's title and accessible name).</summary>
    public virtual string MessageDetails => "Message details";

    /// <summary>The name of a job's details.</summary>
    public virtual string JobDetails => "Job details";

    /// <summary>The label of the base action <c>base.jobs.clearEnded</c>.</summary>
    public virtual string ClearEndedJobs => "Clear ended jobs";

    /// <summary>The tooltip of the base action <c>base.jobs.clearEnded</c>.</summary>
    public virtual string ClearEndedJobsTip => "Removes the jobs that have ended";

    /// <summary>The name of a command log entry's details.</summary>
    public virtual string CommandDetails => "Command details";

    /// <summary>The label of the Plugins page's top-row tool that opens Settings at the setting
    /// <c>plugins.paths</c>.</summary>
    public virtual string PluginPathsTool => "Plugin paths";

    /// <summary>The tooltip of the Plugins page's top-row tool Plugin paths.</summary>
    public virtual string PluginPathsToolTip => "Edit the plugin paths on the Settings page";

    /// <summary>The words of one contribution kind of a plugin in the number that <paramref name="count"/> needs, as
    /// the Plugins page's
    /// summary and headings show them: <c>page</c> for 1, <c>pages</c> for 2.</summary>
    /// <param name="kind">The kind id of <c>plugins.list</c> (<c>command</c>, <c>page</c>, <c>popup</c>, <c>widget</c>,
    /// <c>settings</c>, <c>status</c>, <c>statusitem</c>, <c>menuentry</c>, <c>menusubmenu</c>, <c>action</c>,
    /// <c>subjectkind</c>,
    /// <c>closeimpact</c>, <c>closingwork</c>, <c>welcome</c>, <c>texts</c>).</param>
    /// <param name="count">How many contributions of the kind; 1 takes the singular, every other count the
    /// plural.</param>
    /// <returns>The words; a kind the base does not record (an application's own builder may add one) shows its id,
    /// because no
    /// word for it exists.</returns>
    /// <remarks>
    /// Sync: the kind ids of <c>BasePluginBuilder</c> and of the web package's <c>WebPluginBuilder</c>.
    /// </remarks>
    public virtual string ContributionKindWords(string kind, int count) => kind switch
    {
        "command" => OneOrMany(count, "command", "commands"),
        "page" => OneOrMany(count, "page", "pages"),
        "popup" => OneOrMany(count, "popup", "popups"),
        "widget" => OneOrMany(count, "widget", "widgets"),
        "settings" => OneOrMany(count, "setting group", "setting groups"),
        "status" => OneOrMany(count, "status field", "status fields"),
        "statusitem" => OneOrMany(count, "status item", "status items"),
        "menuentry" => OneOrMany(count, "menu entry", "menu entries"),
        "menusubmenu" => OneOrMany(count, "submenu", "submenus"),
        "action" => OneOrMany(count, "action", "actions"),
        "subjectkind" => OneOrMany(count, "subject kind", "subject kinds"),
        "closeimpact" => OneOrMany(count, "close line", "close lines"),
        "closingwork" => OneOrMany(count, "piece of closing work", "pieces of closing work"),
        "welcome" => "Welcome content",
        "texts" => OneOrMany(count, "text set", "text sets"),
        _ => kind,
    };

    /// <summary>One part of a plugin's contribution summary: the count and the words of its kind (<c>1 page</c>,
    /// <c>4 commands</c>).</summary>
    /// <param name="kind">The kind id (<see cref="ContributionKindWords"/>).</param>
    /// <param name="count">How many contributions of the kind.</param>
    /// <returns>The part.</returns>
    public virtual string ContributionKindCount(string kind, int count) => Invariant(
        $"{count} {ContributionKindWords(kind, count)}");

    /// <summary>The heading of one kind in a plugin's expanded entry: its words with a capital first letter and its
    /// count
    /// (<c>Commands · 4</c>).</summary>
    /// <param name="kind">The kind id (<see cref="ContributionKindWords"/>).</param>
    /// <param name="count">How many contributions of the kind.</param>
    /// <returns>The heading.</returns>
    public virtual string ContributionKindHeading(string kind, int count)
    {
        string words = ContributionKindWords(kind, count);
        string capital = words.Length == 0
            ? words
            : char.ToUpperInvariant(words[0]) + words[1..];
        return Invariant($"{capital} · {count}");
    }

    /// <summary>The contribution summary of a plugin that contributes nothing (or has not loaded).</summary>
    public virtual string NoContributions => "no contributions";

    /// <summary>The end of a contribution summary that shows only the first kinds: how many kinds it leaves
    /// out.</summary>
    /// <param name="count">The kinds not shown, at least 1.</param>
    /// <returns>The part, for example <c>+2 more</c>.</returns>
    public virtual string MoreContributionKinds(int count) => Invariant($"+{count} more");

    /// <summary>The singular or the plural of a word by a count: the singular for 1, the plural for every other
    /// count.</summary>
    /// <param name="count">The count.</param>
    /// <param name="one">The singular.</param>
    /// <param name="many">The plural.</param>
    /// <returns><paramref name="one"/> or <paramref name="many"/>.</returns>
    private protected static string OneOrMany(int count, string one, string many) => count == 1
        ? one
        : many;

    /// <summary>The close tool of the details panel (its accessible name and tooltip).</summary>
    public virtual string DetailsClose => "Close the details";

    /// <summary>The accessible name of the divider above the details panel.</summary>
    public virtual string DetailsResize => "Height of the details";

    /// <summary>The tooltip of the divider above the details panel.</summary>
    public virtual string DetailsResizeTip => "Drag or use the arrow keys to change the height of the details";

    /// <summary>The Maximize tool of the details panel (its accessible name and tooltip): the panel takes the whole
    /// list area.</summary>
    public virtual string DetailsMaximize => "Use the whole height for the details";

    /// <summary>The Maximize tool of a maximized details panel, which then restores the list (its accessible name and
    /// tooltip).</summary>
    public virtual string DetailsRestore => "Give the list its space back";

    /// <summary>The open details panel when its entry left the list (deleted, removed by the ring).</summary>
    public virtual string DetailsGone => "This entry no longer exists.";

    /// <summary>The open details panel without a selected entry.</summary>
    public virtual string DetailsNone => "Select an entry to see its details.";

    /// <summary>The Copy tool of a long details field (its accessible name and tooltip).</summary>
    /// <param name="label">The field's label.</param>
    /// <returns>The label of the tool.</returns>
    public virtual string CopyField(string label) => Invariant($"Copy {label}");

    /// <summary>The tooltip of a page's Details tool while the panel is closed.</summary>
    public virtual string DetailsToolOpen => "Show the details of the selected entry";

    /// <summary>The tooltip of a page's Details tool while the panel is open.</summary>
    public virtual string DetailsToolClose => "Hide the details";

    /// <summary>Why a page's Details tool is disabled.</summary>
    public virtual string DetailsNeedSelection => "Select an entry first";

    /// <summary>The tooltip of Details in an entry's menu on a base list page, which selects that entry and opens its
    /// details.</summary>
    public virtual string ShowEntryDetails => "Show the details of this entry";

    /// <summary>The fold button of an open object or array of a JSON structure (<c>JsonTree</c>): its accessible name
    /// and tooltip.</summary>
    /// <param name="name">The name of the object or array: its property name, its index in brackets, or
    /// <see cref="JsonRootName"/>.</param>
    /// <returns>The label, for example <c>Fold amount</c>.</returns>
    public virtual string Fold(string name) => Invariant($"Fold {name}");

    /// <summary>The fold button of a closed object or array of a JSON structure (<c>JsonTree</c>): its accessible name
    /// and tooltip.</summary>
    /// <param name="name">The name of the object or array: its property name, its index in brackets, or
    /// <see cref="JsonRootName"/>.</param>
    /// <returns>The label, for example <c>Unfold amount</c>.</returns>
    public virtual string Unfold(string name) => Invariant($"Unfold {name}");

    /// <summary>The name of the outermost object or array of a JSON structure, which has no property name of its
    /// own.</summary>
    public virtual string JsonRootName => "document";

    /// <summary>The last line of an object or array of a JSON structure that has more children than it shows.</summary>
    /// <param name="count">The children not shown, at least 1.</param>
    /// <returns>For example <c>99,500 more — Copy holds the full text</c>.</returns>
    public virtual string JsonMoreChildren(long count) => Invariant($"{DisplayFormat.Count(count)} more — Copy holds the full text");

    /// <summary>Clears every message.</summary>
    public virtual string ClearAll => "Clear all";

    /// <summary>Removes every ended job.</summary>
    public virtual string ClearEnded => "Clear ended";

    /// <summary>The base status item of running jobs: <c>1 job</c>, <c>2 jobs</c>.</summary>
    /// <param name="count">The pending and running jobs, at least 1.</param>
    /// <returns>The text.</returns>
    public virtual string RunningJobs(int count) => count == 1
        ? "1 job"
        : Invariant($"{count} jobs");

    /// <summary>The tooltip of the base status item of running jobs.</summary>
    public virtual string RunningJobsTip => "Pending and running jobs";

    /// <summary>The base status item of activity while no job runs.</summary>
    public virtual string StatusIdle => "idle";

    /// <summary>The base status item of activity while a job is pending or running; also the word of the state Busy in
    /// a widget's
    /// status line (as <see cref="StatusIdle"/> is the word of Idle).</summary>
    public virtual string StatusBusy => "busy";

    /// <summary>The word of the state Live in a widget's status line.</summary>
    public virtual string StatusLive => "live";

    /// <summary>The word of the state Ok in a widget's status line.</summary>
    public virtual string StatusOk => "ok";

    /// <summary>The word of the state Warning in a widget's status line.</summary>
    public virtual string StatusWarning => "warning";

    /// <summary>The word of the state Error in a widget's status line.</summary>
    public virtual string StatusError => "error";

    /// <summary>The tooltip of the base status item of activity.</summary>
    public virtual string StatusActivityTip => "Activity: busy while a job is pending or running";

    /// <summary>The tooltip of the base status item of the active profile.</summary>
    public virtual string StatusProfileTip => "Active profile: holds personal settings; switch in the app menu";

    /// <summary>The tooltip of the base status item of the language.</summary>
    public virtual string StatusLanguageTip => "Language";

    /// <summary>The label of work without a total (the Gallery's pulse entry); the Jobs page says
    /// <see cref="ProgressNoTotal"/>.</summary>
    public virtual string NoTotal => "Working, no total known";

    /// <summary>The prescan summary of the Plugins page.</summary>
    /// <param name="candidates">Candidate files.</param>
    /// <param name="inspected">Inspected files.</param>
    /// <param name="cached">Files read from the scan cache.</param>
    /// <param name="plugins">Plugin assemblies.</param>
    /// <param name="milliseconds">The inspection time.</param>
    /// <returns>The line.</returns>
    public virtual string PrescanSummary(int candidates, int inspected, int cached, int plugins, long milliseconds) =>
        Invariant($"Scanned {candidates} files ({inspected} inspected, {cached} from the cache), {plugins} plugin assemblies, {milliseconds} ms.");

    /// <summary>The note of messages the ring removed.</summary>
    /// <param name="removed">The removed messages.</param>
    /// <param name="keep">The ceiling of <c>messages.entries</c>.</param>
    /// <returns>The sentence.</returns>
    public virtual string RemovedNote(long removed, long keep) => removed == 1
        ? Invariant($"1 older message was removed; the list keeps the newest {DisplayFormat.Count(keep)} (messages.entries).")
        : Invariant($"{DisplayFormat.Count(removed)} older messages were removed; the list keeps the newest {DisplayFormat.Count(keep)} (messages.entries).");

    /// <summary>The base status item of connected agents: <c>1 agent</c>, <c>2 agents</c>.</summary>
    /// <param name="count">The agents.</param>
    /// <returns>The text.</returns>
    public virtual string ConnectedAgents(int count) => count == 1
        ? "1 agent"
        : Invariant($"{count} agents");

    /// <summary>The title of the connected agents list: the heading of the list on the Welcome agent card and the first
    /// line of the
    /// base agents item's tooltip.</summary>
    public virtual string ConnectedAgentsTitle => "Connected agents";

    /// <summary>The sentence of the Welcome agent card while no agent is connected.</summary>
    public virtual string NoAgents => "No agent is connected.";

    /// <summary>The label of the time a client connected, on the Welcome agent card.</summary>
    public virtual string AgentConnectedSince => "Connected since";

    /// <summary>The label of the time of a client's latest request, on the Welcome agent card.</summary>
    public virtual string AgentLastRequest => "Last request";

    /// <summary>The requests a client sent on its connection, on the Welcome agent card: <c>1 request</c>,
    /// <c>2 requests</c>.</summary>
    /// <param name="count">The requests.</param>
    /// <returns>The text.</returns>
    public virtual string AgentRequests(long count) => count == 1
        ? "1 request"
        : Invariant($"{DisplayFormat.Count(count)} requests");

    /// <summary>The line of agents beyond the rows the Welcome agent card shows.</summary>
    /// <param name="count">The agents not shown.</param>
    /// <returns>The line.</returns>
    public virtual string MoreAgents(int count) => Invariant($"and {count} more; agents.list lists all");

    /// <summary>The line of agents over <c>agent.clientsListed</c>: the last line of the Welcome agent list and of the
    /// base agents
    /// item's tooltip.</summary>
    /// <param name="count">The unlisted agents.</param>
    /// <returns>The line.</returns>
    public virtual string UnlistedAgents(int count) => count == 1
        ? "1 more connected agent is not listed (agent.clientsListed)"
        : Invariant($"{count} more connected agents are not listed (agent.clientsListed)");

    /// <summary>The empty Messages page.</summary>
    public virtual string NoMessages => "No messages";

    /// <summary>The tooltip of the idle Clear all tool of the Messages page (its first press arms it).</summary>
    /// <param name="count">The messages, at least 1.</param>
    /// <returns>The tooltip.</returns>
    public virtual string ClearMessagesIdle(long count) => count == 1
        ? "Clear the 1 message (asks once more); the log file keeps it"
        : Invariant($"Clear all {DisplayFormat.Count(count)} messages (asks once more); the log file keeps them");

    /// <summary>The tooltip of the armed Clear all tool of the Messages page (its next press clears).</summary>
    /// <param name="count">The messages, at least 1.</param>
    /// <returns>The tooltip.</returns>
    public virtual string ClearMessagesArmed(long count) => count == 1
        ? "Click again to clear the 1 message; the log file keeps it"
        : Invariant($"Click again to clear all {DisplayFormat.Count(count)} messages; the log file keeps them");

    /// <summary>The tooltip of the Cancel tool beside an armed clear.</summary>
    public virtual string ClearCancelTip => "Cancel clearing; keep everything";

    /// <summary>The mark of a message that arrived again after it was deleted.</summary>
    public virtual string ReturnedMark => "new";

    /// <summary>The tooltip of <see cref="ReturnedMark"/>.</summary>
    public virtual string ReturnedMarkTip => "Arrived again after it was deleted";

    /// <summary>The hint line above the Messages list.</summary>
    public virtual string MessagesHint => "Newest first · counts update within a second · first and latest arrival";

    /// <summary>The tooltip of a message's arrival fact (<c>first · latest</c>).</summary>
    public virtual string ArrivalTip => "First · latest arrival";

    /// <summary>The name of a message's count fact, shown before the value in an entry's card (<c>Count 4</c>) and as
    /// the fact's
    /// tooltip in its row.</summary>
    public virtual string FactNameCount => "Count";

    /// <summary>The name of a message's arrival fact (<c>first · latest</c> times), shown before the value in an
    /// entry's card.</summary>
    public virtual string FactNameArrivals => "First · latest";

    /// <summary>The name of a duration fact (a job's or a command's), shown before the value in an entry's card and as
    /// the fact's
    /// tooltip in its row.</summary>
    public virtual string FactNameDuration => "Duration";

    /// <summary>The name of a command's time fact, shown before the value in an entry's card and as the fact's tooltip
    /// in its row.</summary>
    public virtual string FactNameTime => "Time";

    /// <summary>The name of a command's origin fact (<c>ui</c>, <c>rest</c>), shown before the value in an entry's card
    /// and as the fact's
    /// tooltip in its row.</summary>
    public virtual string FactNameOrigin => "Origin";

    /// <summary>The sentence of the empty Messages list: what appears there.</summary>
    public virtual string MessagesEmpty =>
        "No messages. New ones appear here; the Messages entry of the page rail counts errors and warnings.";

    /// <summary>The entries of the Messages list as a plural word in a sentence, for <see cref="NoMatch"/>.</summary>
    public virtual string MessagesWord => "messages";

    /// <summary>The label of the Copy all tool of the Messages page.</summary>
    public virtual string CopyAllMessages => "Copy all";

    /// <summary>The tooltip of <see cref="CopyAllMessages"/>.</summary>
    public virtual string CopyAllMessagesTip => "Copy all messages, one line each";

    /// <summary>The tooltip of Delete in a message entry's menu: what a delete keeps.</summary>
    public virtual string MessageDeleteTip => "Delete this message; the next equal message starts a new entry";

    /// <summary>The toast after a message was deleted.</summary>
    public virtual string MessageDeleted => "Message deleted · the next equal message starts a new entry";

    /// <summary>The toast after lines were copied (Copy all).</summary>
    /// <param name="count">The copied lines.</param>
    /// <returns>The toast text.</returns>
    public virtual string CopiedLines(long count) => count == 1
        ? "1 line copied"
        : Invariant($"{DisplayFormat.Count(count)} lines copied");

    /// <summary>A state, origin, surface, or outcome word of the base (the enum name in lower case) in this
    /// language.</summary>
    /// <param name="word">The word, for example <c>running</c>.</param>
    /// <returns>The shown word.</returns>
    public virtual string Word(string word) => word switch
    {
        "rest" => "REST",
        "mcp" => "MCP",
        "cli" => "Command line",
        "ui" => "Window",
        "error" => "Error",
        "warning" => "Warning",
        "info" => "Info",
        "builtIn" => "Built in",
        "application" => "Application",
        "setting" => "Setting",
        _ => word,
    };

    /// <summary>The column titles of the base list pages and the field labels of their details, by column or field
    /// id.</summary>
    /// <param name="column">The column id, for example <c>source</c>.</param>
    /// <returns>The title.</returns>
    public virtual string Column(string column) => column switch
    {
        "type" => "Type",
        "count" => "Count",
        "first" => "First",
        "last" => "Last",
        "source" => "Source",
        "instance" => "Instance",
        "text" => "Text",
        "exception" => "Exception",
        "stack" => "Stack trace",
        "name" => "Name",
        "description" => "Description",
        "owner" => "Owner",
        "state" => "State",
        "endReason" => "End reason",
        "progress" => "Progress",
        "rate" => "Rate",
        "created" => "Created",
        "started" => "Started",
        "ended" => "Ended",
        "duration" => "Duration",
        "status" => "Status",
        "failure" => "Failure",
        "reason" => "Reason",
        "sequence" => "No.",
        "time" => "Time",
        "origin" => "Origin",
        "target" => "Target",
        "command" => "Command",
        "message" => "Message",
        "job" => "Job",
        "outcome" => "Outcome",
        "parameters" => "Parameters",
        "uiName" => "Plugin",
        "version" => "Version",
        "requiresHost" => "Requires host",
        "kinds" => "Kinds",
        "path" => "Path",
        "license" => "License",
        "contributions" => "Contributions",
        "faults" => "Faults",
        "loadTime" => "Load time",
        _ => column,
    };

    /// <summary>The tooltip of a details field name that does not explain itself, by page and field id: what the value
    /// means. A
    /// name that explains itself (<c>Text</c>, <c>Name</c>) has none.</summary>
    /// <param name="page">The page id, for example <c>messages</c>: the same name means another thing on another page
    /// (the count of a
    /// message counts its arrivals, the count of a job what it processed).</param>
    /// <param name="field">The field id, for example <c>count</c>.</param>
    /// <returns>The tooltip, or null for a field without one (also an unknown page or field).</returns>
    /// <remarks>
    /// Sync: the field ids of the details of the base pages (<c>DetailsOf</c> of MessagesPage, JobsPage, and
    /// CommandsPage,
    /// <c>FieldsOf</c> of PluginsPage in NetworkInspector.BaseApp) and the page ids of
    /// <see cref="BasePages"/>.</remarks>
    public virtual string? FieldTip(string page, string field) => (page, field) switch
    {
        (BasePages.MessagesId, "count") => "Counts the arrivals of equal messages: an equal message adds to this entry instead of starting a new one",
        (BasePages.MessagesId, "first") => "When the first of the equal messages arrived",
        (BasePages.MessagesId, "last") => "When the latest of the equal messages arrived",
        (BasePages.MessagesId, "source") => "Who reported the message: the application, a plugin, or a part of the base",
        (BasePages.MessagesId, "instance") => "The instance the message belongs to: its kind, its number, and its name",
        (BasePages.MessagesId, "exception") => "The exception chain, type and message per level; its stack frames follow below",
        (BasePages.MessagesId, "stack") => "The stack frames of the exception: where in the code it happened",
        (BasePages.JobsId, "owner") => "Who started the job",
        (BasePages.JobsId, "rate") => "How much the job counts per second, in its unit",
        (BasePages.JobsId, "count") => "What the job counted so far, with its total when it knows one",
        (BasePages.CommandsId, "origin") => "Where the call came from: the window, REST, MCP, or the command line",
        (BasePages.CommandsId, "duration") => "From the submit of the call to its answer",
        (BasePages.CommandsId, "target") => "The instance the call was addressed to, as the caller gave it",
        (BasePages.CommandsId, "outcome") => "How the call ended, with the error code when it did not end ok",
        (BasePages.PluginsId, "requiresHost") => "The host versions the plugin needs to load",
        (BasePages.PluginsId, "origin") => "Where the plugin came from: built into the application, an application plugin folder, or the setting plugins.paths",
        (BasePages.PluginsId, "faults") => "Faults contained since the start: exceptions and timeouts of calls into the plugin; refusals do not count",
        _ => null,
    };

    /// <summary>The short label of a value of the component list: the prefix that names a value in the card form
    /// (version, license,
    /// holder) and the label of the opened part (required by); name and link have one too.</summary>
    /// <param name="column">The column id, for example <c>requiredBy</c>.</param>
    /// <returns>The label; an unknown id unchanged.</returns>
    /// <remarks>
    /// Sync: the field ids of <c>Components/Shared/LicenseEntries.razor</c> (NetworkInspector.BaseApp,
    /// <c>data-field</c>).
    /// </remarks>
    /// <seealso cref="LicenseHeading"/>
    public virtual string LicenseColumn(string column) => column switch
    {
        "name" => "Name",
        "version" => "Version",
        "license" => "License",
        "holder" => "Holder",
        "link" => "Link",
        "requiredBy" => "Required by",
        _ => column,
    };

    /// <summary>The heading of a column of the component list's table: <see cref="LicenseColumn"/>, except the holder,
    /// whose heading
    /// names it in full (<c>Copyright holder</c>) where the table has room for it.</summary>
    /// <param name="column">The column id: <c>name</c>, <c>version</c>, <c>license</c>, <c>holder</c>, or
    /// <c>link</c>.</param>
    /// <returns>The heading; an unknown id as <see cref="LicenseColumn"/> returns it.</returns>
    /// <remarks>Sync: the column ids of <c>LicenseEntries</c> (NetworkInspector.BaseApp, <c>data-column</c>).</remarks>
    public virtual string LicenseHeading(string column) => column == "holder"
        ? "Copyright holder"
        : LicenseColumn(column);

    #endregion

    #region Dashboard and widgets

    /// <summary>The title of the dashboard page.</summary>
    public virtual string DashboardTitle => "Dashboard";

    /// <summary>Short description of the dashboard page.</summary>
    public virtual string DashboardDescription => "Arrange and view widgets in a customizable workspace";

    /// <summary>The add control of the dashboard.</summary>
    public virtual string AddWidget => "Add widget";

    /// <summary>The dashboard's menu.</summary>
    public virtual string DashboardMenu => "Dashboard menu";

    /// <summary>The menu entry that restores the default layout.</summary>
    public virtual string ResetLayout => "Reset layout";

    /// <summary>The title of the reset confirmation.</summary>
    public virtual string ResetLayoutTitle => "Reset the dashboard?";

    /// <summary>What the reset does.</summary>
    public virtual string ResetLayoutStatement => "Every widget returns to the application's default layout.";

    /// <summary>The menu entry that saves the layout document to a file.</summary>
    public virtual string ExportToFile => "Export to file";

    /// <summary>The menu entry that puts the layout document on the clipboard.</summary>
    public virtual string CopyLayout => "Copy layout";

    /// <summary>The menu entry that imports a layout document from a file.</summary>
    public virtual string ImportFromFile => "Import from file";

    /// <summary>The menu entry that imports the layout document on the clipboard.</summary>
    public virtual string PasteLayout => "Paste layout";

    /// <summary>The menu entry that brings back the layout the last import replaced.</summary>
    public virtual string UndoImport => "Undo import";

    /// <summary>The title of the import confirmation.</summary>
    public virtual string ImportLayoutTitle => "Import this layout?";

    /// <summary>The confirm button of the import confirmation.</summary>
    public virtual string ImportLayout => "Import";

    /// <summary>What an import changes, asked before it runs.</summary>
    /// <param name="goes">The widgets of the dashboard the import replaces, 0 or more.</param>
    /// <param name="comes">The widgets of the layout that show, 0 or more.</param>
    /// <param name="hidden">The widgets of the layout whose plugin is not loaded, 0 or more; named only when 1 or
    /// more.</param>
    /// <returns>The statement, for example <c>4 widgets go, 3 come, 1 cannot be shown.</c></returns>
    public virtual string ImportQuestion(int goes, int comes, int hidden)
    {
        string go = goes == 1
            ? "1 widget goes"
            : Invariant($"{goes} widgets go");
        string come = comes == 1
            ? "1 comes"
            : Invariant($"{comes} come");
        string shown = hidden > 0
            ? Invariant($", {hidden} cannot be shown")
            : string.Empty;
        return Invariant($"{go}, {come}{shown}.");
    }

    /// <summary>The toast after an export to a file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The text.</returns>
    public virtual string LayoutExported(string path) => Invariant($"Layout exported to {path}.");

    /// <summary>The toast after Copy layout.</summary>
    public virtual string LayoutCopied => "Layout copied.";

    /// <summary>The sentence the export toast adds when this application would refuse to import the document.</summary>
    /// <param name="size">The size of the document, with its unit.</param>
    /// <param name="limit">The limit in effect, with its unit.</param>
    /// <returns>The text.</returns>
    public virtual string LayoutAboveImportLimit(string size, string limit) =>
        Invariant($"At {size} it is larger than ui.layoutImportSize ({limit}): an import would refuse it.");

    /// <summary>The toast after an import.</summary>
    /// <param name="warnings">The Warnings the import wrote to the Messages page, 0 or more.</param>
    /// <returns>The text.</returns>
    public virtual string LayoutImported(int warnings) => warnings switch
    {
        0 => "Layout imported.",
        1 => "Layout imported; 1 Warning on the Messages page.",
        _ => Invariant($"Layout imported; {warnings} Warnings on the Messages page."),
    };

    /// <summary>The toast after Undo import.</summary>
    public virtual string ImportUndone => "Import undone.";

    /// <summary>The toast when Undo import finds nothing to undo (a change came after the import).</summary>
    public virtual string NoImportToUndo => "There is no import to undo.";

    /// <summary>The empty dashboard.</summary>
    public virtual string DashboardEmpty => "No widgets. Add one with Add widget.";

    /// <summary>Moves a widget one column left.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The label.</returns>
    public virtual string MoveLeft(string title) => Invariant($"Move {title} left");

    /// <summary>Moves a widget one column right.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The label.</returns>
    public virtual string MoveRight(string title) => Invariant($"Move {title} right");

    /// <summary>Shows a widget in a window of its own.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The label.</returns>
    public virtual string Detach(string title) => Invariant($"Show {title} in its own window");

    /// <summary>Closes a widget.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The label.</returns>
    public virtual string CloseWidget(string title) => Invariant($"Close {title}");

    /// <summary>The title of the question before a widget closes from its header.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The title.</returns>
    public virtual string CloseWidgetQuestion(string title) => Invariant($"Close {title}?");

    /// <summary>What closing a widget does (the statement of the question).</summary>
    public virtual string CloseWidgetStatement => "The widget and its settings are removed from the dashboard.";

    /// <summary>Why move left is disabled.</summary>
    public virtual string AlreadyFirst => "Already the first column";

    /// <summary>Why move right is disabled.</summary>
    public virtual string AlreadyLast => "Already the last column";

    /// <summary>The header menu of a narrow widget: it holds the widget's own controls.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The label.</returns>
    public virtual string WidgetMenu(string title) => Invariant($"Controls of {title}");

    /// <summary>The palette control of a widget header and its popover.</summary>
    public virtual string WidgetColor => "Widget color";

    /// <summary>The palette entry that removes a widget's color.</summary>
    public virtual string ColorNone => "None";

    /// <summary>Palette color 1.</summary>
    public virtual string ColorBlue => "Blue";

    /// <summary>Palette color 2.</summary>
    public virtual string ColorGreen => "Green";

    /// <summary>Palette color 3.</summary>
    public virtual string ColorYellow => "Yellow";

    /// <summary>Palette color 4.</summary>
    public virtual string ColorOrange => "Orange";

    /// <summary>Palette color 5.</summary>
    public virtual string ColorRed => "Red";

    /// <summary>Palette color 6.</summary>
    public virtual string ColorPurple => "Purple";

    /// <summary>Palette color 7.</summary>
    public virtual string ColorTeal => "Teal";

    /// <summary>Palette color 8.</summary>
    public virtual string ColorGray => "Gray";

    /// <summary>Palette color 9.</summary>
    public virtual string ColorPink => "Pink";

    /// <summary>Palette color 10.</summary>
    public virtual string ColorOlive => "Olive";

    /// <summary>The divider between two columns.</summary>
    /// <param name="left">The left widget title.</param>
    /// <param name="right">The right widget title.</param>
    /// <returns>The label.</returns>
    public virtual string ResizeBetween(string left, string right) => Invariant($"Width between {left} and {right}");

    /// <summary>The count beside the widget chooser's icon: how many widgets show in this window of how many the
    /// dashboard holds
    /// (<c>3/7</c>).</summary>
    /// <param name="shown">The widgets that show in this window, 0 or more.</param>
    /// <param name="total">The widgets on the dashboard, 0 or more.</param>
    /// <returns>The text.</returns>
    public virtual string ChooserCount(int shown, int total) => Invariant($"{shown}/{total}");

    /// <summary>The widget chooser's accessible name and tooltip while the dashboard holds a widget.</summary>
    /// <param name="shown">The widgets that show in this window, 0 or more.</param>
    /// <param name="total">The widgets on the dashboard, 1 or more.</param>
    /// <returns>The text.</returns>
    public virtual string ChooserTip(int shown, int total) => total == 1
        ? Invariant($"{shown} of 1 widget shown")
        : Invariant($"{shown} of {total} widgets shown");

    /// <summary>Why the widget chooser does nothing: the dashboard holds no widget (its accessible name and tooltip
    /// then).</summary>
    public virtual string NoWidgets => "No widget on the dashboard";

    /// <summary>The word a screen reader reads for the check mark of a widget that shows in the chooser's
    /// list.</summary>
    public virtual string ChooserShown => "shown";

    /// <summary>The list of the widget chooser.</summary>
    public virtual string ChooseWidget => "Choose widget";

    /// <summary>The failure panel of a widget.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The text.</returns>
    public virtual string WidgetFailed(string title) => Invariant($"{title} could not be shown.");

    /// <summary>Renders a failed widget again.</summary>
    public virtual string WidgetRetry => "Retry";

    /// <summary>A layout entry whose type is not loaded.</summary>
    /// <param name="typeId">The type id.</param>
    /// <returns>The text.</returns>
    public virtual string WidgetTypeMissing(string typeId) => Invariant($"This widget needs {typeId}, which is not loaded. It stays in the layout.");

    /// <summary>The placeholder of a detached widget.</summary>
    /// <param name="status">The widget's status line, or null.</param>
    /// <returns>The text.</returns>
    public virtual string DetachedStatus(string? status) => string.IsNullOrEmpty(status)
        ? "Detached"
        : Invariant($"Detached · {status}");

    /// <summary>Docks a detached widget again.</summary>
    public virtual string ReturnWidget => "Return";

    /// <summary>The browser refused the detached widget's window.</summary>
    public virtual string WindowBlocked => "The browser blocked the new window. The widget stays on the dashboard.";

    /// <summary>Opens the detached widget's window again.</summary>
    public virtual string ShowWindow => "Show window";

    /// <summary>A detached window whose widget went back.</summary>
    /// <param name="title">The widget title.</param>
    /// <returns>The text.</returns>
    public virtual string WidgetBackOnDashboard(string title) => Invariant($"{title} is back on the dashboard.");

    /// <summary>Detaches the widget into this window again.</summary>
    public virtual string DetachAgain => "Detach again";

    /// <summary>A detached window whose widget was closed.</summary>
    public virtual string WidgetGone => "This widget was closed.";

    /// <summary>A detached window before the licenses are accepted.</summary>
    public virtual string AcceptLicensesFirst => "Accept the licenses in the main window first.";

    /// <summary>The title of a detached widget's desktop window.</summary>
    /// <param name="name">The application.</param>
    /// <param name="widget">The widget id.</param>
    /// <returns>The title.</returns>
    public virtual string DetachedWindowTitle(string name, long widget) => Invariant($"{name} - widget {widget}");

    #endregion

    #region Desktop window

    /// <summary>The close question of the desktop main window.</summary>
    /// <param name="name">The application.</param>
    /// <returns>The title.</returns>
    public virtual string CloseTitle(string name) => Invariant($"Close {name}?");

    /// <summary>The close question when closing affects nothing.</summary>
    public virtual string CloseNothingElse => "Nothing else is affected.";

    /// <summary>Confirms the close.</summary>
    public virtual string CloseConfirm => "Close";

    /// <summary>Keeps the window open.</summary>
    public virtual string CloseKeepOpen => "Keep open";

    /// <summary>The name of the close question's popup type in lists and in the popup trail; the open question shows
    /// its own title
    /// (<see cref="CloseTitle"/>).</summary>
    public virtual string CloseQuestionTitle => "Close the application";

    /// <summary>The title of the close question's section of running jobs.</summary>
    /// <param name="count">The running jobs, 1 or more.</param>
    /// <returns>For example <c>1 running job</c> or <c>2 running jobs</c>.</returns>
    public virtual string CloseRunningJobs(int count) => count == 1
        ? "1 running job"
        : Invariant($"{DisplayFormat.Count(count)} running jobs");

    /// <summary>What closing does to the running jobs; reads right for one job and for several.</summary>
    public virtual string JobsCancelled => "Cancelled when the application closes.";

    /// <summary>The title of the close question's section of connected agents.</summary>
    /// <param name="count">The connected agent clients, 1 or more.</param>
    /// <returns>For example <c>1 agent</c> or <c>2 agents</c>.</returns>
    public virtual string Agents(int count) => count == 1
        ? "1 agent"
        : Invariant($"{DisplayFormat.Count(count)} agents");

    /// <summary>What closing does to the connected agents; reads right for one agent and for several.</summary>
    public virtual string AgentConnectionsClose => "The connection closes; later calls fail.";

    /// <summary>The title of the close question's section of the windows besides the one that asks.</summary>
    /// <param name="count">The windows, 1 or more.</param>
    /// <returns>For example <c>1 other window</c> or <c>2 other windows</c>.</returns>
    /// <remarks>Related: <see cref="Windows"/>, the same section in an agent's answer.</remarks>
    public virtual string OtherWindows(int count) => count == 1
        ? "1 other window"
        : Invariant($"{DisplayFormat.Count(count)} other windows");

    /// <summary>The title of the windows section in an agent's answer to <c>app.exit</c>: an agent has no window of its
    /// own, so
    /// every window counts and none is "other".</summary>
    /// <param name="count">The windows, 1 or more.</param>
    /// <returns>For example <c>1 window</c> or <c>2 windows</c>.</returns>
    /// <remarks>Related: <see cref="OtherWindows"/>, the same section in the question a window asks.</remarks>
    public virtual string Windows(int count) => count == 1
        ? "1 window"
        : Invariant($"{DisplayFormat.Count(count)} windows");

    /// <summary>What closing does to the other windows; reads right for one window and for several.</summary>
    public virtual string WindowsClose => "Closed with the application.";

    /// <summary>The heading of the close question's section of unapplied Settings edits.</summary>
    public virtual string WouldBeLost => "Would be lost";

    /// <summary>One line of the section <see cref="WouldBeLost"/>: the unapplied edits of one Settings tab.</summary>
    /// <param name="count">The values of the tab that wait for Apply, 1 or more.</param>
    /// <param name="tab">The name the tab shows, for example <c>Profile</c> or <c>1 Front door</c>.</param>
    /// <returns>For example <c>1 unapplied edit on Profile</c> or <c>2 unapplied edits on Profile</c>.</returns>
    public virtual string EditsOnTab(int count, string tab) => count == 1
        ? Invariant($"1 unapplied edit on {tab}")
        : Invariant($"{DisplayFormat.Count(count)} unapplied edits on {tab}");

    /// <summary>The button of a line of <see cref="WouldBeLost"/>: keeps the application open and shows that tab of
    /// Settings.</summary>
    public virtual string ReviewTab => "Review";

    /// <summary>The heading of the close question's list of what is kept.</summary>
    public virtual string SavedAtNextStart => "Saved and restored at the next start";

    /// <summary>An entry of <see cref="SavedAtNextStart"/>: the page that is open.</summary>
    public virtual string SavedOpenPage => "The open page";

    /// <summary>An entry of <see cref="SavedAtNextStart"/>: the dashboard's widgets and columns.</summary>
    public virtual string SavedDashboardLayout => "The dashboard layout";

    /// <summary>An entry of <see cref="SavedAtNextStart"/>: the share of the page height of each details
    /// panel.</summary>
    public virtual string SavedDetailsHeights => "The heights of the details panels";

    /// <summary>An entry of <see cref="SavedAtNextStart"/>: the settings values that were applied.</summary>
    public virtual string SavedAppliedSettings => "Applied settings";

    /// <summary>An entry of <see cref="SavedAtNextStart"/>: the profile's appearance (theme, UI scale,
    /// language).</summary>
    public virtual string SavedAppearance => "The appearance";

    #endregion
}

/// <summary>The German texts of the base. Immutable; thread-safe.</summary>
/// <seealso cref="BaseTexts"/>
public class BaseTextsGerman : BaseTexts
{
    #region Page titles

    /// <inheritdoc/>
    public override string WelcomeTitle => "Willkommen";

    /// <inheritdoc/>
    public override string SettingsTitle => "Einstellungen";

    /// <inheritdoc/>
    public override string MessagesTitle => "Meldungen";

    /// <inheritdoc/>
    public override string JobsTitle => "Aufträge";

    /// <inheritdoc/>
    public override string CommandsTitle => "Befehle";

    /// <inheritdoc/>
    public override string PluginsTitle => "Plugins";

    /// <inheritdoc/>
    public override string LicensesTitle => "Lizenzen";

    /// <inheritdoc/>
    public override string AboutTitle => "Über";

    /// <inheritdoc/>
    public override string WelcomeDescription => "Übersicht und Agenten-Adressen dieser Anwendung";

    /// <inheritdoc/>
    public override string SettingsDescription => "Profil-, Anwendungs- und Instanzeinstellungen bearbeiten";

    /// <inheritdoc/>
    public override string MessagesDescription => "Hinweise, Warnungen und Fehler dieser Ausführung ansehen";

    /// <inheritdoc/>
    public override string JobsDescription => "Laufende und beendete Hintergrundaufträge verfolgen";

    /// <inheritdoc/>
    public override string CommandsDescription => "Befehlskatalog und Protokoll ausgeführter Befehle prüfen";

    /// <inheritdoc/>
    public override string PluginsDescription => "Geladene, übersprungene und fehlgeschlagene Plugins prüfen";

    /// <inheritdoc/>
    public override string AboutDescription => "Programminformationen, Version und Lizenzen von Drittanbietern";

    #endregion

    #region Shell frame

    /// <inheritdoc/>
    public override string MainNavigation => "Hauptnavigation";

    /// <inheritdoc/>
    public override string CloseMenu => "Menü schließen";

    /// <inheritdoc/>
    public override string CollapseMenu => "Menü einklappen";

    /// <inheritdoc/>
    public override string ExpandMenu => "Menü ausklappen";

    /// <inheritdoc/>
    public override string MoreTools => "Weitere Werkzeuge";

    /// <inheritdoc/>
    public override string AppMenu => "Anwendungsmenü";

    /// <inheritdoc/>
    public override string AppMenuHelp => "Hilfe";

    /// <inheritdoc/>
    public override string AppMenuHelpTip => "Anleitungen und Hilfeseiten für diese Anwendung";

    /// <inheritdoc/>
    public override string AppMenuProfiles => "Benutzerprofile";

    /// <inheritdoc/>
    public override string AppMenuProfilesTip => "Aktives Profil wechseln oder Profile verwalten";

    /// <inheritdoc/>
    public override string AppMenuProfileActiveTip(string name) => Invariant($"Aktives Profil: {name}");

    /// <inheritdoc/>
    public override string AppMenuProfileSwitchTip(string name) => Invariant($"Zum Profil {name} wechseln");

    /// <inheritdoc/>
    public override string ManageProfilesTip => "Profile in den Einstellungen erstellen, umbenennen, kopieren oder löschen";

    /// <inheritdoc/>
    public override string AppMenuDrawerTip => "Anwendungsmenü öffnen";

    /// <inheritdoc/>
    public override string ExitDescription => "Bestätigung anfordern und die Anwendung beenden";

    /// <inheritdoc/>
    public override string Menu => "Menü";

    /// <inheritdoc/>
    public override string Pages => "Seiten";

    /// <inheritdoc/>
    public override string Exit => "Beenden";

    /// <inheritdoc/>
    public override string ExitApplication(string name) => Invariant($"{name} beenden");

    /// <inheritdoc/>
    public override string Close => "Schließen";

    /// <inheritdoc/>
    public override string StatusBar => "Statusleiste";

    /// <inheritdoc/>
    public override string ContextMenu => "Aktionen";

    /// <inheritdoc/>
    public override string TooltipContinues => "… der Text geht weiter.";

    #endregion

    #region License gate

    /// <inheritdoc/>
    public override string LicensesOf(string displayName) => Invariant($"Lizenzen von {displayName}");

    /// <inheritdoc/>
    public override string LicenseStatement => "Lesen Sie die Lizenzen dieser Anwendung und ihrer Bestandteile und nehmen Sie sie an, um sie zu verwenden.";

    /// <inheritdoc/>
    public override string LicenseList => "Lizenzliste";

    /// <inheritdoc/>
    public override string EntryCount(int entries) => entries == 1
        ? "1 Eintrag"
        : Invariant($"{DisplayFormat.Count(entries)} Einträge");

    /// <inheritdoc/>
    public override string Accept => "Annehmen";

    /// <inheritdoc/>
    public override string StartingPlugins => "Plugins werden gestartet…";

    #endregion

    #region Connection and page notices

    /// <inheritdoc/>
    public override string Reconnecting => "Verbindung wird wiederhergestellt…";

    /// <inheritdoc/>
    public override string Ended(string displayName) => Invariant($"{displayName} wurde beendet.");

    /// <inheritdoc/>
    public override string PageRemoved(string title) => Invariant($"Die Seite {title} wurde entfernt");

    /// <inheritdoc/>
    public override string PageFault(string title) => Invariant($"Die Seite {title} konnte nicht angezeigt werden. Details stehen auf der Seite Meldungen.");

    /// <inheritdoc/>
    public override string PopupFault(string title) =>
        Invariant($"Das Popup {title} konnte nicht angezeigt werden. Details stehen auf der Seite Meldungen.");

    /// <inheritdoc/>
    public override string TryAgain => "Erneut versuchen";

    #endregion

    #region Base pages

    /// <inheritdoc/>
    public override string Copied => "Kopiert";

    /// <inheritdoc/>
    public override string CopyRefused => "Der Browser hat das Kopieren verweigert.";

    /// <inheritdoc/>
    public override string CopyProgramInfo => "Programminformationen kopieren";

    /// <inheritdoc/>
    public override string AgentCardTitle => "Für Agenten und Skripte";

    /// <inheritdoc/>
    public override string AgentCardText(string displayName) =>
        Invariant($"Agenten und Skripte arbeiten über diese Adressen mit {displayName}; jede Aktion dieses Fensters ist dort ein Befehl.");

    /// <inheritdoc/>
    public override string TokenRequired(string displayName) =>
        Invariant($"Ein Zugriffstoken ist nötig. {displayName} hat es beim Start auf der Standardausgabe ausgegeben, und die Seite Einstellungen zeigt es.");

    /// <inheritdoc/>
    public override string Address => "Adresse";

    /// <inheritdoc/>
    public override string CommandLine => "Kommandozeile";

    /// <inheritdoc/>
    public override string Version => "Version";

    /// <inheritdoc/>
    public override string ApplicationName => "Anwendung";

    /// <inheritdoc/>
    public override string DisplayName => "Anzeigename";

    /// <inheritdoc/>
    public override string Runtime => "Laufzeit";

    /// <inheritdoc/>
    public override string OperatingSystem => "Betriebssystem";

    /// <inheritdoc/>
    public override string StartMode => "Startmodus";

    /// <inheritdoc/>
    public override string LicenseState => "Lizenzstatus";

    /// <inheritdoc/>
    public override string Accepted => "Angenommen";

    /// <inheritdoc/>
    public override string PluginCounts(int loaded, int failed, int skipped) =>
        Invariant($"{loaded} geladen · {failed} fehlgeschlagen · {skipped} übersprungen");

    /// <inheritdoc/>
    public override string WhatIsCopied => "Was kopiert wird";

    /// <inheritdoc/>
    public override string NeverCopied => "Nie kopiert: Pfade, Benutzer- und Rechnernamen, Token.";

    /// <inheritdoc/>
    public override string ApplicationLicense(string license) => Invariant($"Lizenz · {license}");

    /// <inheritdoc/>
    public override string NotStated => "nicht angegeben";

    /// <inheritdoc/>
    public override string GroupApplication => "Anwendung";

    /// <inheritdoc/>
    public override string GroupComponents => "Komponenten";

    /// <inheritdoc/>
    public override string GroupRuntime => "Laufzeit";

    /// <inheritdoc/>
    public override string GroupAssets => "Ressourcen";

    /// <inheritdoc/>
    public override string GroupPlugins => "Plugins";

    /// <inheritdoc/>
    public override string EntriesMatch(int matching, int total) => total == 1
        ? Invariant($"{DisplayFormat.Count(matching)} von 1 Eintrag passt")
        : Invariant($"{DisplayFormat.Count(matching)} von {DisplayFormat.Count(total)} Einträgen passen");

    /// <inheritdoc/>
    public override string NoEntryMatches(string text) => "Kein Eintrag passt zu „" + text + "“.";

    #endregion

    #region Popups and forms

    /// <inheritdoc/>
    public override string ConfirmTitle => "Bestätigen";

    /// <inheritdoc/>
    public override string PopupStack => "Popup-Stapel";

    /// <inheritdoc/>
    public override string FileBrowserTitle => "Datei wählen";

    /// <inheritdoc/>
    public override string FileBrowserForSetting(string key) => "Datei für " + key + " wählen";

    /// <inheritdoc/>
    public override string FolderBrowserForSetting(string key) => "Ordner für " + key + " wählen";

    /// <inheritdoc/>
    public override string FilesHiddenByFilter(long count, string filter) => count == 1
        ? "1 Datei ist durch den Typfilter " + filter + " ausgeblendet"
        : Invariant($"{DisplayFormat.Count(count)} Dateien sind durch den Typfilter {filter} ausgeblendet");

    /// <inheritdoc/>
    public override string Cancel => "Abbrechen";

    /// <inheritdoc/>
    public override string Ok => "Übernehmen";

    /// <inheritdoc/>
    public override string Open => "Öffnen";

    /// <inheritdoc/>
    public override string Save => "Speichern";

    /// <inheritdoc/>
    public override string ChooseFolder => "Ordner wählen";

    /// <inheritdoc/>
    public override string Up => "Einen Ordner nach oben";

    /// <inheritdoc/>
    public override string AlreadyAtTopLevel => "Bereits auf der obersten Ebene";

    /// <inheritdoc/>
    public override string SelectFileFirst => "Zuerst eine Datei auswählen";

    /// <inheritdoc/>
    public override string EnterFileNameFirst => "Zuerst einen Dateinamen eingeben";

    /// <inheritdoc/>
    public override string Drives => "Laufwerke";

    /// <inheritdoc/>
    public override string DriveSwitcherLabel => "Laufwerk";

    /// <inheritdoc/>
    public override string DrivesPlaceholder => "Laufwerke — vollständigen Pfad eingeben";

    /// <inheritdoc/>
    public override string NoDrivesPermitted => "Keine Laufwerke verfügbar.";

    /// <inheritdoc/>
    public override string DrivesLoadFailed => "Laufwerke konnten nicht geladen werden; Pfade können weiterhin direkt eingegeben werden.";

    /// <inheritdoc/>
    public override string DrivesUnavailable => "Laufwerke sind nicht verfügbar";

    /// <inheritdoc/>
    public override string ChooseDisabledInDrivesView => "Zuerst ein Laufwerk öffnen";

    /// <inheritdoc/>
    public override string FilterDisabledInDrivesView => "Filter gilt nur innerhalb eines Ordners";

    /// <inheritdoc/>
    public override string LoadingFolder => "Wird geladen…";

    /// <inheritdoc/>
    public override string WaitForLoadToFinish => "Auf den Abschluss des Ladevorgangs warten";

    /// <inheritdoc/>
    public override string DriveKindFixed => "Festplatte";

    /// <inheritdoc/>
    public override string DriveKindRemovable => "Wechseldatenträger";

    /// <inheritdoc/>
    public override string DriveKindNetwork => "Netzwerk";

    /// <inheritdoc/>
    public override string DriveKindCdRom => "CD-ROM";

    /// <inheritdoc/>
    public override string DriveKindRam => "RAM";

    /// <inheritdoc/>
    public override string DriveKindUnknown => "Unbekannt";

    /// <inheritdoc/>
    public override string FileNotSelectableInFolderMode => "Hier können nur Ordner ausgewählt werden";

    /// <inheritdoc/>
    public override string SelectItem(string name) => Invariant($"{name} auswählen");

    /// <inheritdoc/>
    public override string SkippedDuplicatePaths(int count) => count == 1
        ? "1 doppelter Pfad war bereits in der Liste und wurde übersprungen."
        : Invariant($"{DisplayFormat.Count(count)} doppelte Pfade waren bereits in der Liste und wurden übersprungen.");

    /// <inheritdoc/>
    public override string AllFiles => "Alle Dateien";

    /// <inheritdoc/>
    public override string PathMissing(string path) => Invariant($"{path} existiert nicht.");

    /// <inheritdoc/>
    public override string FileName => "Dateiname";

    /// <inheritdoc/>
    public override string Folder => "Ordner";

    /// <inheritdoc/>
    public override string FileButton => "Datei…";

    /// <inheritdoc/>
    public override string FolderButton => "Ordner…";

    /// <inheritdoc/>
    public override string AddFileTip => "Datei hinzufügen";

    /// <inheritdoc/>
    public override string AddFolderTip => "Ordner hinzufügen";

    /// <inheritdoc/>
    public override string ChooseFileTip => "Datei auswählen";

    /// <inheritdoc/>
    public override string ChooseFolderTip => "Ordner auswählen";

    /// <inheritdoc/>
    public override string ChooseNewFileTip => "Speicherort auswählen";

    /// <inheritdoc/>
    public override string PathPlaceholder => "Pfad eingeben oder auswählen";

    /// <inheritdoc/>
    public override string Add => "Hinzufügen";

    /// <inheritdoc/>
    public override string EnterValueFirst => "Zuerst einen Wert eingeben";

    /// <inheritdoc/>
    public override string MoveUp => "Nach oben";

    /// <inheritdoc/>
    public override string MoveDown => "Nach unten";

    /// <inheritdoc/>
    public override string AlreadyFirstEntry => "Bereits der erste Eintrag";

    /// <inheritdoc/>
    public override string AlreadyLastEntry => "Bereits der letzte Eintrag";

    /// <inheritdoc/>
    public override string Remove => "Entfernen";

    /// <inheritdoc/>
    public override string DuplicateEntry(string entry) => Invariant($"{entry} steht schon in der Liste.");

    /// <inheritdoc/>
    public override string RelativePath(string entry) => Invariant($"{entry} ist kein vollständiger Pfad.");

    /// <inheritdoc/>
    public override string DiscardChanges => "Änderungen verwerfen?";

    /// <inheritdoc/>
    public override string DiscardStatement => "Die in diesem Formular geänderten Werte gehen verloren.";

    /// <inheritdoc/>
    public override string Discard => "Verwerfen";

    /// <inheritdoc/>
    public override string KeepEditing => "Weiter bearbeiten";

    /// <inheritdoc/>
    public override string DestructiveAction => "Das lässt sich nicht rückgängig machen.";

    /// <inheritdoc/>
    public override string On => "Ein";

    /// <inheritdoc/>
    public override string Off => "Aus";

    #endregion

    #region Lists and clipboard

    /// <inheritdoc/>
    public override string ListEmpty => "Keine Zeilen";

    /// <inheritdoc/>
    public override string ListLoading => "Zeile wird geladen";

    /// <inheritdoc/>
    public override string ListReadFailed(string reason) => Invariant($"Zeilen konnten nicht gelesen werden: {reason}");

    /// <inheritdoc/>
    public override string ListRetry => "Erneut versuchen";

    /// <inheritdoc/>
    public override string ListGoTo => "Gehe zu Zeile";

    /// <inheritdoc/>
    public override string ListGoToRange(long count) => Invariant($"Geben Sie eine Zeile von 1 bis {count:N0} ein.");

    /// <inheritdoc/>
    public override string ListSelected(long count) => Invariant($"{count:N0} ausgewählt");

    /// <inheritdoc/>
    public override string ListSelectionLeft(long count) => count == 1
        ? "1 ausgewählte Zeile ist nicht mehr in der Liste"
        : Invariant($"{count:N0} ausgewählte Zeilen sind nicht mehr in der Liste");

    /// <inheritdoc/>
    public override string ListRowOf(long row, long count) => Invariant($"Zeile {row:N0} von {count:N0}");

    /// <inheritdoc/>
    public override string Copy => "Kopieren";

    /// <inheritdoc/>
    public override string CopyTextEntry => "Text";

    /// <inheritdoc/>
    public override string RowHeader(long row) => Invariant($"Zeile {row:N0}");

    /// <inheritdoc/>
    public override string CharacterCount(long count) => Invariant($"{count:N0} Z.");

    /// <inheritdoc/>
    public override string RowCount(long count) => Invariant($"{count:N0} Zeilen");

    /// <inheritdoc/>
    public override string ActionDone(string action) => Invariant($"{action}: erledigt");

    /// <inheritdoc/>
    public override string MoreActions => "Mehr";

    /// <inheritdoc/>
    public override string MoreActionsTip => "Weitere Aktionen";

    /// <inheritdoc/>
    public override string ListCopied(long count) => count == 1
        ? "1 Zeile kopiert."
        : Invariant($"{count:N0} Zeilen kopiert.");

    /// <inheritdoc/>
    public override string ClipboardWriteFailed => "Der Browser hat das Schreiben in die Zwischenablage abgelehnt.";

    /// <inheritdoc/>
    public override string Paste => "Einfügen";

    /// <inheritdoc/>
    public override string PasteNeedsUserAction => "Die Zwischenablage wird nur gelesen, wenn Sie auf Einfügen klicken.";

    /// <inheritdoc/>
    public override string ClipboardReadFailed => "Der Browser hat das Lesen der Zwischenablage abgelehnt.";

    /// <inheritdoc/>
    public override string ClipboardEmpty => "Die Zwischenablage enthält keinen Text.";

    /// <inheritdoc/>
    public override string PasteInvalidText => "Der Text der Zwischenablage ist kein gültiges UTF-8.";

    /// <inheritdoc/>
    public override string ListColumnWidth(string title) => Invariant($"Breite von {title}");

    /// <inheritdoc/>
    public override string ListSortBy => "Sortieren nach";

    /// <inheritdoc/>
    public override string ListSortAscending => "Aufsteigend";

    /// <inheritdoc/>
    public override string ListSortDescending => "Absteigend";

    /// <inheritdoc/>
    public override string EntryShowDetails => "Einzelheiten zeigen";

    /// <inheritdoc/>
    public override string EntryHideDetails => "Einzelheiten ausblenden";

    /// <inheritdoc/>
    public override string EntryFailedWord => "fehlgeschlagen";

    /// <inheritdoc/>
    public override string EntryFailed => "Dieser Eintrag kann nicht angezeigt werden.";

    /// <inheritdoc/>
    public override string FilterPlaceholder => "Filter";

    /// <inheritdoc/>
    public override string FilterMode(string mode) => Invariant($"Filtermodus: {mode}");

    /// <inheritdoc/>
    public override string FilterModes => "Filtermodi";

    /// <inheritdoc/>
    public override string FilterContains => "Enthält";

    /// <inheritdoc/>
    public override string FilterStartsWith => "Beginnt mit";

    /// <inheritdoc/>
    public override string FilterEndsWith => "Endet mit";

    /// <inheritdoc/>
    public override string FilterPattern => "Muster";

    /// <inheritdoc/>
    public override string FilterPatternTip => "Ein regulärer Ausdruck; Groß- und Kleinschreibung zählen nicht";

    /// <inheritdoc/>
    public override string NarrowClear => "Filter aufheben";

    /// <inheritdoc/>
    public override string NarrowClearTip => "Wieder alle Einträge zeigen";

    /// <inheritdoc/>
    public override string NothingNarrowed => "Nichts ist gefiltert";

    /// <inheritdoc/>
    public override string Hidden(long count) => Invariant($"{DisplayFormat.Count(count)} ausgeblendet");

    /// <inheritdoc/>
    public override string NarrowTool => "Filter";

    /// <inheritdoc/>
    public override string NoMatch(string entries) => Invariant($"Keine {entries} passen; heben Sie den Filter auf, um alle zu sehen.");

    /// <inheritdoc/>
    public override string MoreChoices(int count) => count == 1
        ? "1 weitere — filtern Sie, um sie zu erreichen"
        : Invariant($"{DisplayFormat.Count(count)} weitere — filtern Sie, um sie zu erreichen");

    #endregion

    #region Settings page and profiles

    /// <inheritdoc/>
    public override string SettingsScopes => "Bereiche der Einstellungen";

    /// <inheritdoc/>
    public override string ApplicationTab => "Anwendung";

    /// <inheritdoc/>
    public override string ProfileTab => "Profil";

    /// <inheritdoc/>
    public override string ProfileScopeTip(string activeProfile) =>
        Invariant($"Werte gelten für das aktive Profil ({activeProfile}).");

    /// <inheritdoc/>
    public override string ApplicationScopeTip => "Werte gelten für jedes Profil dieser Anwendung.";

    /// <inheritdoc/>
    public override string InstanceScopeTip => "Werte gelten nur für diese Instanz.";

    /// <inheritdoc/>
    public override string ThemeDark => "Dunkel";

    /// <inheritdoc/>
    public override string ThemeLight => "Hell";

    /// <inheritdoc/>
    public override string SearchSettings => "Einstellungen durchsuchen";

    /// <inheritdoc/>
    public override string SearchPlaceholder => "Name, Beschreibung oder Schlüssel";

    /// <inheritdoc/>
    public override string ExpandAll => "Alle aufklappen";

    /// <inheritdoc/>
    public override string AllGroupsExpanded => "Alle Gruppen sind bereits aufgeklappt";

    /// <inheritdoc/>
    public override string CollapseAll => "Alle zuklappen";

    /// <inheritdoc/>
    public override string AllGroupsCollapsed => "Alle Gruppen sind bereits zugeklappt";

    /// <inheritdoc/>
    public override string NoGroupsToToggle => "Keine Gruppen zum Auf- oder Zuklappen";

    /// <inheritdoc/>
    public override string Limits => "Grenzen";

    /// <inheritdoc/>
    public override string Edited(int count) => Invariant($"{count} geändert");

    /// <inheritdoc/>
    public override string EditedInTab(int count) => Invariant($"{count} in diesem Reiter geändert");

    /// <inheritdoc/>
    public override string NothingEdited => "In diesem Reiter ist nichts geändert";

    /// <inheritdoc/>
    public override string Apply => "Übernehmen";

    /// <inheritdoc/>
    public override string RestoreDefault => "Standard wiederherstellen";

    /// <inheritdoc/>
    public override string AlreadyDefault => "Der Wert ist der Standard";

    /// <inheritdoc/>
    public override string StateEdited => "geändert";

    /// <inheritdoc/>
    public override string StateInvalid => "ungültig";

    /// <inheritdoc/>
    public override string StateWaitingForReset => "wartet auf Zurücksetzen";

    /// <inheritdoc/>
    public override string StateWaitingForRestart => "wartet auf Neustart";

    /// <inheritdoc/>
    public override string StateSetForThisRun => "für diesen Lauf gesetzt";

    /// <inheritdoc/>
    public override string Range => "Bereich";

    /// <inheritdoc/>
    public override string Default => "Standard";

    /// <inheritdoc/>
    public override string Scope => "Bereich";

    /// <inheritdoc/>
    public override string OffEffect => "Wenn aus";

    /// <inheritdoc/>
    public override string SettingsGroupsHint(int groups) => groups == 1
        ? "1 Gruppe"
        : Invariant($"{DisplayFormat.Count(groups)} Gruppen");

    /// <inheritdoc/>
    public override string SettingsHitsHint(int hits, int groups)
    {
        string groupText = groups == 1
            ? "1 Gruppe"
            : Invariant($"{DisplayFormat.Count(groups)} Gruppen");
        return DisplayFormat.Count(hits) + " Treffer in " + groupText;
    }

    /// <inheritdoc/>
    public override string NoSettingMatches(string search) => "Keine Einstellung passt zu „" + search + "“.";

    /// <inheritdoc/>
    public override string NoSettingsTab(string tab) => "Es gibt keinen Einstellungsreiter „" + tab + "“.";

    /// <inheritdoc/>
    public override string NoSettingsGroup(string group) => "Es gibt keine Einstellungsgruppe „" + group + "“.";

    /// <inheritdoc/>
    public override string SettingCount(int count) => count == 1
        ? "1 Einstellung"
        : Invariant($"{DisplayFormat.Count(count)} Einstellungen");

    /// <inheritdoc/>
    public override string DefaultIs(string value) => "Standard: " + value;

    /// <inheritdoc/>
    public override string RangeIs(string min, string max) => "Bereich: " + min + " bis " + max;

    /// <inheritdoc/>
    public override string ScaleShownNote => "Dieses Fenster zeigt {0}, weil es für {1} zu schmal ist.";

    /// <inheritdoc/>
    public override string RefusedApplyKeeps(string problem) => problem + " Übernehmen behält den alten Wert.";

    /// <inheritdoc/>
    public override string TabEdits(int count) => count == 1
        ? "1 Änderung wartet auf Übernehmen"
        : Invariant($"{DisplayFormat.Count(count)} Änderungen warten auf Übernehmen");

    /// <inheritdoc/>
    public override string BaseOwner => "Basis";

    /// <inheritdoc/>
    public override string TakeEffectAfterRestart(string keys) => Invariant($"{keys} wirken nach einem Neustart.");

    /// <inheritdoc/>
    public override string TakeEffectAfterReset(string keys, string instance) => Invariant($"{keys} wirken nach dem Zurücksetzen von {instance}.");

    /// <inheritdoc/>
    public override string TakeEffectAtNextReset(string keys) => Invariant($"{keys} wirken beim nächsten Zurücksetzen.");

    /// <inheritdoc/>
    public override string ResetInstance(string instance) => instance + " zurücksetzen";

    /// <inheritdoc/>
    public override string ActivationRestart => "Wirkt nach einem Neustart";

    /// <inheritdoc/>
    public override string ActivationAfter(string action) => "Wirkt nach: " + action;

    /// <inheritdoc/>
    public override string ActivationNextReset => "Wirkt beim nächsten Zurücksetzen";

    /// <inheritdoc/>
    public override string Token => "Zugangstoken";

    /// <inheritdoc/>
    public override string TokenMemoryOnly => "Existiert nur, solange die Anwendung läuft";

    /// <inheritdoc/>
    public override string ShowToken => "Zeigen";

    /// <inheritdoc/>
    public override string CopyToken => "Kopieren";

    /// <inheritdoc/>
    public override string RotateToken => "Erneuern";

    /// <inheritdoc/>
    public override string RotateTokenTitle => "Zugangstoken erneuern?";

    /// <inheritdoc/>
    public override string RotateStatement =>
        "Agenten mit dem alten Token verlieren den Zugang, und jedes andere Fenster muss das neue Token eingeben.";

    /// <inheritdoc/>
    public override string Profiles => "Profile";

    /// <inheritdoc/>
    public override string Current => "aktiv";

    /// <inheritdoc/>
    public override string ProfileIsActive => "Dieses Profil ist aktiv";

    /// <inheritdoc/>
    public override string SwitchToProfile(string name) => "Zu Profil " + name + " wechseln";

    /// <inheritdoc/>
    public override string RenameProfile(string name) => "Profil " + name + " umbenennen";

    /// <inheritdoc/>
    public override string DeleteProfile(string name) => "Profil " + name + " löschen";

    /// <inheritdoc/>
    public override string Create => "Anlegen";

    /// <inheritdoc/>
    public override string CopyFrom => "Kopieren von";

    /// <inheritdoc/>
    public override string None => "keins";

    /// <inheritdoc/>
    public override string ProfileName => "Profilname";

    /// <inheritdoc/>
    public override string Delete => "Löschen";

    /// <inheritdoc/>
    public override string DeleteProfileTitle(string name) => Invariant($"Profil {name} löschen?");

    /// <inheritdoc/>
    public override string DeleteProfileStatement => "Seine Einstellungen werden aus dem Einstellungsordner gelöscht.";

    /// <inheritdoc/>
    public override string ManageProfiles => "Profile verwalten";

    /// <inheritdoc/>
    public override string ProfileExplanationWithPlugins =>
        "Profile speichern persönliche Einstellungen wie Darstellung und Layout getrennt. "
        + "Anwendungsweite Einstellungen, Plugins, das Dashboard und das Befehlsprotokoll gelten für alle Profile gemeinsam.";

    /// <inheritdoc/>
    public override string ProfileExplanationWithoutPlugins =>
        "Profile speichern persönliche Einstellungen wie Darstellung und Layout getrennt. "
        + "Anwendungsweite Einstellungen, das Dashboard und das Befehlsprotokoll gelten für alle Profile gemeinsam.";

    /// <inheritdoc/>
    public override string PendingDiscarded(int count, string active) => count == 1
        ? Invariant($"1 ausstehender Wert wurde verworfen, als Profil {active} aktiv wurde.")
        : Invariant($"{count} ausstehende Werte wurden verworfen, als Profil {active} aktiv wurde.");

    #endregion

    #region List pages and status items

    /// <inheritdoc/>
    public override string JobEnded => "Der Job ist beendet";

    /// <inheritdoc/>
    public override string JobStillRunning => "Der Job läuft noch";

    /// <inheritdoc/>
    public override string JobTextShortened(long kept, long original) =>
        Invariant($"gekürzt · {DisplayFormat.Count(kept)} von {DisplayFormat.Count(original)} Zeichen behalten · jobs.textLength");

    /// <inheritdoc/>
    public override string NoEndedJobs => "Keine beendeten Aufträge";

    /// <inheritdoc/>
    public override string JobCancelTip => "Diesen Auftrag abbrechen; sein Teilergebnis wird verworfen";

    /// <inheritdoc/>
    public override string JobRemoveTip => "Diesen Auftrag aus der Liste entfernen";

    /// <inheritdoc/>
    public override string ProgressNoTotal => "ohne Gesamtzahl";

    /// <inheritdoc/>
    public override string NoTotalTip => "Der Auftrag weiß nicht, wie viel noch fehlt";

    /// <inheritdoc/>
    public override string JobsHint => "Laufende zuerst, dann beendete, neueste zuerst · Fortschritt jede Viertelsekunde";

    /// <inheritdoc/>
    public override string JobsEmpty =>
        "Keine Aufträge. Gestartete Aufträge erscheinen hier; der Eintrag Aufträge der Seitenleiste zählt die laufenden.";

    /// <inheritdoc/>
    public override string JobsWord => "Aufträge";

    /// <inheritdoc/>
    public override string CommandsHint(string entries, string entrySize, long count) =>
        Invariant($"Neueste zuerst · behält die letzten {entries} Aufrufe, je {entrySize} · {DisplayFormat.Count(count)} jetzt");

    /// <inheritdoc/>
    public override string ParametersShortened(string kept, string original) =>
        Invariant($"gekürzt · {kept} von {original} behalten · Der Befehl lief mit seinen vollständigen Parametern.");

    /// <inheritdoc/>
    public override string CommandCopyParametersTip => "Die Parameter kopieren, wie das Protokoll sie behält";

    /// <inheritdoc/>
    public override string CommandsWord => "Aufrufe";

    /// <inheritdoc/>
    public override string ClearEndedIdle(long count) => count == 1
        ? "1 beendeten Auftrag entfernen (fragt noch einmal)"
        : Invariant($"{DisplayFormat.Count(count)} beendete Aufträge entfernen (fragt noch einmal)");

    /// <inheritdoc/>
    public override string ClearEndedArmed(long count) => count == 1
        ? "Erneut klicken, um 1 beendeten Auftrag zu entfernen; laufende Aufträge bleiben"
        : Invariant($"Erneut klicken, um {DisplayFormat.Count(count)} beendete Aufträge zu entfernen; laufende Aufträge bleiben");

    /// <inheritdoc/>
    public override string Details => "Einzelheiten";

    /// <inheritdoc/>
    public override string MessageDetails => "Einzelheiten der Meldung";

    /// <inheritdoc/>
    public override string JobDetails => "Einzelheiten des Auftrags";

    /// <inheritdoc/>
    public override string ClearEndedJobs => "Beendete Aufträge entfernen";

    /// <inheritdoc/>
    public override string ClearEndedJobsTip => "Entfernt die Aufträge, die beendet sind";

    /// <inheritdoc/>
    public override string CommandDetails => "Einzelheiten des Befehls";

    /// <inheritdoc/>
    public override string PluginPathsTool => "Plugin-Pfade";

    /// <inheritdoc/>
    public override string PluginPathsToolTip => "Die Plugin-Pfade auf der Seite Einstellungen bearbeiten";

    /// <inheritdoc/>
    public override string ContributionKindWords(string kind, int count) => kind switch
    {
        "command" => OneOrMany(count, "Befehl", "Befehle"),
        "page" => OneOrMany(count, "Seite", "Seiten"),
        "popup" => OneOrMany(count, "Popup", "Popups"),
        "widget" => OneOrMany(count, "Widget", "Widgets"),
        "settings" => OneOrMany(count, "Einstellungsgruppe", "Einstellungsgruppen"),
        "status" => OneOrMany(count, "Statusfeld", "Statusfelder"),
        "statusitem" => OneOrMany(count, "Statuselement", "Statuselemente"),
        "menuentry" => OneOrMany(count, "Menüeintrag", "Menüeinträge"),
        "menusubmenu" => OneOrMany(count, "Untermenü", "Untermenüs"),
        "action" => OneOrMany(count, "Aktion", "Aktionen"),
        "subjectkind" => OneOrMany(count, "Gegenstandsart", "Gegenstandsarten"),
        "closeimpact" => OneOrMany(count, "Schließhinweis", "Schließhinweise"),
        "closingwork" => OneOrMany(count, "Abschlussaufgabe", "Abschlussaufgaben"),
        "welcome" => OneOrMany(count, "Willkommensinhalt", "Willkommensinhalte"),
        "texts" => OneOrMany(count, "Textsatz", "Textsätze"),
        _ => kind,
    };

    /// <inheritdoc/>
    public override string ContributionKindCount(string kind, int count) => Invariant(
        $"{count} {ContributionKindWords(kind, count)}");

    /// <inheritdoc/>
    /// <remarks>German nouns start with a capital letter already, so the words stand as they are.</remarks>
    public override string ContributionKindHeading(string kind, int count) => Invariant(
        $"{ContributionKindWords(kind, count)} · {count}");

    /// <inheritdoc/>
    public override string NoContributions => "keine Beiträge";

    /// <inheritdoc/>
    public override string MoreContributionKinds(int count) => Invariant($"+{count} weitere");

    /// <inheritdoc/>
    public override string DetailsClose => "Einzelheiten schließen";

    /// <inheritdoc/>
    public override string DetailsResize => "Höhe der Einzelheiten";

    /// <inheritdoc/>
    public override string DetailsResizeTip => "Ziehen oder Pfeiltasten: Höhe der Einzelheiten ändern";

    /// <inheritdoc/>
    public override string DetailsMaximize => "Die ganze Höhe für die Einzelheiten nutzen";

    /// <inheritdoc/>
    public override string DetailsRestore => "Der Liste ihren Platz zurückgeben";

    /// <inheritdoc/>
    public override string DetailsGone => "Diesen Eintrag gibt es nicht mehr.";

    /// <inheritdoc/>
    public override string DetailsNone => "Wählen Sie einen Eintrag, um seine Einzelheiten zu sehen.";

    /// <inheritdoc/>
    public override string CopyField(string label) => Invariant($"{label} kopieren");

    /// <inheritdoc/>
    public override string DetailsToolOpen => "Einzelheiten des gewählten Eintrags zeigen";

    /// <inheritdoc/>
    public override string DetailsToolClose => "Einzelheiten ausblenden";

    /// <inheritdoc/>
    public override string DetailsNeedSelection => "Wählen Sie zuerst einen Eintrag";

    /// <inheritdoc/>
    public override string ShowEntryDetails => "Einzelheiten dieses Eintrags zeigen";

    /// <inheritdoc/>
    public override string Fold(string name) => Invariant($"{name} zuklappen");

    /// <inheritdoc/>
    public override string Unfold(string name) => Invariant($"{name} aufklappen");

    /// <inheritdoc/>
    public override string JsonRootName => "Dokument";

    /// <inheritdoc/>
    public override string JsonMoreChildren(long count) => Invariant($"{DisplayFormat.Count(count)} weitere — Kopieren liefert den ganzen Text");

    /// <inheritdoc/>
    public override string ClearAll => "Alle leeren";

    /// <inheritdoc/>
    public override string ClearEnded => "Beendete entfernen";

    /// <inheritdoc/>
    public override string RunningJobs(int count) => count == 1
        ? "1 Auftrag"
        : Invariant($"{count} Aufträge");

    /// <inheritdoc/>
    public override string RunningJobsTip => "Wartende und laufende Aufträge";

    /// <inheritdoc/>
    public override string StatusIdle => "bereit";

    /// <inheritdoc/>
    public override string StatusBusy => "beschäftigt";

    /// <inheritdoc/>
    public override string StatusLive => "aktuell";

    /// <inheritdoc/>
    public override string StatusOk => "ok";

    /// <inheritdoc/>
    public override string StatusWarning => "Warnung";

    /// <inheritdoc/>
    public override string StatusError => "Fehler";

    /// <inheritdoc/>
    public override string StatusActivityTip => "Aktivität: beschäftigt, solange ein Auftrag wartet oder läuft";

    /// <inheritdoc/>
    public override string StatusProfileTip => "Aktives Profil: enthält persönliche Einstellungen; Wechsel im Anwendungsmenü";

    /// <inheritdoc/>
    public override string StatusLanguageTip => "Sprache";

    /// <inheritdoc/>
    public override string NoTotal => "Arbeitet, keine Gesamtzahl bekannt";

    /// <inheritdoc/>
    public override string PrescanSummary(int candidates, int inspected, int cached, int plugins, long milliseconds) =>
        Invariant($"{candidates} Dateien durchsucht ({inspected} geprüft, {cached} aus dem Zwischenspeicher), {plugins} Plugin-Assemblys, {milliseconds} ms.");

    /// <inheritdoc/>
    public override string RemovedNote(long removed, long keep) => removed == 1
        ? Invariant($"1 ältere Meldung wurde entfernt; die Liste behält die neuesten {DisplayFormat.Count(keep)} (messages.entries).")
        : Invariant($"{DisplayFormat.Count(removed)} ältere Meldungen wurden entfernt; die Liste behält die neuesten {DisplayFormat.Count(keep)} (messages.entries).");

    /// <inheritdoc/>
    public override string ConnectedAgents(int count) => count == 1
        ? "1 Agent"
        : Invariant($"{count} Agenten");

    /// <inheritdoc/>
    public override string ConnectedAgentsTitle => "Verbundene Agenten";

    /// <inheritdoc/>
    public override string NoAgents => "Kein Agent ist verbunden.";

    /// <inheritdoc/>
    public override string AgentConnectedSince => "Verbunden seit";

    /// <inheritdoc/>
    public override string AgentLastRequest => "Letzte Anfrage";

    /// <inheritdoc/>
    public override string AgentRequests(long count) => count == 1
        ? "1 Anfrage"
        : Invariant($"{DisplayFormat.Count(count)} Anfragen");

    /// <inheritdoc/>
    public override string MoreAgents(int count) => Invariant($"und {count} weitere; agents.list nennt alle");

    /// <inheritdoc/>
    public override string UnlistedAgents(int count) => count == 1
        ? "1 weiterer verbundener Agent ist nicht aufgeführt (agent.clientsListed)"
        : Invariant($"{count} weitere verbundene Agenten sind nicht aufgeführt (agent.clientsListed)");

    /// <inheritdoc/>
    public override string NoMessages => "Keine Meldungen";

    /// <inheritdoc/>
    public override string ClearMessagesIdle(long count) => count == 1
        ? "Die 1 Meldung leeren (fragt noch einmal); die Protokolldatei behält sie"
        : Invariant($"Alle {DisplayFormat.Count(count)} Meldungen leeren (fragt noch einmal); die Protokolldatei behält sie");

    /// <inheritdoc/>
    public override string ClearMessagesArmed(long count) => count == 1
        ? "Noch einmal klicken, um die 1 Meldung zu leeren; die Protokolldatei behält sie"
        : Invariant($"Noch einmal klicken, um alle {DisplayFormat.Count(count)} Meldungen zu leeren; die Protokolldatei behält sie");

    /// <inheritdoc/>
    public override string ClearCancelTip => "Leeren abbrechen; alles behalten";

    /// <inheritdoc/>
    public override string ReturnedMark => "neu";

    /// <inheritdoc/>
    public override string ReturnedMarkTip => "Nach dem Löschen erneut eingetroffen";

    /// <inheritdoc/>
    public override string MessagesHint => "Neueste zuerst · Anzahlen folgen innerhalb einer Sekunde · erstes und letztes Eintreffen";

    /// <inheritdoc/>
    public override string ArrivalTip => "Erstes · letztes Eintreffen";

    /// <inheritdoc/>
    public override string FactNameCount => "Anzahl";

    /// <inheritdoc/>
    public override string FactNameArrivals => "Erste · letzte";

    /// <inheritdoc/>
    public override string FactNameDuration => "Dauer";

    /// <inheritdoc/>
    public override string FactNameTime => "Zeit";

    /// <inheritdoc/>
    public override string FactNameOrigin => "Herkunft";

    /// <inheritdoc/>
    public override string MessagesEmpty =>
        "Keine Meldungen. Neue erscheinen hier; der Eintrag Meldungen der Seitenleiste zählt Fehler und Warnungen.";

    /// <inheritdoc/>
    public override string MessagesWord => "Meldungen";

    /// <inheritdoc/>
    public override string CopyAllMessages => "Alle kopieren";

    /// <inheritdoc/>
    public override string CopyAllMessagesTip => "Alle Meldungen kopieren, eine Zeile je Meldung";

    /// <inheritdoc/>
    public override string MessageDeleteTip => "Diese Meldung löschen; die nächste gleiche Meldung beginnt einen neuen Eintrag";

    /// <inheritdoc/>
    public override string MessageDeleted => "Meldung gelöscht · die nächste gleiche Meldung beginnt einen neuen Eintrag";

    /// <inheritdoc/>
    public override string CopiedLines(long count) => count == 1
        ? "1 Zeile kopiert"
        : Invariant($"{DisplayFormat.Count(count)} Zeilen kopiert");

    /// <inheritdoc/>
    public override string Word(string word) => word switch
    {
        "rest" => "REST",
        "mcp" => "MCP",
        "cli" => "Befehlszeile",
        "ui" => "Fenster",
        "error" => "Fehler",
        "warning" => "Warnung",
        "info" => "Info",
        "pending" => "wartend",
        "running" => "läuft",
        "completed" => "fertig",
        "cancelled" => "abgebrochen",
        "failed" => "fehlgeschlagen",
        "waiting" => "wartet",
        "starting" => "startet",
        "loaded" => "geladen",
        "skipped" => "übersprungen",
        "ok" => "ok",
        "refused" => "abgelehnt",
        "shutdown" => "beim Beenden gestoppt",
        "superseded" => "ersetzt",
        "builtIn" => "eingebaut",
        "application" => "Anwendung",
        "setting" => "Einstellung",
        _ => word,
    };

    /// <inheritdoc/>
    public override string Column(string column) => column switch
    {
        "type" => "Art",
        "count" => "Anzahl",
        "first" => "Erstes",
        "last" => "Letztes",
        "source" => "Quelle",
        "instance" => "Instanz",
        "text" => "Text",
        "exception" => "Ausnahme",
        "stack" => "Aufrufliste",
        "name" => "Name",
        "description" => "Beschreibung",
        "owner" => "Besitzer",
        "state" => "Zustand",
        "endReason" => "Endgrund",
        "progress" => "Fortschritt",
        "rate" => "Rate",
        "created" => "Angelegt",
        "started" => "Gestartet",
        "ended" => "Beendet",
        "duration" => "Dauer",
        "status" => "Status",
        "failure" => "Fehlerursache",
        "reason" => "Grund",
        "sequence" => "Nr.",
        "time" => "Zeit",
        "origin" => "Herkunft",
        "target" => "Ziel",
        "command" => "Befehl",
        "message" => "Meldung",
        "job" => "Auftrag",
        "outcome" => "Ergebnis",
        "parameters" => "Parameter",
        "uiName" => "Plugin",
        "version" => "Version",
        "requiresHost" => "Braucht Host",
        "kinds" => "Arten",
        "path" => "Pfad",
        "license" => "Lizenz",
        "contributions" => "Beiträge",
        "faults" => "Fehler",
        "loadTime" => "Ladezeit",
        _ => column,
    };

    /// <inheritdoc/>
    public override string? FieldTip(string page, string field) => (page, field) switch
    {
        (BasePages.MessagesId, "count") =>
            "Zählt das Eintreffen gleicher Meldungen: eine gleiche Meldung zählt zu diesem Eintrag, statt einen neuen zu beginnen",
        (BasePages.MessagesId, "first") => "Wann die erste der gleichen Meldungen eintraf",
        (BasePages.MessagesId, "last") => "Wann die letzte der gleichen Meldungen eintraf",
        (BasePages.MessagesId, "source") => "Wer die Meldung gab: die Anwendung, ein Plugin oder ein Teil der Basis",
        (BasePages.MessagesId, "instance") => "Die Instanz, zu der die Meldung gehört: ihre Art, ihre Nummer und ihr Name",
        (BasePages.MessagesId, "exception") => "Die Kette der Ausnahmen, Typ und Meldung je Ebene; ihre Aufrufliste folgt darunter",
        (BasePages.MessagesId, "stack") => "Die Aufrufliste der Ausnahme: wo im Code sie geschah",
        (BasePages.JobsId, "owner") => "Wer den Auftrag gestartet hat",
        (BasePages.JobsId, "rate") => "Wie viel der Auftrag je Sekunde zählt, in seiner Einheit",
        (BasePages.JobsId, "count") => "Was der Auftrag bisher gezählt hat, mit seiner Summe, wenn er sie kennt",
        (BasePages.CommandsId, "origin") => "Woher der Aufruf kam: das Fenster, REST, MCP oder die Befehlszeile",
        (BasePages.CommandsId, "duration") => "Vom Absenden des Aufrufs bis zu seiner Antwort",
        (BasePages.CommandsId, "target") => "Die Instanz, an die der Aufruf ging, wie der Aufrufer sie angab",
        (BasePages.CommandsId, "outcome") => "Wie der Aufruf endete, mit dem Fehlercode, wenn er nicht ok endete",
        (BasePages.PluginsId, "requiresHost") => "Die Host-Versionen, die das Plugin zum Laden braucht",
        (BasePages.PluginsId, "origin") =>
            "Woher das Plugin kam: in die Anwendung eingebaut, ein Plugin-Ordner der Anwendung oder die Einstellung plugins.paths",
        (BasePages.PluginsId, "faults") =>
            "Eingedämmte Fehler seit dem Start: Ausnahmen und Zeitüberschreitungen von Aufrufen in das Plugin; Ablehnungen zählen nicht",
        _ => null,
    };

    /// <inheritdoc/>
    public override string LicenseColumn(string column) => column switch
    {
        "name" => "Name",
        "version" => "Version",
        "license" => "Lizenz",
        "holder" => "Inhaber",
        "link" => "Link",
        "requiredBy" => "Benötigt von",
        _ => column,
    };

    /// <inheritdoc/>
    public override string LicenseHeading(string column) => column == "holder"
        ? "Urheberrechtsinhaber"
        : LicenseColumn(column);

    #endregion

    #region Dashboard and widgets

    /// <inheritdoc/>
    public override string DashboardTitle => "Dashboard";

    /// <inheritdoc/>
    public override string DashboardDescription => "Widgets in einem anpassbaren Arbeitsbereich anordnen und ansehen";

    /// <inheritdoc/>
    public override string AddWidget => "Widget hinzufügen";

    /// <inheritdoc/>
    public override string DashboardMenu => "Dashboard-Menü";

    /// <inheritdoc/>
    public override string ResetLayout => "Layout zurücksetzen";

    /// <inheritdoc/>
    public override string ResetLayoutTitle => "Dashboard zurücksetzen?";

    /// <inheritdoc/>
    public override string ResetLayoutStatement => "Jedes Widget kehrt zum Standardlayout der Anwendung zurück.";

    /// <inheritdoc/>
    public override string ExportToFile => "In Datei exportieren";

    /// <inheritdoc/>
    public override string CopyLayout => "Layout kopieren";

    /// <inheritdoc/>
    public override string ImportFromFile => "Aus Datei importieren";

    /// <inheritdoc/>
    public override string PasteLayout => "Layout einfügen";

    /// <inheritdoc/>
    public override string UndoImport => "Import rückgängig machen";

    /// <inheritdoc/>
    public override string ImportLayoutTitle => "Dieses Layout importieren?";

    /// <inheritdoc/>
    public override string ImportLayout => "Importieren";

    /// <inheritdoc/>
    public override string ImportQuestion(int goes, int comes, int hidden)
    {
        string go = goes == 1
            ? "1 Widget geht"
            : Invariant($"{goes} Widgets gehen");
        string come = comes == 1
            ? "1 kommt"
            : Invariant($"{comes} kommen");
        string shown = hidden switch
        {
            0 => string.Empty,
            1 => ", 1 kann nicht angezeigt werden",
            _ => Invariant($", {hidden} können nicht angezeigt werden"),
        };
        return Invariant($"{go}, {come}{shown}.");
    }

    /// <inheritdoc/>
    public override string LayoutExported(string path) => Invariant($"Layout nach {path} exportiert.");

    /// <inheritdoc/>
    public override string LayoutCopied => "Layout kopiert.";

    /// <inheritdoc/>
    public override string LayoutAboveImportLimit(string size, string limit) =>
        Invariant($"Mit {size} ist es größer als ui.layoutImportSize ({limit}): ein Import würde es ablehnen.");

    /// <inheritdoc/>
    public override string LayoutImported(int warnings) => warnings switch
    {
        0 => "Layout importiert.",
        1 => "Layout importiert; 1 Warnung auf der Seite Meldungen.",
        _ => Invariant($"Layout importiert; {warnings} Warnungen auf der Seite Meldungen."),
    };

    /// <inheritdoc/>
    public override string ImportUndone => "Import rückgängig gemacht.";

    /// <inheritdoc/>
    public override string NoImportToUndo => "Es gibt keinen Import, der rückgängig gemacht werden kann.";

    /// <inheritdoc/>
    public override string DashboardEmpty => "Keine Widgets. Fügen Sie eines mit Widget hinzufügen hinzu.";

    /// <inheritdoc/>
    public override string MoveLeft(string title) => Invariant($"{title} nach links");

    /// <inheritdoc/>
    public override string MoveRight(string title) => Invariant($"{title} nach rechts");

    /// <inheritdoc/>
    public override string Detach(string title) => Invariant($"{title} in eigenem Fenster zeigen");

    /// <inheritdoc/>
    public override string CloseWidget(string title) => Invariant($"{title} schließen");

    /// <inheritdoc/>
    public override string CloseWidgetQuestion(string title) => Invariant($"{title} schließen?");

    /// <inheritdoc/>
    public override string CloseWidgetStatement => "Das Widget und seine Einstellungen werden vom Dashboard entfernt.";

    /// <inheritdoc/>
    public override string AlreadyFirst => "Bereits die erste Spalte";

    /// <inheritdoc/>
    public override string AlreadyLast => "Bereits die letzte Spalte";

    /// <inheritdoc/>
    public override string WidgetMenu(string title) => Invariant($"Bedienelemente von {title}");

    /// <inheritdoc/>
    public override string WidgetColor => "Widget-Farbe";

    /// <inheritdoc/>
    public override string ColorNone => "Keine";

    /// <inheritdoc/>
    public override string ColorBlue => "Blau";

    /// <inheritdoc/>
    public override string ColorGreen => "Grün";

    /// <inheritdoc/>
    public override string ColorYellow => "Gelb";

    /// <inheritdoc/>
    public override string ColorOrange => "Orange";

    /// <inheritdoc/>
    public override string ColorRed => "Rot";

    /// <inheritdoc/>
    public override string ColorPurple => "Lila";

    /// <inheritdoc/>
    public override string ColorTeal => "Petrol";

    /// <inheritdoc/>
    public override string ColorGray => "Grau";

    /// <inheritdoc/>
    public override string ColorPink => "Rosa";

    /// <inheritdoc/>
    public override string ColorOlive => "Oliv";

    /// <inheritdoc/>
    public override string ResizeBetween(string left, string right) => Invariant($"Breite zwischen {left} und {right}");

    /// <inheritdoc/>
    public override string ChooserCount(int shown, int total) => Invariant($"{shown}/{total}");

    /// <inheritdoc/>
    public override string ChooserTip(int shown, int total) => total == 1
        ? Invariant($"{shown} von 1 Widget sichtbar")
        : Invariant($"{shown} von {total} Widgets sichtbar");

    /// <inheritdoc/>
    public override string NoWidgets => "Kein Widget auf dem Dashboard";

    /// <inheritdoc/>
    public override string ChooserShown => "sichtbar";

    /// <inheritdoc/>
    public override string ChooseWidget => "Widget wählen";

    /// <inheritdoc/>
    public override string WidgetFailed(string title) => Invariant($"{title} konnte nicht angezeigt werden.");

    /// <inheritdoc/>
    public override string WidgetRetry => "Erneut versuchen";

    /// <inheritdoc/>
    public override string WidgetTypeMissing(string typeId) =>
        Invariant($"Dieses Widget braucht {typeId}, das nicht geladen ist. Es bleibt im Layout.");

    /// <inheritdoc/>
    public override string DetachedStatus(string? status) => string.IsNullOrEmpty(status)
        ? "Abgelöst"
        : Invariant($"Abgelöst · {status}");

    /// <inheritdoc/>
    public override string ReturnWidget => "Zurückholen";

    /// <inheritdoc/>
    public override string WindowBlocked => "Der Browser hat das neue Fenster blockiert. Das Widget bleibt auf dem Dashboard.";

    /// <inheritdoc/>
    public override string ShowWindow => "Fenster zeigen";

    /// <inheritdoc/>
    public override string WidgetBackOnDashboard(string title) => Invariant($"{title} ist wieder auf dem Dashboard.");

    /// <inheritdoc/>
    public override string DetachAgain => "Erneut ablösen";

    /// <inheritdoc/>
    public override string WidgetGone => "Dieses Widget wurde geschlossen.";

    /// <inheritdoc/>
    public override string AcceptLicensesFirst => "Akzeptieren Sie zuerst die Lizenzen im Hauptfenster.";

    /// <inheritdoc/>
    public override string DetachedWindowTitle(string name, long widget) => Invariant($"{name} - Widget {widget}");

    #endregion

    #region Desktop window

    /// <inheritdoc/>
    public override string CloseTitle(string name) => Invariant($"{name} schließen?");

    /// <inheritdoc/>
    public override string CloseNothingElse => "Sonst ist nichts betroffen.";

    /// <inheritdoc/>
    public override string CloseConfirm => "Schließen";

    /// <inheritdoc/>
    public override string CloseKeepOpen => "Offen lassen";

    /// <inheritdoc/>
    public override string CloseQuestionTitle => "Anwendung schließen";

    /// <inheritdoc/>
    public override string CloseRunningJobs(int count) => count == 1
        ? "1 laufender Auftrag"
        : Invariant($"{DisplayFormat.Count(count)} laufende Aufträge");

    /// <inheritdoc/>
    public override string JobsCancelled => "Beim Schließen der Anwendung abgebrochen.";

    /// <inheritdoc/>
    public override string Agents(int count) => count == 1
        ? "1 Agent"
        : Invariant($"{DisplayFormat.Count(count)} Agenten");

    /// <inheritdoc/>
    public override string AgentConnectionsClose => "Die Verbindung wird geschlossen; spätere Aufrufe schlagen fehl.";

    /// <inheritdoc/>
    public override string OtherWindows(int count) => count == 1
        ? "1 weiteres Fenster"
        : Invariant($"{DisplayFormat.Count(count)} weitere Fenster");

    /// <inheritdoc/>
    public override string Windows(int count) => count == 1
        ? "1 Fenster"
        : Invariant($"{DisplayFormat.Count(count)} Fenster");

    /// <inheritdoc/>
    public override string WindowsClose => "Mit der Anwendung geschlossen.";

    /// <inheritdoc/>
    public override string WouldBeLost => "Ginge verloren";

    /// <inheritdoc/>
    public override string EditsOnTab(int count, string tab) => count == 1
        ? Invariant($"1 nicht übernommene Änderung in {tab}")
        : Invariant($"{DisplayFormat.Count(count)} nicht übernommene Änderungen in {tab}");

    /// <inheritdoc/>
    public override string ReviewTab => "Ansehen";

    /// <inheritdoc/>
    public override string SavedAtNextStart => "Gespeichert und beim nächsten Start wiederhergestellt";

    /// <inheritdoc/>
    public override string SavedOpenPage => "Die offene Seite";

    /// <inheritdoc/>
    public override string SavedDashboardLayout => "Das Dashboard-Layout";

    /// <inheritdoc/>
    public override string SavedDetailsHeights => "Die Höhen der Einzelheiten-Bereiche";

    /// <inheritdoc/>
    public override string SavedAppliedSettings => "Übernommene Einstellungen";

    /// <inheritdoc/>
    public override string SavedAppearance => "Das Erscheinungsbild";

    #endregion
}
