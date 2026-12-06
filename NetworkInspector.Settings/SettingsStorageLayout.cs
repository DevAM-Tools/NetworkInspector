// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>
/// The names an application chooses for its settings folder: the application folder name under the user's application
/// data, and the two bookkeeping files a settings folder holds (the cross-process lock and the manifest of the group
/// files the manager owns). Immutable and thread-safe.
/// </summary>
/// <remarks>
/// Every member that persists, lists profiles, or resolves a path takes a layout, and a manager cannot persist without
/// one, because the file names are part of the format on disk: a manager that wrote another manifest name than an
/// earlier run would not find the files that run owned, and would leave them behind forever. Create one layout per
/// application, keep it for the life of the process, and never change its names between releases.
/// <para>Profiles live under <see cref="ProfilesFolderName"/> and application settings under
/// <see cref="ApplicationFolderName"/>; nothing at the top of the settings folder is a profile.</para>
/// </remarks>
/// <seealso cref="SettingsManager"/>
/// <seealso cref="SettingsManagerFactory"/>
/// <seealso cref="SettingsProfiles"/>
/// <seealso cref="ProfileNames"/>
public sealed record SettingsStorageLayout
{
    #region Default file names

    /// <summary>The folder that holds the application-scoped settings under the settings base.</summary>
    public const string ApplicationFolderName = "application";

    /// <summary>The folder that holds every profile folder under the settings base.</summary>
    public const string ProfilesFolderName = "profiles";

    /// <summary>The lock file name used when a layout does not choose one.</summary>
    public const string DefaultLockFileName = ".settings.lock";

    /// <summary>The ownership manifest file name used when a layout does not choose one.</summary>
    public const string DefaultOwnedManifestFileName = ".settings-owned";

    /// <summary>The cross-process lock file name for profile mutations in the settings base.</summary>
    internal const string ProfilesLockFileName = ".profiles.lock";

    #endregion

    #region Construction

    /// <summary>Creates a layout from validated names.</summary>
    /// <param name="applicationName">The validated application folder name.</param>
    /// <param name="lockFileName">The validated lock file name.</param>
    /// <param name="ownedManifestFileName">The validated manifest file name.</param>
    private SettingsStorageLayout(string applicationName, string lockFileName, string ownedManifestFileName)
    {
        ApplicationName = applicationName;
        LockFileName = lockFileName;
        OwnedManifestFileName = ownedManifestFileName;
    }

    /// <summary>Creates a layout after checking every name.</summary>
    /// <param name="applicationName">
    /// The folder name of the application under the user's application data folder. A plain file name of at most
    /// <see cref="StorageNames.MaxDirectLength"/> characters: no separator, no <c>..</c>, no control character, no
    /// device name.
    /// </param>
    /// <param name="lockFileName">
    /// File name of the cross-process lock inside a settings folder: starts with a dot, a plain name, does not end in
    /// <c>.json</c>, is not <c>application</c>, <c>profiles</c>, or <c>.profiles.lock</c>, and differs from
    /// <paramref name="ownedManifestFileName"/>.
    /// </param>
    /// <param name="ownedManifestFileName">File name of the manifest of owned group files; the same rules as the lock
    /// file name.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentException">
    /// A name breaks its rule; the message names the argument and the rule. This is a defect of the application's
    /// setup, found at its first run, not an expected failure.
    /// </exception>
    public static SettingsStorageLayout Create(
        string applicationName,
        string lockFileName = DefaultLockFileName,
        string ownedManifestFileName = DefaultOwnedManifestFileName)
    {
        // Security: every name becomes part of a path, so a name with a separator or ".." could leave the settings
        // folder (tampering), a lock or manifest named "*.json" would be read as a group file (denial of service for
        // the load), and clashing with "application", "profiles", or ".profiles.lock" would collide with the layout.
        // Mitigation: names must be plain file names and are refused otherwise. Rejected: sanitizing a name, which
        // would hide a bug in the application and write files under a name nobody chose. Residual risk: the
        // application is trusted code and may choose any plain name.
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);
        ArgumentException.ThrowIfNullOrWhiteSpace(lockFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownedManifestFileName);

        _CheckPlainName(applicationName, nameof(applicationName));
        _CheckBookkeepingName(lockFileName, nameof(lockFileName));
        _CheckBookkeepingName(ownedManifestFileName, nameof(ownedManifestFileName));
        if (string.Equals(lockFileName, ownedManifestFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The lock file and the ownership manifest need two different names.",
                nameof(ownedManifestFileName));
        }

        return new SettingsStorageLayout(applicationName, lockFileName, ownedManifestFileName);
    }

    #endregion

    #region Layout data

    /// <summary>The folder name of the application under the user's application data folder.</summary>
    public string ApplicationName { get; }

    /// <summary>File name of the cross-process lock inside a settings folder.</summary>
    public string LockFileName { get; }

    /// <summary>File name of the manifest of the group files a settings folder owns.</summary>
    public string OwnedManifestFileName { get; }

    /// <inheritdoc/>
    public bool Equals(SettingsStorageLayout? other) =>
        other is not null
        && string.Equals(ApplicationName, other.ApplicationName, StringComparison.Ordinal)
        && string.Equals(LockFileName, other.LockFileName, StringComparison.Ordinal)
        && string.Equals(OwnedManifestFileName, other.OwnedManifestFileName, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(ApplicationName, LockFileName, OwnedManifestFileName);

    #endregion

    #region Name checks

    /// <summary>The longest name this layout accepts: the length that leaves room for suffixes of temporary
    /// files.</summary>
    private const int _MaxNameLength = StorageNames.MaxDirectLength;

    /// <summary>Characters no name may hold on any supported operating system, besides control characters.</summary>
    private static readonly SearchValues<char> _ForbiddenCharacters = SearchValues.Create("/\\:*?\"<>|");

    /// <summary>Checks that a name is a plain file name that is safe on every supported operating system.</summary>
    /// <param name="name">The name.</param>
    /// <param name="argument">The argument name for the message.</param>
    /// <exception cref="ArgumentException">
    /// The name is too long, holds a separator, a forbidden or control character, or <c>..</c>, or is a device name.
    /// </exception>
    private static void _CheckPlainName(string name, string argument)
    {
        if (name.Length > _MaxNameLength)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The name is longer than {_MaxNameLength} characters."),
                argument);
        }

        if (name.AsSpan().ContainsAny(_ForbiddenCharacters) || name.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The name is a plain file name: no path separator, no ':', no wildcard, and no '..'.",
                argument);
        }

        foreach (char character in name)
        {
            if (char.IsControl(character))
            {
                throw new ArgumentException("The name holds a control character.", argument);
            }
        }

        // A name that ends in a space or a dot names the same file as the shorter name on Windows, so two layouts could
        // share a file.
        if (name[^1] is ' ' or '.' || StorageNames.IsDeviceName(name))
        {
            throw new ArgumentException(
                "The name must not end in a space or a dot and must not be a device name of the operating system.",
                argument);
        }
    }

    /// <summary>Checks the name of the lock file or the manifest.</summary>
    /// <param name="name">The name.</param>
    /// <param name="argument">The argument name for the message.</param>
    /// <exception cref="ArgumentException">The name clashes with the layout, does not start with a dot, ends in
    /// <c>.json</c>, or is not a plain name.</exception>
    private static void _CheckBookkeepingName(string name, string argument)
    {
        if (string.Equals(name, ApplicationFolderName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, ProfilesFolderName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, ProfilesLockFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The name '{name}' is reserved by the settings layout ({ApplicationFolderName}, {ProfilesFolderName}, {ProfilesLockFileName})."),
                argument);
        }

        if (name[0] != '.')
        {
            throw new ArgumentException(
                "The name starts with a dot, so the file stays out of the way of group files and listings.",
                argument);
        }

        // The load reads every "*.json" of the folder as a group file; a bookkeeping file of that name would be parsed
        // as one.
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The name must not end in .json: the load would read the file as a settings group.",
                argument);
        }

        _CheckPlainName(name, argument);
    }

    #endregion
}
