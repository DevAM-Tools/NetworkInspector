// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.UserSettings;

/// <summary>
/// Where a setting lives: the application scope (one per settings folder), the profile scope (the active profile), or
/// the scope
/// of one target instance (<c>counter:1</c>). A scope kind of an instance scope is the pair (target kind, null).
/// </summary>
/// <param name="Kind"><c>application</c>, <c>profile</c>, or a target kind.</param>
/// <param name="Instance">The target instance, or <see langword="null"/> for the application scope, the profile scope,
/// and a
/// scope kind.</param>
/// <remarks>Immutable; thread-safe.</remarks>
/// <seealso cref="SettingsService"/>
public readonly record struct SettingScopeId(string Kind, string? Instance)
{
    #region Well-known scopes

    /// <summary>The kind text of the application scope.</summary>
    private const string _ApplicationKind = "application";

    /// <summary>The kind text of the profile scope.</summary>
    private const string _ProfileKind = "profile";

    /// <summary>The application scope: saved in the <c>application</c> folder of the settings root.</summary>
    public static SettingScopeId Application { get; } = new(_ApplicationKind, null);

    /// <summary>The profile scope: saved in the folder of the active profile.</summary>
    public static SettingScopeId Profile { get; } = new(_ProfileKind, null);

    /// <summary>The scope of one target instance: in memory, ends with the instance.</summary>
    /// <param name="instance">The target instance.</param>
    /// <returns>The scope <c>kind:instance</c>.</returns>
    public static SettingScopeId Of(TargetInstanceId instance) => new(instance.Kind, instance.Instance);

    /// <summary>Whether this is the application or the profile scope, whose applied values are saved.</summary>
    internal bool IsPersisted => Instance is null && (Kind == _ApplicationKind || Kind == _ProfileKind);

    /// <summary>The text form: <c>application</c>, <c>profile</c>, <c>kind:instance</c>, or the bare kind of a scope
    /// kind.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Instance is null
        ? Kind
        : Kind + ":" + Instance;

    #endregion

    #region Parse

    /// <summary>Parses the text form a command or a run override gives.</summary>
    /// <param name="text">The text.</param>
    /// <param name="scope">The scope when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>Scope '{text}' is not application, profile, or kind:instance.</c> with the text
    /// clipped.</param>
    /// <returns><see langword="true"/> for a valid text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static bool TryParse(string text, out SettingScopeId scope, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.Equals(text, _ApplicationKind, StringComparison.Ordinal))
        {
            scope = Application;
            problem = null;
            return true;
        }

        if (string.Equals(text, _ProfileKind, StringComparison.Ordinal))
        {
            scope = Profile;
            problem = null;
            return true;
        }

        // An instance scope has the syntax of a target instance; whether it exists now is the service's question.
        if (TargetInstanceId.TryParse(text, out TargetInstanceId instance, out _))
        {
            scope = Of(instance);
            problem = null;
            return true;
        }

        scope = default;
        problem = Invariant($"Scope '{StrictParameters.Clip(text)}' is not application, profile, or kind:instance.");
        return false;
    }

    #endregion
}
