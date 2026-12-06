// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Popups;

/// <summary>The boundary around one popup view: a throwing view shows the fault sentence inside the popup, which keeps
/// its
/// close button, and becomes one Error on the Messages page; the window's circuit stays alive.</summary>
/// <remarks>Not meant for direct use: the popup frame renders it. Security: a popup's content can come from an agent
/// (<c>ui.popup.open</c>) or from a plugin. Threat: one bad popup ends the circuit of every window, again on each
/// reconnect, while
/// the popup stays in the shared UI state. Mitigation: this boundary contains every exception of the view. Rejected:
/// relying on
/// each view to catch its own faults. Residual risk: a view that blocks the renderer is not abandoned (in-process
/// limit).</remarks>
/// <seealso cref="PageErrorBoundary"/>
public class PopupErrorBoundary : ErrorBoundary
{
    /// <summary>The popup type id, named in the Error.</summary>
    [Parameter]
    public string? TypeId { get; set; }

    /// <summary>Who the popup type belongs to, the source of the Error.</summary>
    [Parameter]
    public string? Owner { get; set; }

    /// <summary>The composition.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Emits one Error from the popup's owner naming the type and the failure, with the exception.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns>A completed task.</returns>
    protected override Task OnErrorAsync(Exception exception)
    {
        _Composition.Messages.Emit(MessageType.Error, Owner ?? WebMessages.Source,
            Invariant($"Popup {TypeId} failed to show: {ContributionBoundary.SafeMessage(exception)}"), exception);
        return Task.CompletedTask;
    }
}
