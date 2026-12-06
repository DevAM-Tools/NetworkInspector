// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The drawing of one icon: what <see cref="IconView"/> places inside its <c>svg</c> element.</summary>
/// <param name="ViewBox">The coordinate box of the drawing, as given (<c>0 0 24 24</c> for the bundled icons); the
/// renderer escapes it
/// as an attribute value.</param>
/// <param name="Inner">The inner SVG markup: a drawing of the bundled set of <see cref="Icons"/> (embedded in the
/// assembly, every drawing
/// checked by <see cref="ApplicationIconCheck"/> in the tests), or the re-serialized output of
/// <see cref="ApplicationIconCheck.TryClean"/>
/// (allow-listed elements and attributes, attribute values and text escaped).</param>
/// <remarks>Invariant: <paramref name="Inner"/> never holds markup that did not pass <see cref="ApplicationIconCheck"/>
/// or come from
/// <see cref="Icons"/>, because <see cref="IconView"/> renders it as raw markup.</remarks>
internal sealed record IconDrawing(string ViewBox, string Inner);

/// <summary>Every icon one application can name: the bundled set of <see cref="Icons"/> and the application's own icons
/// added with
/// <see cref="ShellBuilder.AddIcon"/>. Every icon place of the shell (rail, app menu, tools, status bar, context menu)
/// draws through it,
/// and a name it does not know draws the neutral icon (<see cref="Icons.File"/>).</summary>
/// <remarks>One catalog per application (the web host registers it as a singleton), never a static of the application's
/// icons,
/// because several applications run in one test process. Immutable after construction; thread-safe. Cost: one
/// frozen-dictionary
/// lookup per icon and render, no allocation.
/// Architecture: docs/architecture.md § BaseApp. Sync: NetworkInspector.BaseApp/README.md § Application icons.
/// </remarks>
/// <seealso cref="ApplicationIconCheck"/>
/// <seealso cref="Icons"/>
internal sealed class IconCatalog
{
    #region Catalog

    /// <summary>The coordinate box of every bundled icon, and of an application icon whose SVG names none.</summary>
    internal const string DefaultViewBox = "0 0 24 24";

    /// <summary>The longest icon name.</summary>
    internal const int MaxNameLength = 64;

    /// <summary>The bundled icons by name, built once from the complete set of <see cref="Icons"/>
    /// (<see cref="Icons.Names"/>).</summary>
    /// <remarks>Invariant: holds only the bundled drawings (an embedded asset of this assembly), so sharing it between
    /// applications
    /// shares no application's state.</remarks>
    private static readonly FrozenDictionary<string, IconDrawing> _Bundled = _BuildBundled();

    /// <summary>A catalog of the bundled icons only: the catalog of a run whose application adds none, and of a
    /// component rendered
    /// without the web host (component tests).</summary>
    /// <remarks>Invariant: never holds an application icon (see <see cref="_Bundled"/>).</remarks>
    internal static IconCatalog Bundled { get; } = new(new Dictionary<string, IconDrawing>(StringComparer.Ordinal));

    /// <summary>The bundled icons and the application's icons by name.</summary>
    private readonly FrozenDictionary<string, IconDrawing> _Drawings;

    /// <summary>The names of the application's own icons.</summary>
    private readonly FrozenSet<string> _Application;

    /// <summary>Creates the catalog of one application.</summary>
    /// <param name="application">The application's icons by name, each checked by
    /// <see cref="ApplicationIconCheck.TryClean"/> and by
    /// the name rule of <see cref="NameProblem"/>; copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="application"/> is null.</exception>
    /// <exception cref="ArgumentException">A name is a bundled icon's: an application icon never replaces a base
    /// icon.</exception>
    internal IconCatalog(IReadOnlyDictionary<string, IconDrawing> application)
    {
        ArgumentNullException.ThrowIfNull(application);
        Dictionary<string, IconDrawing> all = new(_Bundled, StringComparer.Ordinal);
        foreach (KeyValuePair<string, IconDrawing> icon in application)
        {
            // Invariant: ShellBuilder.AddIcon refuses a bundled name before it stages an icon; this guard keeps the
            // rule for any caller.
            if (!all.TryAdd(icon.Key, icon.Value))
            {
                throw new ArgumentException(Invariant($"The icon {icon.Key} is taken: a base icon."), nameof(application));
            }
        }

        _Drawings = all.ToFrozenDictionary(StringComparer.Ordinal);
        _Application = application.Keys.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>Whether a name draws an icon of this catalog (a bundled one or one of the application's).</summary>
    /// <param name="name">The icon name.</param>
    /// <returns><see langword="true"/> when known; <see langword="false"/> for an unknown name (it draws the neutral
    /// icon).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    internal bool Contains(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _Drawings.ContainsKey(name);
    }

    /// <summary>The drawing of an icon.</summary>
    /// <param name="name">The icon name.</param>
    /// <returns>The drawing; the neutral icon (<see cref="Icons.File"/>) for a name the catalog does not
    /// know.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    internal IconDrawing Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _Drawings.TryGetValue(name, out IconDrawing? drawing)
            ? drawing
            : _Bundled[Icons.File];
    }

    /// <summary>Whether a name is one of the application's own icons (not a bundled one).</summary>
    /// <param name="name">The icon name.</param>
    /// <returns><see langword="true"/> for an icon added with <see cref="ShellBuilder.AddIcon"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    internal bool IsApplicationIcon(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _Application.Contains(name);
    }

    /// <summary>Builds the bundled drawings once.</summary>
    /// <returns>Name → drawing for every icon of the bundled set.</returns>
    private static FrozenDictionary<string, IconDrawing> _BuildBundled()
    {
        Dictionary<string, IconDrawing> bundled = new(StringComparer.Ordinal);
        foreach (string name in Icons.Names)
        {
            _ = Icons.TryGetDrawing(name, out string? inner);
            bundled[name] = new IconDrawing(DefaultViewBox, inner!); // Non-null: the name comes from the set itself.
        }

        return bundled.ToFrozenDictionary(StringComparer.Ordinal);
    }

    #endregion

    #region Name rule

    /// <summary>Checks an icon name: lower-case letters, digits, and dashes, in parts joined by single dots
    /// (<c>sample.flask</c>), 1 to
    /// 64 characters. The bundled names (<c>trash-2</c>) follow the same rule.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The problem sentence that names the name, or null for a valid name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <remarks>
    /// Sync: the same rule as the page and action icon names of NetworkInspector.BaseApp.Core (<c>Pages</c>,
    /// <c>Actions</c>).
    /// A loop, not a regular expression: no backtracking and no allocation.</remarks>
    internal static string? NameProblem(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return IsValidName(name)
            ? null
            : Invariant($"The icon name '{WebMessages.Clip(name)}' must be lower-case letters, digits, dashes, and dots, at most {MaxNameLength} characters.");
    }

    /// <summary>Whether a name follows the rule of <see cref="NameProblem"/>.</summary>
    /// <param name="name">The name, or null.</param>
    /// <returns><see langword="true"/> for a valid name; <see langword="false"/> for null.</returns>
    internal static bool IsValidName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return false;
        }

        // A dot only between two parts: none first, none last, never two in a row.
        bool afterDot = true;
        foreach (char c in name)
        {
            if (c == '.')
            {
                if (afterDot)
                {
                    return false;
                }

                afterDot = true;
            }
            else if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
            {
                afterDot = false;
            }
            else
            {
                return false;
            }
        }

        return !afterDot;
    }

    #endregion
}
