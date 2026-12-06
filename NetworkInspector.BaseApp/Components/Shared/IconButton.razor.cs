// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>An icon-only button: the label is its accessible name and its tooltip; disabled keeps it focusable with its
/// reason.</summary>
/// <remarks>Disabled uses <c>aria-disabled</c>, not <c>disabled</c>, so keyboard users still reach the control and its
/// reason.</remarks>
public partial class IconButton
{
    /// <summary>The icon name: a constant of <see cref="Icons"/> or an application icon; an unknown name draws the
    /// neutral icon.</summary>
    [Parameter, EditorRequired]
    public string Icon { get; set; } = string.Empty;

    /// <summary>The accessible name and the tooltip.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>Runs on a click while enabled.</summary>
    [Parameter]
    public EventCallback OnClick { get; set; }

    /// <summary>Whether the button does nothing now.</summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>Why it is disabled; the tooltip while disabled; required when <see cref="Disabled"/>.</summary>
    [Parameter]
    public string? DisabledReason { get; set; }

    /// <summary>The pressed state of a toggle, or null for a plain button.</summary>
    [Parameter]
    public bool? Pressed { get; set; }

    /// <summary>Whether the action removes or destroys something.</summary>
    [Parameter]
    public bool Destructive { get; set; }

    /// <summary>More attributes for the button element.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? Extra { get; set; }

    /// <summary>The aria-pressed value.</summary>
    private string? _PressedText => Pressed switch
    {
        true => "true",
        false => "false",
        _ => null,
    };

    /// <summary>The tooltip: the reason while disabled, else the label.</summary>
    private string _Tip => Disabled && DisabledReason is { } reason
        ? reason
        : Label;

    /// <summary>Checks the parameters.</summary>
    /// <exception cref="ArgumentException">Disabled without a reason.</exception>
    protected override void OnParametersSet()
    {
        if (Disabled && string.IsNullOrWhiteSpace(DisabledReason))
        {
            throw new ArgumentException("A disabled icon button needs its reason (DisabledReason).", nameof(DisabledReason));
        }
    }

    /// <summary>Runs the click while enabled.</summary>
    /// <returns>A task.</returns>
    private Task _OnClickAsync() => Disabled
        ? Task.CompletedTask
        : OnClick.InvokeAsync();
}
