// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>A small dialog next to its trigger; renders nothing until <see cref="PopoverService.IsOpen"/> of its id.
/// While open it
/// traps focus, closes on Escape or a press outside, and returns focus to the trigger (the element with
/// <c>data-popover-trigger</c> of the same id). At most one popover is open per window.</summary>
/// <remarks>The open state lives in the window's <see cref="PopoverService"/>, so opening one closes any
/// other.</remarks>
public partial class Popover : IDisposable
{
    /// <summary>The window's popover state.</summary>
    [Inject]
    private PopoverService _Popovers { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>The rendered element while open.</summary>
    private ElementReference _Element;

    /// <summary>Whether it is open in this render.</summary>
    private bool _Open;

    /// <summary>Whether the focus trap of this opening ran.</summary>
    private bool _Trapped;

    /// <summary>The id the trigger toggles (data-popover); 1 to 128 characters.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The accessible name.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The preferred side of its trigger; default below. The popover flips to the other side when the
    /// preferred one lacks
    /// room in the window.</summary>
    [Parameter]
    public PopoverPlacement Placement { get; set; }

    /// <summary>The content.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>The placement class: the preference the shell script reads when it places the popover.</summary>
    private string _PlacementClass => Placement == PopoverPlacement.Above
        ? "ni-popover-above"
        : "ni-popover-below";

    /// <summary>Follows the window's popover state.</summary>
    protected override void OnInitialized() => _Popovers.Changed += _OnChanged;

    /// <summary>Checks the parameters and reads the open state.</summary>
    /// <exception cref="ArgumentException">The id is empty or longer than 128 characters, or the label is
    /// empty.</exception>
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Id);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Id.Length, 128, nameof(Id));
        ArgumentException.ThrowIfNullOrWhiteSpace(Label);
        _Open = _Popovers.IsOpen(Id);
    }

    /// <summary>Traps focus once per opening; after a close releases the trap of the removed element.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Open && !_Trapped)
        {
            _Trapped = true;
            await _Script.TrapFocusAsync(_Element, null, "popover").ConfigureAwait(true);
        }
        else if (!_Open && _Trapped)
        {
            _Trapped = false;
            await _Script.ReleaseDetachedAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Re-renders when its open state changed.</summary>
    private void _OnChanged()
    {
        if (_Popovers.IsOpen(Id) != _Open)
        {
            _Open = !_Open;
            StateHasChanged();
        }
    }

    /// <summary>Stops following the state.</summary>
    public void Dispose()
    {
        _Popovers.Changed -= _OnChanged;
        GC.SuppressFinalize(this);
    }
}
