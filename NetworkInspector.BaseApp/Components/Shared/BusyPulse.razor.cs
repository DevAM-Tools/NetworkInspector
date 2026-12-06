// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>Three pulsing dots for work without a known total; with reduced motion the dots stand still.</summary>
public partial class BusyPulse
{
    /// <summary>The accessible name. Required.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;
}
