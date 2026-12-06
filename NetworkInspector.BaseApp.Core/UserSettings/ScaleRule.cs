// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.UserSettings;

/// <summary>The one home of the UI scale rule: 90 to 200 percent in steps of 10, offered as a list of
/// choices.</summary>
/// <remarks>Pure; thread-safe. The range is the requirement's value (a display rule, not a trust-boundary limit): 200 %
/// keeps a
/// shared 4K screen readable from a distance, 90 % keeps a dense view on a small screen.
/// <see cref="BaseSettings.RegisterProfile"/>
/// declares the choices; <see cref="UiCommands.SetScale"/> checks <c>ui.scale.set</c> with <see cref="TryRead"/> and
/// <see cref="Refusal"/> before anything is pending. Sync: <c>NetworkInspector.BaseApp/Styling/StyleAssets.cs</c>
/// <c>Appearance.ToPercent</c> repeats the range (the web package sees no internal of the core).</remarks>
internal static class ScaleRule
{
    #region Range and choices

    /// <summary>The setting key.</summary>
    internal const string Key = "ui.scale";

    /// <summary>The smallest scale in percent.</summary>
    internal const long Minimum = 90;

    /// <summary>The largest scale in percent.</summary>
    internal const long Maximum = 200;

    /// <summary>The step between two choices.</summary>
    internal const long Step = 10;

    /// <summary>The scale of a fresh profile.</summary>
    internal const long Default = 100;

    /// <summary>The choices in rising order: the name a person sees (<c>120 %</c>) and the number stored and sent by
    /// agents.</summary>
    internal static IReadOnlyList<(string Name, ulong Value)> Choices { get; } = _BuildChoices();

    /// <summary>Builds the twelve choices once.</summary>
    /// <returns>The choices, <see cref="Minimum"/> first and <see cref="Maximum"/> last.</returns>
    private static (string Name, ulong Value)[] _BuildChoices()
    {
        // The constants keep every number small and positive, so neither the count nor the cast can overflow.
        (string Name, ulong Value)[] choices = new (string Name, ulong Value)[((Maximum - Minimum) / Step) + 1];
        for (int index = 0; index < choices.Length; index++)
        {
            long percent = Minimum + (index * Step);
            choices[index] = (Invariant($"{percent} %"), (ulong)percent);
        }

        return choices;
    }

    #endregion

    #region Checks

    /// <summary>Whether a number is one of the choices.</summary>
    /// <param name="percent">The number.</param>
    /// <returns><see langword="true"/> for 90, 100, …, 200.</returns>
    internal static bool IsAllowed(long percent) => percent is >= Minimum and <= Maximum && percent % Step == 0;

    /// <summary>Reads an allowed scale from a JSON value.</summary>
    /// <param name="value">The value an agent sent.</param>
    /// <param name="percent">The scale when the method returns <see langword="true"/>; undefined otherwise.</param>
    /// <returns><see langword="true"/> for a JSON number that is a whole number and one of the choices.</returns>
    /// <remarks>A string, a fraction, <c>null</c>, or a number beyond the 64-bit range is refused, never converted: an
    /// agent learns
    /// the rule instead of getting a value it did not send.</remarks>
    internal static bool TryRead(JsonElement value, out long percent)
    {
        percent = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out percent) && IsAllowed(percent);
    }

    /// <summary>The refusal sentence for a value that is not a choice.</summary>
    /// <param name="text">The value as the caller sent it; clipped to 64 characters before it is echoed.</param>
    /// <returns><c>ui.scale: '{text}' is not allowed. Use 90 to 200 in steps of 10.</c></returns>
    internal static string Refusal(string text) =>
        Invariant($"{Key}: '{StrictParameters.Clip(text)}' is not allowed. Use {Minimum} to {Maximum} in steps of {Step}.");

    #endregion
}
