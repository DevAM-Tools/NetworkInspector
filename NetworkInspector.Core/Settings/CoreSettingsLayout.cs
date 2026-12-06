// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Settings;

/// <summary>
/// The settings storage layout of NetworkInspector: the application folder and the names of the two bookkeeping files.
/// </summary>
/// <remarks>
/// Profiles live under <see cref="SettingsStorageLayout.ProfilesFolderName"/> and application settings under
/// <see cref="SettingsStorageLayout.ApplicationFolderName"/>; nothing at the top of the settings folder is a profile.
/// The two file names (<c>.ni-settings.lock</c>, <c>.ni-settings-owned</c>) are kept stable so the manager always
/// finds the group files earlier runs owned.
/// <para>
/// Sync: the fixture of the disk-compatibility test writes the same two file names and layout; a change of this layout
/// is made there too.</para>
/// </remarks>
/// <seealso cref="SettingsStorageLayout"/>
public static class CoreSettingsLayout
{
    /// <summary>The layout every NetworkInspector front end passes to the settings manager, the factory, and the
    /// profile functions.</summary>
    public static SettingsStorageLayout Instance { get; } = SettingsStorageLayout.Create(
        "NetworkInspector",
        lockFileName: ".ni-settings.lock",
        ownedManifestFileName: ".ni-settings-owned");
}
