// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>
/// Profile folders under <c>&lt;settingsBase&gt;/profiles</c>, on <see cref="ProfileNames"/> and
/// <see cref="StorageNames"/>. Profile names compare case-insensitively. Mutations coordinate through the persistent
/// <c>.profiles.lock</c> file at the top of <c>settingsBase</c>. A delete which fails midway can leave a partly
/// emptied profile folder (see <see cref="TryDelete"/>). Thread safety: the mutating members take a shared base-folder
/// file lock across processes, including on case-sensitive file systems. Each creator publishes a complete hidden work
/// folder inside <c>profiles</c> with a single move. A profile service of the application adds the active-profile and
/// in-use refusals on top.
/// </summary>
public static class SettingsProfiles
{
    #region Profile naming constants

    /// <summary>Name of the profile that is created on first use.</summary>
    public const string DefaultProfile = "default";

    /// <summary>
    /// Prefix of the hidden work folders of creates and renames inside <c>profiles</c>. Profile names cannot start
    /// with a dot (<see cref="ProfileNames.TryValidateSyntax"/>) and the listing skips folders that start with a dot,
    /// so a work folder can never clash with a profile and is never listed, not even while it exists.
    /// </summary>
    private const string _WorkFolderPrefix = ".work-";

    #endregion

    #region Profile operations

    /// <summary>
    /// Lists the profiles: folders under <c>&lt;settingsBase&gt;/profiles</c> that are not hidden and whose name is
    /// valid (a mapped folder needs a readable sidecar). A base or <c>profiles</c> folder that does not exist has no
    /// profiles.
    /// </summary>
    /// <param name="settingsBase">The settings base folder.</param>
    /// <param name="layout">The layout of the application.</param>
    /// <returns>The profile names, sorted ignoring case.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="settingsBase"/> is null, empty, or white space.</exception>
    public static IReadOnlyList<string> List(string settingsBase, SettingsStorageLayout layout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsBase);
        ArgumentNullException.ThrowIfNull(layout);
        string profilesFolder = _ProfilesFolder(settingsBase);
        _EnsureValidProfilesLocation(settingsBase, profilesFolder);
        return [.. _Entries(profilesFolder).Select(static entry => entry.Name)
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static name => name, StringComparer.Ordinal)];
    }

    /// <summary>Whether a profile exists (names compare ignoring case; an invalid or <see langword="null"/> name does
    /// not exist).</summary>
    /// <param name="settingsBase">The settings base folder.</param>
    /// <param name="layout">The layout of the application.</param>
    /// <param name="name">The profile name.</param>
    /// <returns><see langword="true"/> when the profile exists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="settingsBase"/> is null, empty, or white space.</exception>
    public static bool Exists(string settingsBase, SettingsStorageLayout layout, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsBase);
        ArgumentNullException.ThrowIfNull(layout);
        string profilesFolder = _ProfilesFolder(settingsBase);
        _EnsureValidProfilesLocation(settingsBase, profilesFolder);
        return name is not null && _Find(profilesFolder, name) is not null;
    }

    /// <summary>Creates an empty profile or a copy of <paramref name="copyFrom"/> (every file, no limits).</summary>
    /// <param name="settingsBase">The settings base folder; it and its <c>profiles</c> folder are created when they do
    /// not exist.</param>
    /// <param name="layout">The layout of the application: its lock file is not copied.</param>
    /// <param name="name">The new profile name; the rules of <see cref="ProfileNames.TryValidate"/> apply.</param>
    /// <param name="copyFrom">An existing profile whose files are copied, or <see langword="null"/> for an empty
    /// profile.</param>
    /// <param name="error">
    /// Why the profile was not created; <see langword="null"/> on success. Messages:
    /// <c>Profile 'X' already exists.</c>,
    /// <c>Profile 'X' does not exist.</c> (the source), <c>Profile name 'X': &lt;rule&gt;.</c>, or a file-system
    /// message.
    /// </param>
    /// <returns><see langword="true"/> when the profile was created.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="settingsBase"/> is empty.</exception>
    public static bool TryCreate(string settingsBase, SettingsStorageLayout layout, string name, string? copyFrom,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsBase);
        ArgumentNullException.ThrowIfNull(layout);

        string profilesFolder = _ProfilesFolder(settingsBase);
        if (!_TryCheckProfilesLocation(settingsBase, profilesFolder, out string? locationError))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"Profile '{SettingValidation.Quote(name)}' cannot be created: {locationError}");
            return false;
        }

        if (!_CheckName(name, layout, out error))
        {
            return false;
        }

        if (copyFrom is not null && !Directory.Exists(profilesFolder))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{copyFrom}' does not exist.");
            return false;
        }

        using SettingsManager.FolderLock? mutationLock = _TryLockBase(settingsBase, create: true, out string lockError);
        if (mutationLock is null)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{name}' cannot be created: {lockError}");
            return false;
        }

        // The source must exist and the target must not (case-insensitively); both before anything is written.
        Entry? source = null;
        try
        {
            if (copyFrom is not null)
            {
                source = _Find(profilesFolder, copyFrom);
                if (source is null)
                {
                    error = string.Create(CultureInfo.InvariantCulture, $"Profile '{copyFrom}' does not exist.");
                    return false;
                }
            }

            if (_Find(profilesFolder, name) is not null)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"Profile '{name}' already exists.");
                return false;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{name}' cannot be created: {exception.Message}");
            return false;
        }

        // The profile is built in a hidden work folder with a unique name inside profiles and only then moved into
        // place. A reader or a concurrent creator therefore never sees a half-copied profile, and the move is the
        // single point at which the name is claimed.
        string storageName = StorageNames.ToStorageName(name);
        string work = Path.Combine(
            profilesFolder,
            _WorkFolderPrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        bool sidecarCreated = false;
        try
        {
            Directory.CreateDirectory(profilesFolder);
            Directory.CreateDirectory(work);
            if (source is not null)
            {
                _CopyDirectory(Path.Combine(profilesFolder, source.StorageName), work, layout.LockFileName);
            }

            // The sidecar goes first inside profiles, so a listing never sees a mapped folder without its name.
            bool hadSidecar = File.Exists(Path.Combine(profilesFolder, storageName + StorageNames.NameFileExtension));
            if (!StorageNames.TryWriteNameFile(profilesFolder, name, StorageNames.ToStorageName,
                overwriteCaseOnlyDifference: false, out string? sidecarProblem))
            {
                error = sidecarProblem;
                return false;
            }

            sidecarCreated = !hadSidecar && StorageNames.IsMapped(storageName);

            // Only one mover can win: Directory.Move refuses an existing target folder with an IOException.
            Directory.Move(work, Path.Combine(profilesFolder, storageName));
            error = null;
            return true;
        }
        catch (IOException) when (Directory.Exists(Path.Combine(profilesFolder, storageName)))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{name}' already exists.");
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (sidecarCreated && !Directory.Exists(Path.Combine(profilesFolder, storageName)))
            {
                StorageNames.DeleteNameFile(profilesFolder, storageName);
            }

            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{name}' cannot be created: {exception.Message}");
            return false;
        }
        finally
        {
            _DeleteDirectoryQuietly(work);
        }
    }

    /// <summary>Renames a profile (also a case-only rename), moving folder and sidecar inside
    /// <c>profiles</c>.</summary>
    /// <param name="settingsBase">The settings base folder.</param>
    /// <param name="layout">The layout of the application.</param>
    /// <param name="oldName">The existing profile.</param>
    /// <param name="newName">The new name; the rules of <see cref="ProfileNames.TryValidate"/> apply.</param>
    /// <param name="error">Why the profile was not renamed; <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the profile was renamed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="settingsBase"/> is empty.</exception>
    public static bool TryRename(string settingsBase, SettingsStorageLayout layout, string oldName, string newName,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsBase);
        ArgumentNullException.ThrowIfNull(layout);
        string profilesFolder = _ProfilesFolder(settingsBase);
        if (!_TryCheckProfilesLocation(settingsBase, profilesFolder, out string? locationError))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{oldName}' cannot be renamed: {locationError}");
            return false;
        }

        if (!Directory.Exists(profilesFolder))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{oldName}' does not exist.");
            return false;
        }

        using SettingsManager.FolderLock? mutationLock = _TryLockBase(settingsBase, create: false,
            out string lockError);
        if (mutationLock is null)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{oldName}' cannot be renamed: {lockError}");
            return false;
        }

        Entry? existing;
        Entry? clash;
        try
        {
            existing = oldName is null
                ? null
                : _Find(profilesFolder, oldName);
            if (existing is null)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"Profile '{oldName}' does not exist.");
                return false;
            }

            if (!_CheckName(newName, layout, out error))
            {
                return false;
            }

            clash = _Find(profilesFolder, newName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{oldName}' cannot be renamed: {exception.Message}");
            return false;
        }
        if (clash is not null && !string.Equals(clash.Name, existing.Name, StringComparison.OrdinalIgnoreCase))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{newName}' already exists.");
            return false;
        }

        string newStorage = StorageNames.ToStorageName(newName);
        string oldPath = Path.Combine(profilesFolder, existing.StorageName);
        string newPath = Path.Combine(profilesFolder, newStorage);
        string? work = null;
        bool moved = false;
        try
        {
            if (!StorageNames.TryWriteNameFile(profilesFolder, newName, out string? sidecarProblem))
            {
                error = sidecarProblem;
                return false;
            }

            if (!string.Equals(existing.StorageName, newStorage, StringComparison.Ordinal))
            {
                work = Path.Combine(
                    profilesFolder,
                    _WorkFolderPrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
                Directory.Move(oldPath, work);
                moved = true;
                Directory.Move(work, newPath);
                work = null;
                moved = false;

                StorageNames.DeleteNameFile(profilesFolder, existing.StorageName);
            }

            error = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            string restoreNote = string.Empty;
            if (moved && work is not null && Directory.Exists(work) && !Directory.Exists(oldPath)
                && !TryRestoreFolder(work, oldPath))
            {
                restoreNote = string.Create(
                    CultureInfo.InvariantCulture,
                    $" The profile folder could not be put back; it is kept, hidden, as '{Path.GetFileName(work)}'.");
            }

            if (!string.Equals(existing.StorageName, newStorage, StringComparison.Ordinal)
                && !Directory.Exists(newPath))
            {
                StorageNames.DeleteNameFile(profilesFolder, newStorage);
            }

            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{oldName}' cannot be renamed: {exception.Message}{restoreNote}");
            return false;
        }
    }

    /// <summary>
    /// Deletes a profile inside <c>profiles</c>; refuses the last one, also when two callers delete the last two
    /// profiles at the same time (the folder is moved out of the listing before the remaining profiles are counted). A
    /// profile that is in use is refused without changes where the file system refuses to move its folder.
    /// </summary>
    /// <param name="settingsBase">The settings base folder.</param>
    /// <param name="layout">The layout of the application.</param>
    /// <param name="name">The profile to delete.</param>
    /// <param name="error">
    /// Why the profile was not deleted; <see langword="null"/> on success. Messages: <c>Profile 'X' does not exist.</c>
    /// and <c>Profile 'X' is the last profile and cannot be deleted.</c>.
    /// </param>
    /// <returns><see langword="true"/> when the profile was deleted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="settingsBase"/> is empty.</exception>
    public static bool TryDelete(string settingsBase, SettingsStorageLayout layout, string name, [NotNullWhen(
        false)] out string? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsBase);
        ArgumentNullException.ThrowIfNull(layout);
        string profilesFolder = _ProfilesFolder(settingsBase);
        if (!_TryCheckProfilesLocation(settingsBase, profilesFolder, out string? locationError))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{name}' cannot be deleted: {locationError}");
            return false;
        }

        if (!Directory.Exists(profilesFolder))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Profile '{name}' does not exist.");
            return false;
        }

        using SettingsManager.FolderLock? mutationLock = _TryLockBase(settingsBase, create: false,
            out string lockError);
        if (mutationLock is null)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{name}' cannot be deleted: {lockError}");
            return false;
        }

        Entry? existing;
        int initialCount;
        try
        {
            existing = name is null
                ? null
                : _Find(profilesFolder, name);
            if (existing is null)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"Profile '{name}' does not exist.");
                return false;
            }

            initialCount = _Entries(profilesFolder).Count;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{name}' cannot be deleted: {exception.Message}");
            return false;
        }

        // Preserve at least one listable profile while the base lock is held.
        if (initialCount <= 1)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{existing.Name}' is the last profile and cannot be deleted.");
            return false;
        }

        string profilePath = Path.Combine(profilesFolder, existing.StorageName);
        string work = Path.Combine(
            profilesFolder,
            _WorkFolderPrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        try
        {
            Directory.Move(profilePath, work);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{existing.Name}' cannot be deleted: {exception.Message}");
            return false;
        }

        int remainingCount;
        try
        {
            remainingCount = _Entries(profilesFolder).Count;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            string stuck = TryRestoreFolder(work, profilePath)
                ? string.Empty
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $" The profile folder could not be put back; it is kept, hidden, as '{Path.GetFileName(work)}'.");
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{existing.Name}' cannot be deleted: {exception.Message}{stuck}");
            return false;
        }

        if (remainingCount == 0)
        {
            string stuck = TryRestoreFolder(work, profilePath)
                ? string.Empty
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $" The profile folder could not be put back; it is kept, hidden, as '{Path.GetFileName(work)}'.");
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{existing.Name}' is the last profile and cannot be deleted.{stuck}");
            return false;
        }

        try
        {
            Directory.Delete(work, recursive: true);
            StorageNames.DeleteNameFile(profilesFolder, existing.StorageName);
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            string stuck = TryRestoreFolder(work, profilePath)
                ? string.Empty
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $" The remains are kept, hidden, as '{Path.GetFileName(work)}'.");
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"Profile '{existing.Name}' cannot be deleted: {exception.Message}{stuck}");
            return false;
        }
    }

    #endregion

    #region Folder helpers

    /// <summary>The folder below <paramref name="settingsBase"/> that holds every profile folder.</summary>
    /// <param name="settingsBase">The settings base folder.</param>
    /// <returns><c>&lt;settingsBase&gt;/profiles</c>.</returns>
    private static string _ProfilesFolder(string settingsBase) =>
        Path.Combine(settingsBase, SettingsStorageLayout.ProfilesFolderName);

    /// <summary>Fails closed when <paramref name="settingsBase"/> or <paramref name="profilesFolder"/> exists as a
    /// non-directory (regular file or broken link).</summary>
    /// <param name="settingsBase">The settings base path.</param>
    /// <param name="profilesFolder">The <c>profiles</c> folder path.</param>
    /// <exception cref="IOException">Either path exists as a non-directory.</exception>
    private static void _EnsureValidProfilesLocation(string settingsBase, string profilesFolder)
    {
        if (!_TryCheckProfilesLocation(settingsBase, profilesFolder, out string? error))
        {
            throw new IOException(error);
        }
    }

    /// <summary>Checks whether <paramref name="settingsBase"/> and <paramref name="profilesFolder"/> are absent or real
    /// directories, never regular files or broken symlinks.</summary>
    /// <param name="settingsBase">The settings base path.</param>
    /// <param name="profilesFolder">The <c>profiles</c> folder path.</param>
    /// <param name="error">Error naming the offending path when <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when neither path is a non-directory.</returns>
    private static bool _TryCheckProfilesLocation(string settingsBase, string profilesFolder,
        [NotNullWhen(false)] out string? error)
    {
        if (_IsNonDirectory(settingsBase))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Path '{settingsBase}' is not a directory.");
            return false;
        }

        if (_IsNonDirectory(profilesFolder))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Path '{profilesFolder}' is not a directory.");
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>Tells whether <paramref name="path"/> exists on disk as a regular file or broken symlink rather than a
    /// directory.</summary>
    /// <param name="path">The path to inspect.</param>
    /// <returns><see langword="true"/> when <paramref name="path"/> exists and is not a directory.</returns>
    private static bool _IsNonDirectory(string path)
    {
        if (File.Exists(path))
        {
            return true;
        }

        if (Directory.Exists(path))
        {
            return false;
        }

        // Detect a dangling symlink (neither File.Exists nor Directory.Exists is true, yet a link entry exists).
        try
        {
            FileInfo info = new(path);
            return info.LinkTarget is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Serializes name lookup, sidecar publication and folder moves for all writers in this base.</summary>
    private static SettingsManager.FolderLock? _TryLockBase(string settingsBase, bool create, out string error)
    {
        try
        {
            if (create)
            {
                Directory.CreateDirectory(settingsBase);
            }

            error = string.Empty;
            return SettingsManager.FolderLock.Acquire(
                settingsBase,
                SettingsStorageLayout.ProfilesLockFileName,
                SettingsLimits.FolderLockTimeout.DefaultValue);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PersistenceSettingsException)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>A profile found on disk: its full name and the name of its folder.</summary>
    /// <param name="Name">The full profile name.</param>
    /// <param name="StorageName">The name of the profile folder, which differs from the name for a long or device-like
    /// name.</param>
    private sealed record Entry(string Name, string StorageName);

    /// <summary>Checks a name for creating or renaming; the error carries the rule.</summary>
    /// <param name="name">The name to check; may be <see langword="null"/>.</param>
    /// <param name="layout">The layout of the application.</param>
    /// <param name="error">The reason, with the rule, when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the name may be used for a profile.</returns>
    private static bool _CheckName(string? name, SettingsStorageLayout layout, [NotNullWhen(false)] out string? error)
    {
        if (ProfileNames.TryValidate(name, layout, out string? rule))
        {
            error = null;
            return true;
        }

        error = string.Create(CultureInfo.InvariantCulture, $"Profile name '{name}': {rule}.");
        return false;
    }

    /// <summary>Finds a profile by name ignoring case inside <paramref name="profilesFolder"/>.</summary>
    /// <param name="profilesFolder">The <c>profiles</c> folder.</param>
    /// <param name="name">The profile name.</param>
    /// <returns>The profile, or <see langword="null"/> when no profile has this name.</returns>
    private static Entry? _Find(string profilesFolder, string name) =>
        _Entries(profilesFolder).FirstOrDefault(
            entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads the profile folders under <paramref name="profilesFolder"/> on every call (no cache): the folders are the
    /// only source of truth, so other processes and the other members of this class always see the current state. A
    /// mapped folder (long or device-like name) is listed only when its sidecar yields the full name; any other folder
    /// only when its name is valid syntax.
    /// </summary>
    /// <param name="profilesFolder">The <c>profiles</c> folder.</param>
    /// <returns>The profiles found now, in no fixed order.</returns>
    private static List<Entry> _Entries(string profilesFolder)
    {
        if (!Directory.Exists(profilesFolder))
        {
            return [];
        }

        List<Entry> entries = [];
        DirectoryInfo root = new(profilesFolder);
        foreach (DirectoryInfo dir in root.EnumerateDirectories())
        {
            // Security: skip symlinks and junctions so an out-of-tree target cannot masquerade as a profile.
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            string folder = dir.Name;

            // Hidden folders (work folders, ".git" and the like) are not profiles.
            if (folder.Length == 0 || folder[0] == '.')
            {
                continue;
            }

            if (StorageNames.IsMapped(folder))
            {
                if (StorageNames.TryReadName(profilesFolder, folder, out string? full))
                {
                    entries.Add(new Entry(full, folder));
                }
            }
            else if (ProfileNames.TryValidateSyntax(folder, out _))
            {
                entries.Add(new Entry(folder, folder));
            }
        }

        return entries;
    }

    /// <summary>
    /// Copies every regular file and subdirectory of a profile except the lock file, never following symlinks or
    /// reparse points. The owner of a profile holds its lock file open with <see cref="FileShare.None"/>, so copying
    /// it would fail for a profile in use, and a copied lock file would mean nothing in the new folder. An I/O failure
    /// surfaces as an exception that <see cref="TryCreate"/> turns into an error.
    /// </summary>
    /// <param name="source">The profile folder to copy.</param>
    /// <param name="target">The existing, empty folder to copy into.</param>
    /// <param name="lockFileName">The lock file name of the layout (<see cref="SettingsStorageLayout.LockFileName"/>),
    /// matched ordinally.</param>
    private static void _CopyDirectory(string source, string target, string lockFileName)
    {
        // Security: traverse level by level skipping reparse points/symlinks so directory symlink loops or out-of-tree
        // targets are never followed or copied into the new profile.
        Queue<(DirectoryInfo SourceDir, string TargetDir)> pending = new();
        pending.Enqueue((new DirectoryInfo(source), target));
        while (pending.Count > 0)
        {
            (DirectoryInfo currentSource, string currentTarget) = pending.Dequeue();
            foreach (DirectoryInfo subDir in currentSource.EnumerateDirectories())
            {
                if ((subDir.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                string nextTarget = Path.Combine(currentTarget, subDir.Name);
                Directory.CreateDirectory(nextTarget);
                pending.Enqueue((subDir, nextTarget));
            }

            foreach (FileInfo file in currentSource.EnumerateFiles())
            {
                if (string.Equals(file.Name, lockFileName, StringComparison.Ordinal))
                {
                    continue;
                }

                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                File.Copy(file.FullName, Path.Combine(currentTarget, file.Name));
            }
        }
    }

    /// <summary>
    /// Moves a folder back to the path it was taken from (the undo of a rename or delete). Reports failure instead of
    /// throwing,
    /// because it runs while another failure is being reported and must not replace it.
    /// </summary>
    /// <param name="work">The folder as it is now (a hidden work folder).</param>
    /// <param name="originalPath">The path to put it back to; it must not exist.</param>
    /// <returns><see langword="true"/> when the folder is back at <paramref name="originalPath"/>.</returns>
    internal static bool TryRestoreFolder(string work, string originalPath)
    {
        try
        {
            Directory.Move(work, originalPath);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Deletes a work folder if it is still there; failures are ignored (cleanup).</summary>
    /// <param name="path">The folder to delete.</param>
    private static void _DeleteDirectoryQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A work folder is hidden and never listed; the next create under another name is not affected.
        }
    }

    #endregion
}
