// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>
/// Factory helpers for creating <see cref="SettingsManager"/> instances with one profile-path resolution for every
/// front end
/// of an application (command line, service, desktop application).
///
/// <para>
/// Path resolution rules:
/// <list type="number">
///   <item>
///     <b>Base directory</b> — if <c>settingsPath</c> is provided it is
///     used as-is; otherwise the default is the application name of the layout under the application data folder
///     (<see cref="Environment.SpecialFolder.ApplicationData"/>): <c>%AppData%\{application}</c> on Windows and
///     <c>~/.config/{application}</c> on other platforms.
///   </item>
///   <item>
///     <b>Profile sub-directory</b> — if <c>profileName</c> is provided
///     the effective storage path becomes <c>&lt;base&gt;\profiles\&lt;storage name&gt;</c>.
///     Otherwise the base directory itself is used.
///   </item>
///   <item>
///     <b>Application sub-directory</b> — <see cref="ResolveApplicationPath"/> resolves
///     <c>&lt;base&gt;\application</c>.
///   </item>
/// </list>
/// </para>
/// </summary>
/// <seealso cref="SettingsStorageLayout"/>
/// <seealso cref="SettingsProfiles"/>
public static class SettingsManagerFactory
{
    #region Creating a manager for an application

    /// <summary>
    /// Creates a <see cref="SettingsManager"/> backed by a pluggable <see cref="ISettingsStore"/>.
    /// </summary>
    /// <param name="store">The persistence backend (for example <see cref="FileSettingsStore"/> or
    /// <see cref="MemorySettingsStore"/>).</param>
    /// <param name="limits">
    /// The values of the limits of <see cref="SettingsLimits"/>; omit (<see langword="null"/>) for the secure defaults
    /// (<see cref="SettingsLimitValues.Default"/>).
    /// </param>
    /// <returns>A new <see cref="SettingsManager"/> wired to <paramref name="store"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="limits"/> is outside the range of its
    /// definition.</exception>
    public static SettingsManager Create(
        ISettingsStore store,
        SettingsLimitValues? limits = null) =>
        new(store, limits ?? SettingsLimitValues.Default);

    /// <summary>
    /// Creates a <see cref="SettingsManager"/> whose storage path is resolved from
    /// an optional explicit base directory and an optional profile name.
    /// </summary>
    /// <param name="layout">The file names and the application folder name of the application.</param>
    /// <param name="settingsPath">
    /// Explicit base directory for settings storage.
    /// Pass <see langword="null"/> to use the platform default (the application folder of the layout under the
    /// application data folder).
    /// </param>
    /// <param name="profileName">
    /// Optional profile name. When provided, settings are stored under
    /// <c>&lt;base&gt;/profiles/&lt;storage name&gt;</c>.
    /// Pass <see langword="null"/> or an empty string to use the base directory directly.
    /// </param>
    /// <param name="limits">
    /// The values of the limits of <see cref="SettingsLimits"/>; omit (<see langword="null"/>) for the secure defaults
    /// (<see cref="SettingsLimitValues.Default"/>).
    /// </param>
    /// <returns>
    /// A new <see cref="SettingsManager"/> configured with the resolved storage path, the layout, and
    /// <see cref="SettingsManager.Limits"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="profileName"/> breaks the syntax rules (see
    /// <see cref="ResolvePath"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="limits"/> is outside the range of its
    /// definition.</exception>
    public static SettingsManager Create(
        SettingsStorageLayout layout,
        string? settingsPath = null,
        string? profileName = null,
        SettingsLimitValues? limits = null)
    {
        string storagePath = ResolvePath(layout, settingsPath, profileName);
        return new SettingsManager(storagePath, layout, limits ?? SettingsLimitValues.Default);
    }

    /// <summary>
    /// Creates a <see cref="SettingsManager"/> for the application-scoped settings folder
    /// (<c>&lt;base&gt;/application</c>).
    /// </summary>
    /// <param name="layout">The file names and the application folder name of the application.</param>
    /// <param name="settingsPath">
    /// Explicit base directory for settings storage. Pass <see langword="null"/> to use the platform default.
    /// </param>
    /// <param name="limits">
    /// The values of the limits of <see cref="SettingsLimits"/>; omit (<see langword="null"/>) for the secure defaults
    /// (<see cref="SettingsLimitValues.Default"/>).
    /// </param>
    /// <returns>A new <see cref="SettingsManager"/> targeting <c>&lt;base&gt;/application</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="limits"/> is outside the range of its
    /// definition.</exception>
    public static SettingsManager CreateApplication(
        SettingsStorageLayout layout,
        string? settingsPath = null,
        SettingsLimitValues? limits = null)
    {
        string storagePath = ResolveApplicationPath(layout, settingsPath);
        return new SettingsManager(storagePath, layout, limits ?? SettingsLimitValues.Default);
    }

    /// <summary>
    /// Resolves the storage path of the application-scoped settings (<c>&lt;base&gt;/application</c>).
    /// </summary>
    /// <param name="layout">The layout whose application name names the default base directory.</param>
    /// <param name="settingsPath">Explicit base directory, or <see langword="null"/> for the platform default.</param>
    /// <returns>The application settings folder path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    public static string ResolveApplicationPath(SettingsStorageLayout layout, string? settingsPath = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        string basePath = settingsPath
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                layout.ApplicationName);
        return Path.Combine(basePath, SettingsStorageLayout.ApplicationFolderName);
    }

    /// <summary>
    /// Resolves the effective storage path from an optional explicit base directory
    /// and an optional profile name, without creating a <see cref="SettingsManager"/>.
    /// Useful when the path itself is needed before constructing the manager.
    /// </summary>
    /// <param name="layout">The layout whose application name names the default base directory.</param>
    /// <param name="settingsPath">
    /// Explicit base directory. Pass <see langword="null"/> to use the platform default.
    /// </param>
    /// <param name="profileName">
    /// Optional profile name that becomes a sub-directory under <c>profiles</c> (its storage name, see
    /// <see cref="StorageNames"/>).
    /// The syntax rules of <see cref="ProfileNames.TryValidateSyntax"/> apply: 1 to 256 ASCII letters, digits, spaces,
    /// dots, dashes, and underscores, no leading or trailing space or dot, and no device name.
    /// </param>
    /// <returns>
    /// The storage path: <paramref name="settingsPath"/> (as given, not made absolute) or the platform default,
    /// followed by <c>profiles/&lt;storage name&gt;</c> when a profile name is given. Absolute whenever
    /// <paramref name="settingsPath"/> is absolute or null.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="profileName"/> breaks the syntax rules of
    /// <see cref="ProfileNames.TryValidateSyntax"/>
    /// (path separators, traversal sequences, and every other character outside the allowed set included).
    /// </exception>
    public static string ResolvePath(SettingsStorageLayout layout, string? settingsPath = null, string? profileName =
        null)
    {
        ArgumentNullException.ThrowIfNull(layout);

        // Determine the base directory: explicit override or platform default.
        string basePath = settingsPath
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                layout.ApplicationName);

        if (string.IsNullOrEmpty(profileName))
        {
            return basePath;
        }

        // Security: the profile name becomes a folder name under the profiles folder, so it is a path-traversal
        // vector. The syntax rule is an allow-list (ASCII letters, digits, space, dot, dash, underscore; no separators
        // and no leading dot, so no ".." segment; no device names), and a name that breaks it is refused with an
        // exception rather than altered. The folder is the storage name, so long names stay valid folder names.
        if (!ProfileNames.TryValidateSyntax(profileName, out string? error))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Profile name '{profileName}': {error}."),
                nameof(profileName));
        }

        return Path.Combine(
            basePath,
            SettingsStorageLayout.ProfilesFolderName,
            StorageNames.ToStorageName(profileName));
    }

    #endregion
}
