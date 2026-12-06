// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>One icon as inline SVG, hidden from assistive technology (its control carries the name): a bundled icon of
/// <see cref="Icons"/> or an application icon (<see cref="ShellBuilder.AddIcon"/>), looked up in the run's
/// <see cref="IconCatalog"/>.
/// A name the catalog does not know draws the neutral icon (<see cref="Icons.File"/>).</summary>
/// <remarks>The catalog is the web host's singleton; a renderer without one (a component rendered on its own, as in a
/// component test)
/// draws from <see cref="IconCatalog.Bundled"/>. Cost: one lookup per render, no allocation.</remarks>
public partial class IconView
{
    /// <summary>The drawing of <see cref="Name"/>.</summary>
    private IconDrawing _Drawing = IconCatalog.Bundled.Get(Icons.File);

    /// <summary>The services of the renderer, which hold the run's icon catalog.</summary>
    [Inject]
    private IServiceProvider _Services { get; set; } = null!;

    /// <summary>The icon name: a name of the bundled set of <see cref="Icons"/> (any Lucide name) or an application
    /// icon.</summary>
    [Parameter, EditorRequired]
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether the icon uses the large size.</summary>
    [Parameter]
    public bool Large { get; set; }

    /// <summary>Looks the drawing up; an unknown name draws the neutral icon.</summary>
    protected override void OnParametersSet()
    {
        IconCatalog catalog = _Services.GetService<IconCatalog>() ?? IconCatalog.Bundled;
        _Drawing = catalog.Get(Name ?? string.Empty);
    }
}
