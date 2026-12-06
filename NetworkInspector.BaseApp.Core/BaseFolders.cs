// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// Names of the base folders below the settings folder root, beside <c>application</c> and <c>profiles</c>. Nothing at
/// the top of the settings folder is a profile; profiles live only under <c>profiles</c>. Immutable; thread-safe.
/// </summary>
internal static class BaseFolders
{
    /// <summary>The log files (<see cref="LogFile"/>).</summary>
    /// <remarks>
    /// Sync: <c>DeveloperPage.LogFolder</c> in samples/Sample.Application/Pages/Demo/DeveloperPage.razor.cs (the sample
    /// names the folder again because this constant is internal).</remarks>
    internal const string Logs = "logs";

    /// <summary>The accepted license records.</summary>
    internal const string Licenses = "licenses";

    /// <summary>The data folders of the plugins.</summary>
    internal const string PluginsData = "plugins-data";

    /// <summary>The command journal files.</summary>
    internal const string Journal = "journal";

    /// <summary>The attach records of running instances.</summary>
    internal const string Run = ApplicationIdentity.AttachFolderName;
}
