// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>What a person sees of one instance: its display name and its palette color. The id
/// (<see cref="TargetInstanceId"/>)
/// never changes; the face may change while the instance lives.</summary>
/// <param name="Name">The display name: 1 to <see cref="InstanceName.MaxLength"/> characters under the rule of
/// <see cref="InstanceName.TryCheck"/>, unique within the kind (ordinal, ignoring case).</param>
/// <param name="Color">The palette color, 1 to <see cref="DataPalette.Count"/>, or null for none (a neutral
/// mark).</param>
/// <remarks>Omitted validation: a plain value; <see cref="TargetRegistry"/> checks both members when it stores a face,
/// so a face the
/// registry hands out always holds.</remarks>
/// <seealso cref="InstanceName"/>
/// <seealso cref="TargetRegistry"/>
public sealed record InstanceFace(string Name, int? Color);

/// <summary>The rule of an instance display name: 1 to 64 letters, digits, spaces, and <c>. _ - ( ) #</c>, without a
/// space at either
/// end. Pure; thread-safe.</summary>
/// <remarks>
/// Security: a display name is untrusted text: an agent, the command line, or another window typed it, and every window
/// shows it
/// in labels, tooltips, and badges. Threat: markup (<c>&lt;</c>), control characters and line breaks, bidirectional
/// overrides that
/// reorder what a person reads, and length that breaks the layout. Mitigation: an allow-list of characters and a length
/// bound,
/// checked where every surface stores a name (<see cref="TargetRegistry"/>). Rejected: escaping only, which keeps the
/// page safe but
/// still lets a control character, an override, or 10,000 characters break the layout and mislead the reader. Residual
/// risk: none
/// known; letters of every script pass, so two names may look alike (a homoglyph), which is a matter of naming, not of
/// safety.
/// The bound is a format rule of the name, not a limit: it holds for every instance on every surface and has no
/// setting.
/// Sync: the three sentences of <see cref="TryCheck"/> with NetworkInspector.BaseApp/README.md § Instances.
/// </remarks>
/// <seealso cref="InstanceFace"/>
public static class InstanceName
{
    /// <summary>The most characters of a display name: 64.</summary>
    public const int MaxLength = 64;

    /// <summary>The refusal of a name outside 1 to <see cref="MaxLength"/> characters.</summary>
    internal const string LengthProblem = "An instance name needs 1 to 64 characters.";

    /// <summary>The refusal of a name with a space at either end.</summary>
    internal const string EdgeProblem = "An instance name may not start or end with a space.";

    /// <summary>The refusal of a name with a character outside the allowed set.</summary>
    internal const string CharacterProblem = "An instance name may hold letters, digits, spaces, and . _ - ( ) # only.";

    /// <summary>1 to 64 letters, digits, spaces, and . _ - ( ) #; no space at either end.</summary>
    /// <param name="name">The name; null and empty are refused.</param>
    /// <param name="problem">When the method returns <see langword="false"/>, one sentence that names the broken rule,
    /// in this order
    /// of checks: length (<c>An instance name needs 1 to 64 characters.</c>), edge space (<c>An instance name may not
    /// start or end with
    /// a space.</c>), characters
    /// (<c>An instance name may hold letters, digits, spaces, and . _ - ( ) # only.</c>).</param>
    /// <returns><see langword="true"/> when the name holds the rule.</returns>
    /// <remarks>A letter is <see cref="char.IsLetter(char)"/> and a digit <see cref="char.IsDigit(char)"/> of one
    /// UTF-16 unit, so a
    /// precomposed <c>ü</c> passes, while a combining mark, a character outside the basic plane (an emoji), and every
    /// control or
    /// format character are refused. Uniqueness within the kind is the registry's check, not this rule's. Cost: one
    /// pass, no
    /// allocation.</remarks>
    /// <example>
    /// <code>
    /// bool accepted = InstanceName.TryCheck("Tür 1 (Süd) #2", out _);        // true
    /// bool refused = InstanceName.TryCheck("a&lt;b", out string? problem);    // false, the character sentence
    /// </code>
    /// </example>
    public static bool TryCheck(string? name, [NotNullWhen(false)] out string? problem)
    {
        // Length first: an empty or overlong name gets the one sentence that tells the caller the range.
        if (string.IsNullOrEmpty(name) || name.Length > MaxLength)
        {
            problem = LengthProblem;
            return false;
        }

        if (name[0] == ' ' || name[^1] == ' ')
        {
            problem = EdgeProblem;
            return false;
        }

        // The allow-list: every other character, including tabs, line breaks, and bidirectional controls, is refused.
        foreach (char c in name)
        {
            if (!char.IsLetter(c) && !char.IsDigit(c) && c is not (' ' or '.' or '_' or '-' or '(' or ')' or '#'))
            {
                problem = CharacterProblem;
                return false;
            }
        }

        problem = null;
        return true;
    }
}
