// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>A row of controls with role toolbar; every control stays in the Tab order (no arrow-key roving).</summary>
public partial class Toolbar
{
    /// <summary>The accessible name (aria-label).</summary>
    [Parameter, EditorRequired]
    public string AccessibleName { get; set; } = string.Empty;

    /// <summary>The controls.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Checks the name.</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    protected override void OnParametersSet() => ArgumentException.ThrowIfNullOrWhiteSpace(AccessibleName);
}
