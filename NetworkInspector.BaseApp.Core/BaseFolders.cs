// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// The one home of every folder below the settings folder root that is not a profile. The settings layout reserves
/// <c>application</c> plus exactly these names, and <see cref="SettingsProfiles.List"/> returns every other non-hidden
/// folder as a
/// profile, so a folder that is not listed here would show as a profile a person can open or delete. Any part that adds
/// a root
/// folder adds its name here. Immutable; thread-safe.
/// </summary>
internal static class BaseFolders
{
    /// <summary>The log files (<see cref="LogFile"/>).</summary>
    /// <remarks>
    /// Sync: <c>DeveloperPage.LogFolder</c> in samples/Sample.Application/Pages/Demo/DeveloperPage.razor.cs (the sample
    /// names
    /// the folder again because this constant is internal).</remarks>
    internal const string Logs = "logs";

    /// <summary>The accepted license records.</summary>
    internal const string Licenses = "licenses";

    /// <summary>The data folders of the plugins.</summary>
    internal const string PluginsData = "plugins-data";

    /// <summary>The command journal files.</summary>
    internal const string Journal = "journal";

    /// <summary>The attach records of running instances.</summary>
    internal const string Run = ApplicationIdentity.AttachFolderName;

    /// <summary>Every reserved root folder, for <see cref="SettingsStorageLayout.Create"/>.</summary>
    internal static IReadOnlyList<string> Reserved { get; } = [Logs, Licenses, PluginsData, Journal, Run];
}
