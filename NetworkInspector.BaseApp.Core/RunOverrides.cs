// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>A rule on top of the settings library for one key.</summary>
/// <param name="key">The setting key.</param>
/// <param name="value">The parsed value.</param>
/// <param name="problem">The complete refusal sentence, which names the key, or null.</param>
/// <returns><see langword="true"/> when the value is allowed or no rule exists for the key.</returns>
internal delegate bool ExtraValueRule(string key, SettingValue value, [NotNullWhen(false)] out string? problem);

/// <summary>
/// The <c>--set</c> values of one run: applied to every settings manager that holds their key, never saved.
/// Thread-safe: the
/// overrides are immutable after construction and the applied keys are a concurrent set, because a profile switch and a
/// plugin's
/// late settings apply them while pages read <see cref="IsSetForThisRun"/>.
/// </summary>
/// <seealso cref="RunOverride"/>
internal sealed class RunOverrides
{
    #region State

    /// <summary>The overrides in command-line order, one per key; a later override of a key replaced the earlier one in
    /// place.</summary>
    private readonly List<RunOverride> _Ordered;

    /// <summary>The keys a manager held and applied in this run (ordinal).</summary>
    private readonly ConcurrentDictionary<string, byte> _Applied = new(StringComparer.Ordinal);

    /// <summary>Takes the overrides in command-line order; a later override of the same key wins (ordinal key compare).
    /// The
    /// command-line parser refuses a repeated key, so this rule serves programmatic callers only.</summary>
    /// <param name="overrides">The overrides of the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="overrides"/> or one of its items is null.</exception>
    internal RunOverrides(IReadOnlyList<RunOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);

        // One entry per key in the position of its first appearance, with the value of its last appearance.
        _Ordered = new List<RunOverride>(overrides.Count);
        Dictionary<string, int> positions = new(overrides.Count, StringComparer.Ordinal);
        foreach (RunOverride item in overrides)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (positions.TryGetValue(item.Key, out int position))
            {
                _Ordered[position] = item;
            }
            else
            {
                positions.Add(item.Key, _Ordered.Count);
                _Ordered.Add(item);
            }
        }
    }

    #endregion

    #region Apply

    /// <summary>The rules the settings library does not model, or <see langword="null"/> when there are none. One table
    /// checks
    /// every way a value enters (the Settings page, <c>settings.set</c>, and a run override), so a run override is
    /// refused like
    /// the same value typed on the page.</summary>
    internal ExtraValueRule? ExtraRule { get; set; }

    /// <summary>Applies every override whose key <paramref name="manager"/> holds: parses the text with
    /// <see cref="SettingValueText.TryParse(IReadOnlySetting, string, out SettingValue, out SettingProblem?)"/>, sets
    /// it pending,
    /// and applies only that key. Nothing is saved.</summary>
    /// <param name="manager">The settings manager of one scope.</param>
    /// <param name="problem">The first refused value as <c>--set {key}: {text} is not one of {names}</c> when the
    /// setting is an
    /// enumeration and the text names none of its values, otherwise <c>--set {key}: {SettingProblem.Message}</c>; a
    /// refusal of
    /// <see cref="ExtraRule"/> already names the key and is used as it is.</param>
    /// <returns><see langword="false"/> when a value is refused; the manager then holds no value of that
    /// override.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manager"/> is null.</exception>
    /// <remarks>Invariant: the core never calls <c>SettingsManager.Save()</c>; it saves with <c>SaveChanged(keys)</c>
    /// and only
    /// keys a user applied, so a run override is never written.</remarks>
    internal bool TryApplyTo(SettingsManager manager, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(manager);
        foreach (RunOverride item in _Ordered)
        {
            Setting? setting = manager.GetSetting(item.Key);
            if (setting is null)
            {
                continue;
            }

            // Parse with the library, then the extra rule; only a value both accept becomes pending and applied.
            if (!SettingValueText.TryParse(setting, item.ValueText, out SettingValue value,
                out SettingProblem? parseProblem))
            {
                problem = _ParseRefusal(setting, item, parseProblem);
                return false;
            }

            if (ExtraRule is { } rule && !rule(item.Key, value, out string? ruleProblem))
            {
                problem = ruleProblem;
                return false;
            }

            if (!setting.TrySetPendingValue(value, out SettingProblem? setProblem))
            {
                problem = Invariant($"--set {item.Key}: {setProblem.Message}");
                return false;
            }

            // Apply returns false when the value equals the current one; the key is set for this run either way.
            _ = setting.Apply();
            _ = _Applied.TryAdd(item.Key, 0);
        }

        problem = null;
        return true;
    }

    /// <summary>The refusal sentence of a text the library could not parse.</summary>
    /// <param name="setting">The setting the text was meant for.</param>
    /// <param name="item">The override.</param>
    /// <param name="parseProblem">The library's problem.</param>
    /// <returns>The sentence, starting with <c>--set {key}: </c>.</returns>
    private static string _ParseRefusal(Setting setting, RunOverride item, SettingProblem parseProblem)
    {
        // An enumeration lists its names in declaration order, so the person sees every allowed word.
        if (parseProblem.Kind == SettingProblemKind.UnknownEnum && setting.EnumMetadata is { } metadata)
        {
            StringBuilder names = new();
            foreach (EnumSettingValue allowed in metadata.AllowedValues)
            {
                if (names.Length > 0)
                {
                    _ = names.Append(", ");
                }

                _ = names.Append(allowed.Name);
            }

            return Invariant($"--set {item.Key}: {item.ValueText} is not one of {names}");
        }

        return Invariant($"--set {item.Key}: {parseProblem.Message}");
    }

    #endregion

    #region Queries

    /// <summary>Whether <paramref name="key"/> holds a value of this run (state SetForThisRun on the Settings
    /// page).</summary>
    /// <param name="key">The setting key.</param>
    /// <returns><see langword="true"/> when a manager applied an override of the key.</returns>
    internal bool IsSetForThisRun(string key) => _Applied.ContainsKey(key);

    /// <summary>The overrides no manager held so far, in command-line order; checked after every scope is
    /// open.</summary>
    internal IReadOnlyList<RunOverride> Unapplied
    {
        get
        {
            List<RunOverride> unapplied = [];
            foreach (RunOverride item in _Ordered)
            {
                if (!_Applied.ContainsKey(item.Key))
                {
                    unapplied.Add(item);
                }
            }

            return unapplied;
        }
    }

    #endregion
}
