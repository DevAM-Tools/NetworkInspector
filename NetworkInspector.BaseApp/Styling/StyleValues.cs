// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Styling;

/// <summary>The roles a color token plays; the contrast check pairs tokens by role.</summary>
internal enum TokenRole : byte
{
    /// <summary>The page background.</summary>
    Background,

    /// <summary>A panel, card, or hover surface.</summary>
    Surface,

    /// <summary>Text drawn on a background or surface.</summary>
    Text,

    /// <summary>A border or divider line.</summary>
    Line,

    /// <summary>The focus outline.</summary>
    FocusRing,

    /// <summary>The accent fill.</summary>
    Accent,

    /// <summary>A state background (ok, bad).</summary>
    State,

    /// <summary>An overlay (scrim, shadow, tooltip surface).</summary>
    Overlay,

    /// <summary>A strong fill that carries on-fill text.</summary>
    Fill,

    /// <summary>A data palette color: marks, badges, series, and the stripe on a widget frame's top edge, between the
    /// page and the
    /// widget's panel.</summary>
    Mark,
}

/// <summary>One color or shadow custom property with its dark and light value.</summary>
/// <param name="Name">Property name without the leading dashes, for example <c>bg</c>.</param>
/// <param name="Dark">CSS value in the dark theme (hex color, rgba, or shadow).</param>
/// <param name="Light">CSS value in the light theme.</param>
/// <param name="Role">What the token colors; decides the contrast pairs.</param>
internal readonly record struct ThemeToken(string Name, string Dark, string Light, TokenRole Role);

/// <summary>One theme-independent custom property (length, duration, number, or font stack).</summary>
/// <param name="Name">Property name without the leading dashes, for example <c>space-8</c>.</param>
/// <param name="Value">CSS value; lengths in rem scale with the UI scale, px values do not.</param>
internal readonly record struct StyleValue(string Name, string Value);

/// <summary>A text token drawn on a background token, with the floor its contrast must reach.</summary>
/// <param name="Foreground">The text, line, or focus-ring token.</param>
/// <param name="Background">The background or surface token.</param>
/// <param name="Minimum">The contrast floor: 4.5 for text, 3 for lines and focus rings.</param>
internal readonly record struct ContrastPair(string Foreground, string Background, double Minimum);

/// <summary>The style values of the base: the one home of every color, length, duration, and layer the base sheet
/// uses.</summary>
/// <remarks>
/// Immutable after the type initializer; thread-safe.
/// Sync: NetworkInspector.BaseApp/README.md § Style values (token table);
/// Styles/*.css (every <c>var(--…)</c> name must exist here). Breakpoints are literal in CSS container queries against
/// the window
/// container on <c>body</c>, in rem (layout px ÷ 16), so the band follows the UI scale (custom properties cannot drive
/// a query);
/// Sync: the band constants below ↔ the <c>@container ni-window (min-width: …rem)</c> of Styles/*.css ↔ <c>BANDS</c> in
/// wwwroot/shell.js (which also holds the notebook band, 1280).
/// </remarks>
internal static class StyleValues
{
    #region Breakpoints and UI scale

    /// <summary>Tablet band start in layout px (window px ÷ UI scale). Sync: Styles/*.css
    /// <c>@container ni-window (min-width: 46.5rem)</c> and the tablet entry of <c>BANDS</c> in
    /// wwwroot/shell.js.</summary>
    internal const int TabletMinWidth = 744;

    /// <summary>
    /// Desktop band start in layout px. Sync: <c>@container ni-window (min-width: 120rem)</c> of the sample's
    /// ten-lists page
    /// and the desktop entry of <c>BANDS</c> in wwwroot/shell.js.</summary>
    internal const int DesktopMinWidth = 1920;

    /// <summary>
    /// Ultrawide band start in layout px. Sync: the ultrawide entry of <c>BANDS</c> in wwwroot/shell.js.
    /// </summary>
    internal const int UltrawideMinWidth = 2560;

    /// <summary>Monospace stack: the bundled face first, then platform monospace faces (no network font).</summary>
    internal const string FontStack = "\"JetBrains Mono\", ui-monospace, \"Cascadia Mono\", Menlo, monospace";

    #endregion

    #region Color tokens

    /// <summary>Color and shadow tokens of both themes, in declaration order.</summary>
    internal static ImmutableArray<ThemeToken> Colors { get; } =
    [
        new("bg", "#1f1f1f", "#f8f8f8", TokenRole.Background),
        new("panel", "#181818", "#ffffff", TokenRole.Surface),
        new("panel2", "#252525", "#f3f3f3", TokenRole.Surface),
        new("panel3", "#2d2d2d", "#e8e8e8", TokenRole.Surface),
        new("hover", "#333333", "#e4e4e4", TokenRole.Surface),
        new("active", "#141414", "#dbdbdb", TokenRole.Surface),
        new("line", "#3a3a3a", "#d4d4d4", TokenRole.Line),
        new("text", "#cccccc", "#1f1f1f", TokenRole.Text),
        new("muted", "#9d9d9d", "#5f5f5f", TokenRole.Text),
        new("strong", "#ffffff", "#000000", TokenRole.Text),
        new("accent", "#0078d4", "#005fb8", TokenRole.Accent),
        new("accent-hover", "#006cbe", "#0053a1", TokenRole.Fill),
        new("accent-active", "#005a9e", "#004485", TokenRole.Fill),
        new("accent-text", "#75b0e6", "#005fb8", TokenRole.Text),
        new("focus-ring", "#75b0e6", "#005fb8", TokenRole.FocusRing),
        new("sel-bg", "#04395e", "#0060c0", TokenRole.Surface),
        new("sel-fg", "#ffffff", "#ffffff", TokenRole.Text),
        new("ok-bg", "#16331f", "#e6f4ea", TokenRole.State),
        new("ok-line", "#4f9461", "#1d6b34", TokenRole.Line),
        new("bad-bg", "#3b1719", "#fde7e9", TokenRole.State),
        new("bad-line", "#cc5e5e", "#b32431", TokenRole.Line),
        new("bad-text", "#e57f7f", "#a1192b", TokenRole.Text),
        new("busy", "#d7ba7d", "#7d6300", TokenRole.Text),
        new("idle", "#89d185", "#156a2e", TokenRole.Text),
        new("danger", "#c72e3b", "#c72e3b", TokenRole.Fill),
        new("danger-hover", "#b02531", "#b02531", TokenRole.Fill),
        new("danger-active", "#961d28", "#961d28", TokenRole.Fill),
        new("on-fill", "#ffffff", "#ffffff", TokenRole.Text),
        new("tip-bg", "#252525", "#ffffff", TokenRole.Overlay),
        new("tip-line", "#454545", "#c8c8c8", TokenRole.Line),
        new("scrim", "rgba(0, 0, 0, 0.5)", "rgba(0, 0, 0, 0.5)", TokenRole.Overlay),
        new("shadow", "0 0.5rem 1.5rem rgba(0, 0, 0, 0.45)", "0 0.5rem 1.5rem rgba(0, 0, 0, 0.15)", TokenRole.Overlay),

        // The data palette in its order (blue, green, yellow, orange, red, purple, teal, gray, pink, olive): color n is
        // data-n, for
        // marks, badges, series, and the top edge of a widget frame with the class ni-widget-c{n}. The dark values are
        // muted (see
        // MutedChecked). Sync: DataPalette.Count (the number of colors), PaletteColors.All (the names, in this order),
        // Styles/dashboard.css (the frame and swatch classes).
        new("data-1", "#7cb7e8", "#1f63a6", TokenRole.Mark),
        new("data-2", "#7fc48a", "#206930", TokenRole.Mark),
        new("data-3", "#d6c06a", "#7a6400", TokenRole.Mark),
        new("data-4", "#e0a06a", "#914900", TokenRole.Mark),
        new("data-5", "#e48a8a", "#b03a3a", TokenRole.Mark),
        new("data-6", "#b89ae6", "#7a4cc0", TokenRole.Mark),
        new("data-7", "#6cc4c0", "#00676a", TokenRole.Mark),
        new("data-8", "#a8a8a8", "#636363", TokenRole.Mark),
        new("data-9", "#e08ab8", "#a8357a", TokenRole.Mark),
        new("data-10", "#b4c86e", "#4f600f", TokenRole.Mark),
    ];

    /// <summary>The dark tokens that must be muted against the dark panel (<see cref="PaletteColors.CheckMuted"/>):
    /// every state
    /// color, the accent text, and every data palette color. Their light values must reach 4.5:1 on the light
    /// panel.</summary>
    /// <remarks>The neutral grays (text, muted, line, …) and the fills behind on-fill text are not on the list: they
    /// have no spread
    /// to glare with, or carry their own text. The unit tests of the palette fail when a chromatic text, line, or
    /// palette token is
    /// left out. Sync: NetworkInspector.BaseApp/README.md § Style values (the checked colors).</remarks>
    internal static ImmutableArray<string> MutedChecked { get; } =
    [
        "accent-text", "ok-line", "bad-line", "bad-text", "busy", "idle",
        "data-1", "data-2", "data-3", "data-4", "data-5", "data-6", "data-7", "data-8", "data-9", "data-10",
    ];

    /// <summary>Every text, line, and focus-ring token with each background it is drawn on, and the floor of that pair:
    /// 4.5 for
    /// text, 3 for lines and focus rings (the contrast floors of both themes; the contrast test walks this
    /// list).</summary>
    internal static ImmutableArray<ContrastPair> ContrastPairs { get; } = _BuildPairs();

    #endregion

    #region Lengths, durations, layers

    /// <summary>Theme-independent values written once into the <c>:root</c> block.</summary>
    internal static ImmutableArray<StyleValue> Values { get; } =
    [
        new("font-stack", FontStack),
        new("line-height", "1.4"),
        new("weight-text", "400"),
        new("weight-strong", "700"),

        // Type scale (rem at 1rem = 16 px; the mockup's px / 16).
        // 10 px: count badges only (the text floor of the compact scale: no other text below 11 px).
        new("font-micro", "0.625rem"), new("font-small", "0.6875rem"), new("font-dense", "0.71875rem"),
        new("font-base", "0.78125rem"), new("font-card-title", "0.8125rem"), new("font-page-title", "0.84375rem"),
        new("font-popup-title", "0.875rem"), new("font-dialog-title", "1.0625rem"), new("font-display", "1.625rem"),

        // Spacing and radii.
        new("space-2", "0.125rem"), new("space-4", "0.25rem"), new("space-6", "0.375rem"), new("space-8", "0.5rem"),
        new("space-12", "0.75rem"), new("space-16", "1rem"), new("space-20", "1.25rem"),
        new("radius-3", "0.1875rem"), new("radius-5", "0.3125rem"), new("radius-6", "0.375rem"), new("radius-10", "0.625rem"),

        // Control and region sizes (scale with the UI scale).
        new("control", "1.75rem"), new("menu-entry", "1.75rem"), new("toolbar", "2.5rem"), new("statusbar", "1.5rem"),

        // The state dot of a status bar item and a widget status line: half the line's text, so it follows the UI
        // scale.
        new("status-dot", "0.5em"),

        // The cap of the page top row (44 px at 100 %: the chrome stays small); `toolbar` is its least height.
        new("top-row-max", "2.75rem"),
        new("panel-collapsed", "3rem"), new("panel-expanded", "11.875rem"), new("drawer", "16.25rem"),
        new("popup-card", "47.5rem"), new("form-width", "40rem"), new("reading-width", "75ch"), new("tip-width", "18.75rem"),
        new("context-menu", "18.75rem"), new("icon", "1rem"), new("icon-large", "1.25rem"),
        new("card-basis", "20rem"),

        // The least width of an agent client's name on the Welcome agent card before it is cut (twelve characters).
        new("agent-name-min", "12ch"),

        // The widest display name beside an instance badge before it is cut with an ellipsis (the tooltip holds it
        // whole): a
        // name of up to 64 characters never widens a Settings tab or a list cell.
        new("instance-name-max", "12rem"),

        // The virtual list: one-line row and an entry with a second line, fine and coarse pointer (the token sheet's
        // StyleSheetWriter.CoarsePointerBlock switches them).
        // Sync: ListController.DefaultRowPx (list-row in px at 100 %).
        new("list-row", "1.5rem"), new("list-row-coarse", "2.25rem"), new("list-entry", "2.5rem"), new("list-entry-coarse", "3rem"),
        // Smallest list height, scroll bar track (fine and coarse pointer), thumb floor, go-to input width.
        new("list-min", "8rem"), new("list-track", "0.75rem"), new("list-track-coarse", "1.25rem"),
        new("list-thumb", "1.5rem"), new("list-goto", "12rem"),
        // An entry's progress bar: its width when the line has room and the least width it shrinks to before its
        // percent text is
        // cut (the text keeps its whole width). Sync: Styles/lists.css (.ni-entry-progress progress).
        new("progress-bar", "5rem"), new("progress-bar-min", "2rem"),
        // The base pages' entry alignment in the card (the mockup's item cards): the width of a Jobs state word and of
        // a Messages
        // type, so the main texts start in line.
        // Sync: Styles/lists.css (.ni-entry-state of jobs-page and messages-page).
        new("entry-state-jobs", "5.5rem"), new("entry-state-messages", "4.5rem"),
        // The narrowing's text field: the width it starts from in the wrapping row and the widest it grows to, so a
        // wide window
        // keeps room for the facets beside it. Sync: Styles/lists.css (.ni-narrow-text).
        new("narrow-text-basis", "12rem"), new("narrow-text-max", "24rem"),

        // The least height of an open details panel at every width: its header (a control at the touch floor of the
        // pointer), one line
        // of the details (a list row), and the panel's paddings (2 × space-4 around the header, space-8 below the
        // body). Sync:
        // Styles/listpages.css (.ni-details-head and .ni-details-body paddings; the grid row of .ni-details-panel),
        // DetailsPanel.
        new("details-min", "calc(max(var(--control), var(--target)) + var(--list-row) + var(--space-16))"),

        // The dashboard: the widget header (fine and coarse pointer) and the least width of a widget title (four
        // characters). The
        // header's fold width (24rem) is literal in its container query, as breakpoints are (Styles/dashboard.css §
        // Header).
        new("widget-head", "2.125rem"), new("widget-head-coarse", "2.5rem"), new("widget-title-min", "4ch"),

        // The viewport box: the shell is exactly one dynamic viewport high, and overlays never pass its width.
        new("viewport-height", "100dvh"), new("viewport-width", "100vw"),

        // Non-scaling widths: borders and focus ring stay one and two CSS px at every UI scale. `divider` is the layout
        // width of
        // the gap between two dashboard columns; its hit area is the touch floor below.
        new("border", "1px"), new("focus-width", "2px"), new("stripe", "3px"), new("divider", "8px"), new("drop-marker", "4px"),

        // Touch floors: a control never drops below them, whatever the UI scale (40 px: the owner's compact scale).
        new("target-fine", "24px"), new("target-coarse", "40px"),

        // Durations.
        new("tip-delay", "350ms"), new("long-press", "500ms"), new("toast-time", "2600ms"), new("pulse-time", "1.2s"),

        // Layers (z-index numbers), bottom to top; the one home of the layer order, which the system never breaks: page
        // and widget
        // content; a widget's panel over its content (the block panel); widget popups; popovers and menus of the
        // toolbar and the
        // status bar; page popups (over the page area only); the drawer and the phone app-menu button (the phone form
        // of the page
        // rail and the app menu, which a page popup never covers); the application-wide gates (the loading screen, the
        // close
        // question, then the license popup); the context menu; tooltips, toasts, and the reconnect notice
        // (`layer-notice`). A
        // popover opened inside a popup draws inside that popup's layer. Each gate lies above every page popup and the
        // drawer, so
        // nothing of a page hides a gate. Sync: the UI tests (Shell/LayerOrderTests), README § Popups.
        new("layer-content", "0"), new("layer-widget-panel", "10"), new("layer-widget-popup", "20"),
        new("layer-toolbar-popover", "66"), new("layer-status-popover", "75"), new("layer-popup", "80"),
        new("layer-drawer", "84"), new("layer-loading", "86"), new("layer-gate", "88"), new("layer-license", "90"),
        new("layer-context-menu", "150"), new("layer-tooltip", "200"), new("layer-toast", "210"), new("layer-notice", "220"),
    ];

    #endregion

    /// <summary>Builds <see cref="ContrastPairs"/> from the token roles: every Text token on the backgrounds it is
    /// drawn on (4.5),
    /// the state lines and the focus ring on every Background and Surface token except the selection (3), each data
    /// palette color on
    /// the page and the panel it separates (3); decorative lines (line, tip-line) have no floor.</summary>
    /// <returns>The pairs in token order.</returns>
    private static ImmutableArray<ContrastPair> _BuildPairs()
    {
        ImmutableArray<ContrastPair>.Builder pairs = ImmutableArray.CreateBuilder<ContrastPair>();
        foreach (ThemeToken foreground in Colors)
        {
            // A data palette color is, among others, the frame's top edge: it lies between the page (bg) and the
            // widget's panel, so it
            // must stand out from both, as a non-text mark does (3).
            if (foreground.Role == TokenRole.Mark)
            {
                pairs.Add(new ContrastPair(foreground.Name, "bg", 3));
                pairs.Add(new ContrastPair(foreground.Name, "panel", 3));
                continue;
            }

            // Decorative separators (line, tip-line) mark no control and need no contrast floor; the state lines and
            // the focus
            // ring do. None is drawn on the selection: a selected, focused row shows its focus in --sel-fg (the list's
            // rule).
            if (foreground.Role is TokenRole.Line or TokenRole.FocusRing)
            {
                if (foreground.Name is "line" or "tip-line")
                {
                    continue;
                }

                foreach (ThemeToken background in Colors)
                {
                    if (background.Role is TokenRole.Background or TokenRole.Surface && background.Name != "sel-bg")
                    {
                        pairs.Add(new ContrastPair(foreground.Name, background.Name, 3));
                    }
                }

                continue;
            }

            if (foreground.Role != TokenRole.Text)
            {
                continue;
            }

            foreach (string background in _BackgroundsOf(foreground.Name))
            {
                pairs.Add(new ContrastPair(foreground.Name, background, 4.5));
            }
        }

        return pairs.ToImmutable();
    }

    /// <summary>The backgrounds a text token is drawn on.</summary>
    /// <param name="foreground">The text token.</param>
    /// <returns>The background token names.</returns>
    private static List<string> _BackgroundsOf(string foreground)
    {
        switch (foreground)
        {
            // Selected rows: the selection colors are drawn only together.
            case "sel-fg":
                return ["sel-bg"];

            // Error text: on the page, the panels, and its own state background.
            case "bad-text":
                return ["bg", "panel", "panel2", "bad-bg"];

            // Job states: in lists and on the status bar.
            case "busy" or "idle":
                return ["bg", "panel", "panel2"];

            // Text on a strong fill: the accent and the danger buttons (rest, hover, and active states).
            case "on-fill":
                return ["accent", "accent-hover", "accent-active", "danger", "danger-hover", "danger-active"];

            // Every other text: on every background and surface except the selection.
            default:
                List<string> backgrounds = [];
                foreach (ThemeToken token in Colors)
                {
                    if (token.Role is TokenRole.Background or TokenRole.Surface && token.Name != "sel-bg")
                    {
                        backgrounds.Add(token.Name);
                    }
                }

                return backgrounds;
        }
    }
}
