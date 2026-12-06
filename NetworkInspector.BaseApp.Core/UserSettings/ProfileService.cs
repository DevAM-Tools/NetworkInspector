// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.UserSettings;

/// <summary>The arguments of <see cref="ProfileService.ProfileChanged"/>.</summary>
/// <param name="oldName">The profile that was active.</param>
/// <param name="newName">The profile that is active now.</param>
/// <param name="discardedPendingKeys">The keys whose pending values were dropped with the old profile.</param>
public sealed class ProfileChangedEventArgs(string oldName, string newName, IReadOnlyList<string> discardedPendingKeys)
    : EventArgs
{
    /// <summary>The profile that was active.</summary>
    public string OldName { get; } = oldName;

    /// <summary>The profile that is active now.</summary>
    public string NewName { get; } = newName;

    /// <summary>The keys whose pending values were dropped with the old profile; the Settings page names
    /// them.</summary>
    public IReadOnlyList<string> DiscardedPendingKeys { get; } = discardedPendingKeys;
}

/// <summary>The active profile and its manager, published as one reference. Immutable.</summary>
/// <param name="Name">The profile name.</param>
/// <param name="Manager">Its settings manager.</param>
internal sealed record ProfileState(string Name, SettingsManager Manager);

/// <summary>
/// The profiles of the settings folder and the active one: switch (atomic for readers), create, rename, delete. The
/// active
/// profile is remembered in <c>active-profile.txt</c> of the settings root.
/// </summary>
/// <remarks>Thread safety: <see cref="Current"/> is one immutable reference published with a volatile write, so a
/// reader that
/// takes it once per read never mixes two profiles. Switch, create, rename, and delete are serialized by one
/// <see cref="SemaphoreSlim"/>: they do file I/O and build a manager, which a <see cref="Lock"/> must not hold, and a
/// second
/// caller waits for the first by design. Events are raised after the semaphore is released.
/// <para>Invariant: a reader takes <see cref="Current"/> once per read.</para>
/// <para>Architecture: docs/architecture.md § BaseApp.Core (Flows: profile switch).</para></remarks>
/// <seealso cref="SettingsService"/>
public sealed class ProfileService
{
    #region State

    /// <summary>The file of the active profile in the settings root.</summary>
    internal const string ActiveFileName = "active-profile.txt";

    /// <summary>UTF-8 without a byte order mark: the reader trims white space only, and U+FEFF is none, so a mark would
    /// make the
    /// stored name invalid on the next start.</summary>
    private static readonly UTF8Encoding _NoMark = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The most bytes of <see cref="ActiveFileName"/>; a longer file counts as damaged.</summary>
    private const int _MaxActiveFileBytes = 1_024;

    /// <summary>The source of every message of the service.</summary>
    private const string _Source = "settings";

    /// <summary>The settings root.</summary>
    private readonly string _Folder;

    /// <summary>The settings layout.</summary>
    private readonly SettingsStorageLayout _Layout;

    /// <summary>Opens the manager of a profile (registration, load, checks, overrides).</summary>
    private readonly ProfileOpener _Opener;

    /// <summary>Where warnings and throwing handlers are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Serializes the operations; see the remarks of the type. Created by <see cref="TryOpen"/> and owned by
    /// this service,
    /// which releases it in <see cref="Dispose"/> (the composition's last shutdown stage).</summary>
    private readonly SemaphoreSlim _Operation;

    /// <summary>The active profile.</summary>
    private ProfileState _Current;

    /// <summary>Creates the service around the opened active profile.</summary>
    /// <param name="folder">The settings root.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="opener">Opens profile managers.</param>
    /// <param name="messages">The message sink.</param>
    /// <param name="current">The opened active profile.</param>
    /// <param name="operation">The semaphore of the operations, initial count 1.</param>
    private ProfileService(string folder, SettingsStorageLayout layout, ProfileOpener opener, IMessageSink messages,
        ProfileState current,
        SemaphoreSlim operation)
    {
        _Operation = operation;
        _Folder = folder;
        _Layout = layout;
        _Opener = opener;
        _Messages = messages;
        _Current = current;
    }

    /// <summary>The active profile and its manager: take it once per read.</summary>
    internal ProfileState Current => Volatile.Read(ref _Current);

    /// <summary>The name of the active profile.</summary>
    public string Active => Current.Name;

    /// <summary>Raised once per switch, after it, outside every lock.</summary>
    public event EventHandler<ProfileChangedEventArgs>? ProfileChanged;

    /// <summary>Raised after a create, rename, or delete changed the profile list.</summary>
    public event EventHandler? ProfilesChanged;

    #endregion

    #region Open

    /// <summary>Opens the active profile of a start: <paramref name="requested"/> when given (it must exist, except
    /// <c>default</c>, which is created), else the name in <c>active-profile.txt</c>, else <c>default</c>.</summary>
    /// <param name="folder">The settings root.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="opener">Opens profile managers.</param>
    /// <param name="messages">The message sink.</param>
    /// <param name="requested">The <c>--profile</c> name, or null.</param>
    /// <param name="service">The service when the method returns <see langword="true"/>.</param>
    /// <param name="problem">The refusal of the start: a missing requested profile or a refused run override (exit 2),
    /// or a
    /// profile that cannot be created or read (exit 1).</param>
    /// <param name="exitCode">2 for a usage error, 1 otherwise; 0 when the method returns
    /// <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the start is refused.</returns>
    /// <remarks>A damaged, empty, or stale <c>active-profile.txt</c> falls back to <c>default</c> with one Warning
    /// naming the
    /// file, and the file is rewritten. A <c>--profile</c> choice is not stored.</remarks>
    internal static bool TryOpen(string folder, SettingsStorageLayout layout, ProfileOpener opener,
        IMessageSink messages, string? requested,
        [NotNullWhen(true)] out ProfileService? service, [NotNullWhen(false)] out string? problem, out int exitCode)
    {
        service = null;
        exitCode = 2;
        string name;
        if (requested is not null)
        {
            // An explicit profile must exist; default is the one name a start may create.
            if (!SettingsProfiles.Exists(folder, layout, requested) && !_IsDefault(requested))
            {
                problem = Invariant($"Profile '{StrictParameters.Clip(requested)}' does not exist; create it with profiles.create or start without --profile.");
                return false;
            }

            name = requested;
        }
        else
        {
            name = _ReadActive(folder, layout, messages);
        }

        // The default profile is created when missing, so exactly one profile is always active.
        if (_IsDefault(name) && !SettingsProfiles.Exists(folder, layout, SettingsProfiles.DefaultProfile)
            && !SettingsProfiles.TryCreate(folder, layout, SettingsProfiles.DefaultProfile, null,
                out string? createProblem))
        {
            problem = Invariant($"The profile {SettingsProfiles.DefaultProfile} cannot be created: {createProblem}");
            exitCode = 1;
            return false;
        }

        name = _Canonical(folder, layout, name);
        if (!opener.TryOpen(name, out SettingsManager? manager, out problem, out bool usage))
        {
            exitCode = usage ? 2 : 1;
            return false;
        }

        exitCode = 0;
        service = new ProfileService(folder, layout, opener, messages, new ProfileState(name, manager),
            new SemaphoreSlim(1, 1));
        return true;
    }

    /// <summary>Reads the active profile name; a missing file is created with <c>default</c>; any damage falls back to
    /// <c>default</c>
    /// with one Warning and a rewritten file.</summary>
    /// <param name="folder">The settings root.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="messages">The sink of the Warning.</param>
    /// <returns>The name to open.</returns>
    private static string _ReadActive(string folder, SettingsStorageLayout layout, IMessageSink messages)
    {
        string path = Path.Combine(folder, ActiveFileName);
        if (!File.Exists(path))
        {
            // A fresh settings root: the file is created, so the active profile is always written down (an agent can
            // read it).
            _WriteActive(folder, SettingsProfiles.DefaultProfile, messages);
            return SettingsProfiles.DefaultProfile;
        }

        string? text = _TryReadSmall(path);
        // default needs no folder yet: the start creates it right after.
        if (text is not null && ProfileNames.TryValidate(text, layout, out _) && (_IsDefault(text) || SettingsProfiles
            .Exists(folder, layout, text)))
        {
            return text;
        }

        // Empty, unreadable, too long, an invalid name, or a profile that is gone: default, said once, file repaired.
        string shown = text is null
            ? "an unreadable name"
            : Invariant($"'{StrictParameters.Clip(text)}'");
        messages.Emit(MessageType.Warning, _Source, Invariant($"{path} named {shown}, which is no profile; the profile {SettingsProfiles.DefaultProfile} is active."));
        _WriteActive(folder, SettingsProfiles.DefaultProfile, messages);
        return SettingsProfiles.DefaultProfile;
    }

    /// <summary>Reads at most <see cref="_MaxActiveFileBytes"/> bytes as UTF-8, trimmed.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The text, or null when unreadable or longer than the bound.</returns>
    /// <remarks>Security: the file is read bounded into a stack buffer. Threat: a huge or hostile file in the settings
    /// root.
    /// Rejected: <c>File.ReadAllText</c> (unbounded). Residual risk: none; a longer file is treated as
    /// damaged.</remarks>
    private static string? _TryReadSmall(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> buffer = stackalloc byte[_MaxActiveFileBytes + 1];
            int total = 0;
            int read;
            while (total < buffer.Length && (read = stream.Read(buffer[total..])) > 0)
            {
                total += read;
            }

            return total > _MaxActiveFileBytes
                ? null
                : Encoding.UTF8.GetString(buffer[..total]).TrimStart('﻿').Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Writes the active profile name through a temporary file and a move; a failure is one Warning.</summary>
    /// <param name="folder">The settings root.</param>
    /// <param name="name">The profile name.</param>
    /// <param name="messages">The sink of the Warning.</param>
    private static void _WriteActive(string folder, string name, IMessageSink messages)
    {
        string path = Path.Combine(folder, ActiveFileName);
        string temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, name, _NoMark);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            messages.Emit(MessageType.Warning, _Source, Invariant($"{path} cannot be written: {exception.Message}"));
        }
    }

    /// <summary>Whether a name is the default profile (ignoring case, as profile names compare).</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> for <c>default</c>.</returns>
    private static bool _IsDefault(string name) => string.Equals(name, SettingsProfiles.DefaultProfile, StringComparison
        .OrdinalIgnoreCase);

    /// <summary>The listed spelling of an existing profile name.</summary>
    /// <param name="folder">The settings root.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="name">A name that compares equal ignoring case.</param>
    /// <returns>The listed name, or <paramref name="name"/>.</returns>
    private static string _Canonical(string folder, SettingsStorageLayout layout, string name)
    {
        string? listed = SettingsProfiles.List(folder, layout).FirstOrDefault(listed => string.Equals(listed, name,
            StringComparison.OrdinalIgnoreCase));
        if (listed is not null)
        {
            return listed;
        }

        return name;
    }

    #endregion

    #region Operations

    /// <summary>The profile names, sorted ignoring case.</summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<string> List() => SettingsProfiles.List(_Folder, _Layout);

    /// <summary>Makes another profile active: its manager is opened fully first, then published at once; the pending
    /// values of
    /// the old profile are discarded.</summary>
    /// <param name="name">The profile name.</param>
    /// <param name="problem"><c>Profile '{name}' does not exist.</c> or why it cannot be opened.</param>
    /// <returns><see langword="true"/> when the profile is active (also when it already was).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TrySwitch(string name, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(name);
        ProfileChangedEventArgs? changed = null;
        _Operation.Wait();
        try
        {
            ProfileState old = Current;
            if (string.Equals(old.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                problem = null;
                return true;
            }

            if (!SettingsProfiles.Exists(_Folder, _Layout, name))
            {
                problem = Invariant($"Profile '{StrictParameters.Clip(name)}' does not exist.");
                return false;
            }

            // A failing open leaves the old profile active: the swap happens only after the new manager loaded.
            string canonical = _Canonical(_Folder, _Layout, name);
            if (!_Opener.TryOpen(canonical, out SettingsManager? manager, out problem, out _))
            {
                return false;
            }

            string[] discarded = [.. old.Manager.AllSettings.Where(static setting => setting.IsDirty).Select(
                static setting => setting.Name)];
            Volatile.Write(ref _Current, new ProfileState(canonical, manager));
            _WriteActive(_Folder, canonical, _Messages);
            changed = new ProfileChangedEventArgs(old.Name, canonical, discarded);
        }
        finally
        {
            _ = _Operation.Release();
        }

        // The old manager is not disposed: views readers hold stay valid; it is collected when unreferenced.
        SafeEvents.Raise(ProfileChanged, this, changed, _Messages, _Source, "ProfileService.ProfileChanged");
        problem = null;
        return true;
    }

    /// <summary>Creates a profile, empty or as a copy.</summary>
    /// <param name="name">The new name.</param>
    /// <param name="copyFrom">The profile to copy, or null.</param>
    /// <param name="problem"><c>Profile name '{name}': {rule}.</c> (no folder created), or the library's
    /// sentence.</param>
    /// <returns><see langword="true"/> when the profile exists now.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryCreate(string name, string? copyFrom, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_CheckName(name, out problem))
        {
            return false;
        }

        bool created;
        _Operation.Wait();
        try
        {
            created = SettingsProfiles.TryCreate(_Folder, _Layout, name, copyFrom, out problem);
        }
        finally
        {
            _ = _Operation.Release();
        }

        return _ListChanged(created);
    }

    /// <summary>Renames a profile that is not active.</summary>
    /// <param name="oldName">The current name.</param>
    /// <param name="newName">The new name.</param>
    /// <param name="problem">The active profile, the name rule, or the library's sentence.</param>
    /// <returns><see langword="true"/> when renamed.</returns>
    /// <exception cref="ArgumentNullException">A name is null.</exception>
    public bool TryRename(string oldName, string newName, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(oldName);
        ArgumentNullException.ThrowIfNull(newName);
        bool renamed;
        _Operation.Wait();
        try
        {
            // Renaming the active profile is refused first: the simplest rule that keeps the open manager and its
            // folder together.
            if (string.Equals(Current.Name, oldName, StringComparison.OrdinalIgnoreCase))
            {
                problem = Invariant($"Profile '{StrictParameters.Clip(oldName)}' is active; switch to another profile first.");
                return false;
            }

            renamed = _CheckName(newName, out problem) && SettingsProfiles.TryRename(_Folder, _Layout, oldName, newName,
                out problem);
        }
        finally
        {
            _ = _Operation.Release();
        }

        return _ListChanged(renamed);
    }

    /// <summary>Deletes a profile that is neither the last nor the active one.</summary>
    /// <param name="name">The profile name.</param>
    /// <param name="problem">The last profile, the active profile, or the library's sentence.</param>
    /// <returns><see langword="true"/> when deleted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryDelete(string name, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(name);
        bool deleted;
        _Operation.Wait();
        try
        {
            problem = CheckDelete(name);
            deleted = problem is null && SettingsProfiles.TryDelete(_Folder, _Layout, name, out problem);
        }
        finally
        {
            _ = _Operation.Release();
        }

        return _ListChanged(deleted);
    }

    /// <summary>Why a profile cannot be deleted: the last profile (checked first), then the active one.</summary>
    /// <param name="name">The profile name.</param>
    /// <returns>The sentence, or null when the delete may run.</returns>
    internal string? CheckDelete(string name)
    {
        IReadOnlyList<string> names = List();
        if (names.Count == 1 && string.Equals(names[0], name, StringComparison.OrdinalIgnoreCase))
        {
            return Invariant($"Profile '{StrictParameters.Clip(name)}' is the last profile and cannot be deleted.");
        }

        return string.Equals(Current.Name, name, StringComparison.OrdinalIgnoreCase)
            ? Invariant($"Profile '{StrictParameters.Clip(name)}' is active; switch to another profile first.")
            : null;
    }

    /// <summary>The name rule of a new name, before any folder is touched.</summary>
    /// <param name="name">The name.</param>
    /// <param name="problem"><c>Profile name '{name}': {rule}.</c></param>
    /// <returns><see langword="true"/> when acceptable.</returns>
    private bool _CheckName(string name, [NotNullWhen(false)] out string? problem)
    {
        // Security: a profile name becomes a folder name; the library's allow-list refuses separators, traversal,
        // device names,
        // and reserved folders. Threat: path traversal or a name Windows cannot open. Rejected: sanitizing the name
        // (the person
        // would get another folder than asked). Residual risk: none known; the library is the one rule for every
        // caller.
        if (!ProfileNames.TryValidate(name, _Layout, out string? rule))
        {
            problem = Invariant($"Profile name '{StrictParameters.Clip(name)}': {rule}.");
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>Raises <see cref="ProfilesChanged"/> after a successful list change, outside the semaphore.</summary>
    /// <param name="succeeded">Whether the operation succeeded.</param>
    /// <returns><paramref name="succeeded"/>.</returns>
    private bool _ListChanged(bool succeeded)
    {
        if (succeeded)
        {
            SafeEvents.Raise(ProfilesChanged, this, _Messages, _Source, "ProfileService.ProfilesChanged");
        }

        return succeeded;
    }

    /// <summary>Releases the semaphore at shutdown.</summary>
    internal void Dispose() => _Operation.Dispose();

    #endregion
}

/// <summary>
/// Opens the settings manager of one profile: base profile settings, the profile declarations of the application and of
/// committed plugins, the load (warnings become Warnings), the check of stored values against the value rules, then the
/// run
/// overrides of the profile scope. Thread-safe when the declarations are (they are read as a snapshot).
/// </summary>
/// <param name="folder">The settings root.</param>
/// <param name="layout">The layout.</param>
/// <param name="limits">The library limits of the application scope.</param>
/// <param name="declarations">The declarations.</param>
/// <param name="rules">The value rules.</param>
/// <param name="overrides">The run overrides.</param>
/// <param name="messages">The sink of the Warnings.</param>
internal sealed class ProfileOpener(string folder, SettingsStorageLayout layout, Func<SettingsLimitValues> limits,
    SettingsDeclarations declarations,
    ValueRules rules, RunOverrides overrides, IMessageSink messages)
{
    /// <summary>Opens one profile's manager.</summary>
    /// <param name="name">An existing profile name.</param>
    /// <param name="manager">The manager when the method returns <see langword="true"/>.</param>
    /// <param name="problem">A refused run override (exit 2 at the start) or a profile that cannot be read.</param>
    /// <param name="usage">Whether the refusal is a refused run override (a usage error).</param>
    /// <returns><see langword="false"/> when the profile cannot be used.</returns>
    internal bool TryOpen(string name, [NotNullWhen(true)] out SettingsManager? manager, [NotNullWhen(
        false)] out string? problem, out bool usage)
    {
        manager = null;
        usage = false;
        SettingsManager opened = SettingsManagerFactory.Create(layout, folder, name, limits());
        try
        {
            BaseSettings.RegisterProfile(new SettingsRegistrar(opened));
            declarations.RecordBase(SettingScopeId.Profile, opened);
            declarations.RunOn(SettingScopeId.Profile, opened);
            foreach (SettingsLoadWarning warning in opened.Load())
            {
                messages.Emit(MessageType.Warning, "settings", Invariant(
                    $"{name}: {warning.GroupName}/{warning.SettingName}: {warning.Message}"));
            }
        }
        catch (PersistenceSettingsException exception)
        {
            opened.Dispose();
            problem = Invariant($"The profile {name} cannot be read: {exception.Message}");
            return false;
        }

        // (1) Stored values the rules refuse go back to their default in memory, said once each; before the overrides,
        // so an
        // override is never taken for a stored value.
        foreach (Setting setting in opened.AllSettings)
        {
            if (!rules.TryCheck(setting.Name, setting.Value, out string? refused))
            {
                setting.ResetToDefault();
                messages.Emit(MessageType.Warning, "settings", Invariant($"{name}: {refused} The default is used."));
            }
        }

        // (2) The run overrides of the profile scope; a refusal is the start's usage error, not a Warning.
        if (!overrides.TryApplyTo(opened, out problem))
        {
            usage = true;
            opened.Dispose();
            return false;
        }

        manager = opened;
        return true;
    }
}
