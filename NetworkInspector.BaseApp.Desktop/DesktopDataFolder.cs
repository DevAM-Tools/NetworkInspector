// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop;

/// <summary>Where the desktop window keeps WebView data: below the user's default settings location of the identity,
/// also when the
/// run uses <c>--settings-path</c> (the WebView data is per user, not per settings folder).</summary>
/// <remarks>
/// Stateless; thread-safe. Sync: NetworkInspector.Settings/SettingsManagerFactory.cs ResolvePath (the platform default
/// root:
/// the application data folder plus the folder name); the attach record of the command line lives in the same
/// root.</remarks>
internal static class DesktopDataFolder
{
    /// <summary>The name of the folder below the identity's default location.</summary>
    public const string FolderName = "webview";

    /// <summary><c>&lt;application data&gt;/&lt;SettingsFolderName&gt;/webview</c>.</summary>
    /// <param name="identity">The identity.</param>
    /// <returns>The folder.</returns>
    public static string For(ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), identity
            .SettingsFolderName, FolderName);
    }

    /// <summary>A stable WebKit store identifier per identity: the first 16 bytes of SHA-256 over
    /// <c>"NetworkInspector.BaseApp.WebView:" + SettingsFolderName</c> (UTF-8).</summary>
    /// <param name="identity">The identity.</param>
    /// <returns>The identifier.</returns>
    public static Guid StoreIdFor(ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("NetworkInspector.BaseApp.WebView:" + identity.SettingsFolderName));
        return new Guid(hash.AsSpan(0, 16));
    }
}
