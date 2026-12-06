// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// The base settings of the application scope that are no limits, and the groups every owner of the application scope
/// shares.
/// Registration order: every group first, with its UI name, then the limits and settings, so that no member creates a
/// group
/// implicitly with its raw key prefix as UI name. Immutable static data; thread-safe.
/// </summary>
internal static class BaseSettings
{
    #region Keys

    /// <summary>Key of the switch of the log file.</summary>
    internal const string LogFileEnabled = "log.fileEnabled";

    /// <summary>Key of the switch of the command journal.</summary>
    internal const string CommandsJournalEnabled = "commands.journalEnabled";

    /// <summary>Key of the switch that keeps the stack trace of an exception in its message (off by default).</summary>
    /// <remarks>The hub reads it once per new entry with an exception (<see cref="Messages.MessageHub"/>); the log file
    /// keeps the
    /// stack trace either way.</remarks>
    internal const string MessagesStackTraces = "messages.stackTraces";

    #endregion

    #region Groups

    /// <summary>The groups of the application scope with their UI names and descriptions; the one list of shared
    /// groups.</summary>
    private static readonly (string Name, string UiName, string Description)[] _Groups =
    [
        ("plugins", "Plugins", "Plugin loading."),
        ("commands", "Commands", "Commands, their queues, their log, and the command journal."),
        ("messages", "Messages", "The message list."),
        ("log", "Log", "The log file."),
        ("jobs", "Jobs", "Background jobs."),
        ("agent", "Agent", "Requests and connections of agents."),
        ("access", "Agent access", "How agents and browsers get access."),
        ("ui", "User interface", "Popups, widgets, lists, the clipboard, and the saved UI state."),
        ("licenses", "Licenses", "The license inventory."),
        (SettingsLimits.Group, "Settings", "The limits of the settings files."),
        ("app", "Application", "The application host."),
    ];

    /// <summary>Registers every group of the application scope with its UI name, before any limit or setting.</summary>
    /// <param name="manager">The application settings manager.</param>
    /// <param name="plugins">Whether plugins are enabled; when <see langword="false"/>, the <c>plugins</c> group is
    /// omitted.</param>
    /// <remarks>Each group is registered only when <c>GetGroup(name)</c> is null (the plugin loader may have registered
    /// <c>plugins</c>, and <c>RegisterGroup</c> throws for a name that exists). Call once per manager, from the build
    /// thread.</remarks>
    internal static void RegisterGroups(SettingsManager manager, bool plugins = true)
    {
        ArgumentNullException.ThrowIfNull(manager);
        foreach ((string name, string uiName, string description) in _Groups)
        {
            if (!plugins && string.Equals(name, "plugins", StringComparison.Ordinal))
            {
                continue;
            }

            if (manager.GetGroup(name) is null)
            {
                manager.RegisterGroup(name, uiName, description);
            }
        }
    }

    #endregion

    #region Application settings

    /// <summary>Registers the base settings of the application scope on <paramref name="registrar"/>; the groups
    /// exist.</summary>
    /// <param name="registrar">The registrar of the application settings manager.</param>
    /// <param name="networkPathsDefault">Default value of <c>access.networkPaths</c> (off unless the application opts
    /// in).</param>
    internal static void RegisterApplication(SettingsRegistrar registrar, bool networkPathsDefault = false)
    {
        // Registered before Load: no stored value is read yet, so the result carries no warning to report.
        _ = registrar.RegisterSetting(Setting.Bool(LogFileEnabled, "Write a log file", "log", true,
            "Writes messages and diagnostic output to a log file in the settings folder.", SettingActivation.Immediate));

        // Off by default: the journal holds what the person did, with every parameter that is not a secret.
        _ = registrar.RegisterSetting(Setting.Bool(CommandsJournalEnabled, "Record a command journal", "commands", false,
            "Records every successful changing command in a journal file that can be replayed.", SettingActivation.Immediate));

        // Security: off by default, because stack frames name files, folders, and user names, and the message list
        // shows them in the
        // UI, in Copy, and to agents. The log file keeps them either way for diagnosis; the switch takes effect for the
        // next entry.
        _ = registrar.RegisterSetting(Setting.Bool(MessagesStackTraces, "Keep stack traces", "messages", false,
            "Keep the stack trace of an exception in its message. Stack traces name files, folders, and user names. The log file keeps them either way.",
            SettingActivation.Immediate));

        // Agent file access: open by default (the requirement); turned on, agents read and write files only in the
        // listed folders,
        // and an empty list refuses every agent path. Agents cannot change these keys themselves (settings.set refuses
        // access.*).
        _ = registrar.RegisterSetting(Setting.Bool(AccessRestrictAgentFiles, "Restrict agent file access", "access", false,
            "Open by default. When on, agents read and write files only in the folders listed below.", SettingActivation.Immediate));
        _ = registrar.RegisterSetting(Setting.PathArray(ValueRules.AgentReadFolders, "Folders agents may read", "access", [],
            SettingPathKind.Folder, description: "Absolute folder paths whose files agents may read.",
            activation: SettingActivation.Immediate,
            placeholder: OperatingSystem.IsWindows()
                ? @"e.g. C:\data\captures"
                : "e.g. /data/captures"));
        _ = registrar.RegisterSetting(Setting.PathArray(ValueRules.AgentWriteFolders, "Folders agents may write", "access", [],
            SettingPathKind.Folder, description: "Absolute folder paths where agents may write files.",
            activation: SettingActivation.Immediate,
            placeholder: OperatingSystem.IsWindows()
                ? @"e.g. C:\data\exports"
                : "e.g. /data/exports"));
        _ = registrar.RegisterSetting(Setting.Bool(AccessNetworkPaths, "Allow network paths", "access",
            networkPathsDefault,
            "Windows only: lets the app open files and folders on shares and network drives (also through links). Off keeps every path local; agents cannot change it.",
            SettingActivation.Immediate));
    }

    #endregion

    #region Profile settings

    /// <summary>Key of the theme.</summary>
    internal const string Theme = "ui.theme";

    /// <summary>Key of the UI scale in percent (<see cref="ScaleRule"/>).</summary>
    internal const string Scale = ScaleRule.Key;

    /// <summary>Key of the collapsed page rail (icons with tooltips); on by default, so an unset value reads
    /// collapsed.</summary>
    /// <remarks>
    /// Sync: <c>NetworkInspector.BaseApp/Components/Shell/Shell.razor.cs</c> reads the key by its text and the same
    /// default
    /// (the web package sees no internal of the core).</remarks>
    internal const string MenuCollapsed = "ui.menuCollapsed";

    /// <summary>Key of the switch of the agent file restriction.</summary>
    internal const string AccessRestrictAgentFiles = "access.restrictAgentFiles";

    /// <summary>Key of the switch that lets the application open network paths on Windows.</summary>
    internal const string AccessNetworkPaths = "access.networkPaths";

    /// <summary>Key of the question before a widget closes from its header.</summary>
    /// <remarks>
    /// Sync: <c>NetworkInspector.BaseApp/Dashboard/WidgetFrame.razor.cs</c> reads the key by its text (the web package
    /// sees no
    /// internal of the core).</remarks>
    internal const string WidgetsConfirmClose = "widgets.confirmClose";

    /// <summary>The group of the profile settings.</summary>
    /// <remarks>
    /// Sync: <c>SettingsPage._AppearanceGroupKey</c> in NetworkInspector.BaseApp, the group the Settings page opens by
    /// default
    /// (the web package sees no internal of the core).</remarks>
    internal const string AppearanceGroup = "appearance";

    /// <summary>The group of the dashboard's profile settings.</summary>
    internal const string DashboardGroup = "dashboard";

    /// <summary>The choices of <see cref="Theme"/> in declaration order.</summary>
    /// <remarks>
    /// Sync: the theme labels of <c>SettingsService._ThemeLabel</c> and of <c>SettingChoiceLabels</c> in
    /// NetworkInspector.BaseApp,
    /// which name <c>dark</c> and <c>light</c> through <see cref="BaseTexts.ThemeDark"/> and
    /// <see cref="BaseTexts.ThemeLight"/>.</remarks>
    private static readonly (string Name, ulong Value)[] _Themes = [("dark", 0), ("light", 1)];

    /// <summary>Registers the base settings of the profile scope: the groups <c>appearance</c> and <c>dashboard</c>
    /// first (the profile
    /// scope holds no limit, so no group collides), then theme, UI scale, language, collapsed menu, and the question
    /// before a widget
    /// closes, all in effect at once.</summary>
    /// <param name="registrar">The registrar of a new profile manager.</param>
    internal static void RegisterProfile(SettingsRegistrar registrar)
    {
        registrar.RegisterGroup(AppearanceGroup, "Appearance", "How the application looks in this profile.");
        registrar.RegisterGroup(DashboardGroup, "Dashboard", "How the dashboard's widgets behave in this profile.");

        // Registered before Load: no stored value is read yet, so the result carries no warning to report.
        _ = registrar.RegisterSetting(Setting.Enum(Theme, "Theme", AppearanceGroup, 0, _Themes, "Dark or light colors.", SettingActivation
            .Immediate));
        // A list, not a number field: the person picks one of twelve steps, and an agent sends the number (the enum
        // accepts both).
        _ = registrar.RegisterSetting(Setting.Enum(Scale, "UI scale", AppearanceGroup, (ulong)ScaleRule.Default, ScaleRule
            .Choices,
            "The size of text and controls in percent.", SettingActivation.Immediate));
        _ = registrar.RegisterSetting(Setting.String(ValueRules.Language, "Language", AppearanceGroup, "en", "The language of the user interface.",
            SettingActivation.Immediate));
        // On by default: the page rail starts as icons with tooltips, so the page keeps the width; the person's choice
        // is kept.
        _ = registrar.RegisterSetting(Setting.Bool(MenuCollapsed, "Collapse the page rail", AppearanceGroup, true,
            "Shows the page rail as icons with tooltips; on by default.", SettingActivation.Immediate));

        // On by default: a header close removes the widget and its state, which no undo brings back. Agents and
        // commands never ask.
        _ = registrar.RegisterSetting(Setting.Bool(WidgetsConfirmClose, "Ask before closing a widget", DashboardGroup, true,
            "Closing a widget from its header asks first.", SettingActivation.Immediate));
    }

    #endregion
}
