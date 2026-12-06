// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Shell;

/// <summary>The sample's own icon: a flask, the mark of the counters. The sample adds it with
/// <c>ShellBuilder.AddIcon</c> and names it
/// on its Counter page, the menu entry New counter, the submenu Counters, and the Gallery tool Count to 10.</summary>
/// <remarks>Immutable. The drawing is the sample's own (a Lucide-style flask), stroked in currentColor through the
/// shell's icon element,
/// so it follows the theme like a bundled icon.
/// Sync: the UI test ApplicationIconsTests (the name, the places, and the path data
/// <c>M7 15h10</c>).</remarks>
internal static class SampleIcons
{
    /// <summary>The name of the flask; the <c>sample.</c> prefix keeps it apart from the bundled names.</summary>
    internal const string FlaskName = "sample.flask";

    /// <summary>The SVG of the flask: three strokes in a 24 × 24 box, no colour of its own.</summary>
    internal const string Flask = "<svg viewBox=\"0 0 24 24\"><path d=\"M9 3h6\"/>"
        + "<path d=\"M10 3v6L4.5 19a1.5 1.5 0 0 0 1.3 2h12.4a1.5 1.5 0 0 0 1.3-2L14 9V3\"/><path d=\"M7 15h10\"/></svg>";
}
