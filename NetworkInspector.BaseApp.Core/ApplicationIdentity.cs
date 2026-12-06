// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// Who the application is: its technical name, the name people read, the folder name of its settings, and its version.
/// Immutable; checked once at start by <see cref="CoreBuilder.BuildAsync"/> through <see cref="TryValidate"/>.
/// </summary>
/// <param name="Name">Technical name, 1 to 100 letters, digits, dots, dashes, or underscores, starting with a
/// letter.</param>
/// <param name="DisplayName">Name in titles and the About page, 1 to 100 characters, no control character.</param>
/// <param name="SettingsFolderName">Folder name under the user's application data folder, 1 to 64 letters, digits,
/// dots,
/// dashes, or underscores, starting with a letter or digit, not ending with a dot, not a device name.</param>
/// <param name="Version">Version text of the application, a semantic version (SemVer 2.0: three numeric parts, optional
/// pre-release,
/// build metadata allowed and ignored in comparisons), 1 to 64 characters. Plugins compare it with the host version
/// they require.</param>
/// <seealso cref="CoreOptions"/>
/// <seealso cref="SemanticVersion"/>
public sealed record ApplicationIdentity(string Name, string DisplayName, string SettingsFolderName, string Version)
{
    #region Rules

    /// <summary>Longest <see cref="Name"/> and <see cref="DisplayName"/>: a display rule for titles, not a format
    /// fact.</summary>
    private const int _MaxNameLength = 100;

    /// <summary>Longest <see cref="SettingsFolderName"/>: short enough that every path below the folder stays far from
    /// path limits.</summary>
    private const int _MaxFolderLength = 64;

    /// <summary>Longest <see cref="Version"/> text: a semantic version with a pre-release and build part fits
    /// easily.</summary>
    private const int _MaxVersionLength = 64;

    #endregion

    #region Creation

    /// <summary>Creates the identity with the version of the entry assembly.</summary>
    /// <param name="name">Technical name; see <see cref="Name"/>.</param>
    /// <param name="displayName">Name people read; see <see cref="DisplayName"/>.</param>
    /// <param name="settingsFolderName">Folder name of the settings; see <see cref="SettingsFolderName"/>.</param>
    /// <returns>The identity; not yet validated.</returns>
    /// <remarks>The version is the <see cref="AssemblyInformationalVersionAttribute"/> of the entry assembly without
    /// the
    /// <c>+build</c> suffix (the SDK appends <c>+&lt;commit&gt;</c>; cut at the first <c>+</c> so the text stays a
    /// clean semantic
    /// version and the build hash does not reach the About page or the plugin compatibility text), else the assembly
    /// version
    /// with three parts, else <c>0.0.0</c> (no entry assembly, for example under a test host). Not checked here: an
    /// informational version such as <c>1.0</c> is refused by <see cref="TryValidate"/> with the fact, not
    /// rewritten.</remarks>
    public static ApplicationIdentity FromEntryAssembly(string name, string displayName, string settingsFolderName) =>
        new(name, displayName, settingsFolderName, _VersionOf(Assembly.GetEntryAssembly()));

    /// <summary>The version text of an assembly by the rule of <see cref="FromEntryAssembly"/>.</summary>
    /// <param name="assembly">The entry assembly, or <see langword="null"/>.</param>
    /// <returns>The version text.</returns>
    private static string _VersionOf(Assembly? assembly) =>
        VersionFrom(assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            assembly?.GetName().Version);

    /// <summary>
    /// Maps the informational version and the assembly version to the identity version: the informational version
    /// without
    /// everything from its first <c>+</c>, else the assembly version with three parts, else <c>0.0.0</c>.
    /// </summary>
    /// <param name="informationalVersion">The informational version, or <see langword="null"/>.</param>
    /// <param name="assemblyVersion">The assembly version, or <see langword="null"/>.</param>
    /// <returns>The version text; never <see langword="null"/>.</returns>
    internal static string VersionFrom(string? informationalVersion, Version? assemblyVersion)
    {
        // The informational version wins; the build suffix after '+' is cut, never interpreted.
        if (!string.IsNullOrEmpty(informationalVersion))
        {
            int plus = informationalVersion.IndexOf('+', StringComparison.Ordinal);
            return plus < 0
                ? informationalVersion
                : informationalVersion[..plus];
        }

        return assemblyVersion is null
            ? "0.0.0"
            : Invariant($"{assemblyVersion.Major}.{assemblyVersion.Minor}.{Math.Max(0, assemblyVersion.Build)}");
    }

    #endregion

    #region Validation

    /// <summary>Checks every member against its rule.</summary>
    /// <param name="problem">The bare fact of the first broken rule, one sentence (for example <c>Name is empty.</c>);
    /// the
    /// caller (the start) adds what to do.</param>
    /// <returns><see langword="true"/> when every member holds its rule.</returns>
    /// <remarks>A <see langword="null"/> member counts as empty. The character checks are loops over the span (no
    /// regex), and
    /// the semantic check allocates nothing.</remarks>
    public bool TryValidate([NotNullWhen(false)] out string? problem)
    {
        problem = _NameProblem() ?? _DisplayNameProblem() ?? _FolderProblem() ?? _VersionProblem();
        return problem is null;
    }

    /// <summary>Reads <see cref="Version"/> as a semantic version: the host version that the plugin scan compares with
    /// the
    /// versions plugins require (the plugin composition hands it to <c>PluginLoaderOptions.HostVersion</c>).</summary>
    /// <param name="version">The parsed version; <c>default</c> when the text is not a semantic version.</param>
    /// <returns><see langword="true"/> for a valid semantic version; always true for an identity that passed
    /// <see cref="TryValidate"/>.</returns>
    public bool TryGetSemanticVersion(out SemanticVersion version) => SemanticVersion.TryParse(Version, out version);

    /// <summary>The first broken rule of <see cref="Name"/>, or <see langword="null"/>.</summary>
    /// <returns>The problem sentence or <see langword="null"/>.</returns>
    private string? _NameProblem()
    {
        if (string.IsNullOrEmpty(Name))
        {
            return "Name is empty.";
        }

        if (Name.Length > _MaxNameLength)
        {
            return Invariant($"Name '{Name}' is longer than {_MaxNameLength} characters.");
        }

        return char.IsAsciiLetter(Name[0]) && _AllNameCharacters(Name)
            ? null
            : Invariant($"Name '{Name}' holds a character other than letters, digits, dots, dashes, and underscores, or does not start with a letter.");
    }

    /// <summary>The first broken rule of <see cref="DisplayName"/>, or <see langword="null"/>.</summary>
    /// <returns>The problem sentence or <see langword="null"/>.</returns>
    private string? _DisplayNameProblem()
    {
        if (string.IsNullOrEmpty(DisplayName))
        {
            return "DisplayName is empty.";
        }

        if (DisplayName.Length > _MaxNameLength)
        {
            return Invariant($"DisplayName is longer than {_MaxNameLength} characters.");
        }

        foreach (char c in DisplayName)
        {
            if (char.IsControl(c))
            {
                return "DisplayName holds a control character.";
            }
        }

        return null;
    }

    /// <summary>The first broken rule of <see cref="SettingsFolderName"/>, or <see langword="null"/>.</summary>
    /// <returns>The problem sentence or <see langword="null"/>.</returns>
    private string? _FolderProblem()
    {
        if (string.IsNullOrEmpty(SettingsFolderName))
        {
            return "SettingsFolderName is empty.";
        }

        if (SettingsFolderName.Length > _MaxFolderLength)
        {
            return Invariant($"SettingsFolderName '{SettingsFolderName}' is longer than {_MaxFolderLength} characters.");
        }

        // Security: the name becomes a folder below the user's application data; the allow-list keeps separators and
        // ".."
        // out, and a trailing dot or a device name would address another file on Windows.
        if (!char.IsAsciiLetterOrDigit(SettingsFolderName[0]) || SettingsFolderName[^1] == '.' || !_AllNameCharacters(
            SettingsFolderName))
        {
            return Invariant($"SettingsFolderName '{SettingsFolderName}' holds a character other than letters, digits, dots, dashes, and underscores, starts with another character than a letter or digit, or ends with a dot.");
        }

        return StorageNames.IsDeviceName(SettingsFolderName)
            ? Invariant($"SettingsFolderName '{SettingsFolderName}' is a device name.")
            : null;
    }

    /// <summary>The first broken rule of <see cref="Version"/>, or <see langword="null"/>.</summary>
    /// <returns>The problem sentence or <see langword="null"/>.</returns>
    private string? _VersionProblem()
    {
        if (string.IsNullOrEmpty(Version))
        {
            return "Version is empty.";
        }

        if (Version.Length > _MaxVersionLength)
        {
            return Invariant($"Version '{Version}' is longer than {_MaxVersionLength} characters.");
        }

        // The version text is not echoed: a start refusal shows the fact only, as for the other members.
        return SemanticVersion.TryParse(Version, out _)
            ? null
            : "Version is not a semantic version.";
    }

    /// <summary>Whether every character is an ASCII letter, digit, dot, dash, or underscore.</summary>
    /// <param name="text">The text to check.</param>
    /// <returns><see langword="true"/> when every character is allowed.</returns>
    private static bool _AllNameCharacters(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not '.' and not '-' and not '_')
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region Settings folder

    /// <summary>The settings folder of this application when no <c>--settings-path</c> is given: the user's application
    /// data
    /// folder plus <see cref="SettingsFolderName"/> (Windows <c>%APPDATA%</c>, Linux <c>~/.config</c>, macOS
    /// <c>~/Library/Application Support</c>). Reads no file; command-line verbs use it without composing the
    /// core.</summary>
    /// <returns>The fully qualified folder path.</returns>
    /// <remarks>
    /// Sync: <see cref="SettingsManagerFactory.ResolvePath"/> computes the same path for a layout of this name.
    /// </remarks>
    public string DefaultSettingsFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), SettingsFolderName);

    /// <summary>Name of the folder below the settings folder root that holds the attach records of running instances.
    /// Reserved in the settings layout, so it never lists as a profile.</summary>
    /// <remarks>
    /// Sync: <c>BaseFolders.Reserved</c> passes it in the reserved-folder list of the <c>SettingsStorageLayout</c>;
    /// the
    /// attach records of the web package write below it without composing the core.</remarks>
    public const string AttachFolderName = "run";

    #endregion
}
