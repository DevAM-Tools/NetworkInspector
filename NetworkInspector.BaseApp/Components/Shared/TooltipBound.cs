// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The bound of every tooltip: at most <see cref="Characters"/> characters and <see cref="Lines"/> lines; a
/// longer text
/// ends with a line break and <see cref="BaseTexts.TooltipContinues"/>. The tooltip layer of <c>shell.js</c> applies it
/// when a tip
/// shows; these constants name it on the .NET side.</summary>
/// <remarks>A display rule, not a trust-boundary limit: it keeps a tooltip readable and inside the window, and the full
/// text stays
/// reachable through the element itself (its copy action, its details).
/// Sync: <c>wwwroot/shell.js</c> <c>tipChars</c> and
/// <c>tipLines</c>; README § Shell (Tooltips).</remarks>
internal static class TooltipBound
{
    /// <summary>The most characters (UTF-16 code units, as the browser counts a string) a tooltip shows before the
    /// note.</summary>
    internal const int Characters = 600;

    /// <summary>The most lines a tooltip shows before the note; a line ends at a line feed.</summary>
    internal const int Lines = 12;
}
