// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>Base of every popup view: the parameters and the two ways to close.</summary>
/// <typeparam name="TParameters">The parameters record of the popup type.</typeparam>
/// <typeparam name="TResult">The answer values record.</typeparam>
/// <remarks>The popup frame sets <see cref="Parameters"/> and cascades the frame context; both closes are commands with
/// origin Ui
/// (<c>ui.popup.answer</c>, <c>ui.popup.cancel</c>), so every window and agent sees the same stack.</remarks>
public abstract class PopupView<TParameters, TResult> : ComponentBase, IPopupCancel
    where TParameters : class
    where TResult : class
{
    /// <summary>The popup's parameters (set by the frame).</summary>
    [Parameter, EditorRequired]
    public TParameters Parameters { get; set; } = null!;

    /// <summary>The frame of this popup.</summary>
    [CascadingParameter]
    private PopupFrameContext? _Frame { get; set; }

    /// <summary>Runs <c>ui.popup.answer</c> (origin Ui) with <paramref name="button"/> and
    /// <paramref name="value"/>.</summary>
    /// <param name="button">One of the type's buttons.</param>
    /// <param name="value">The values.</param>
    /// <returns>The refusal sentence, shown by the view; null when accepted.</returns>
    protected Task<string?> AnswerAsync(string button, TResult value)
    {
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(value);
        return _Frame is { } frame
            ? frame.AnswerAsync(button, JsonSerializer.Serialize(value, BaseJson.Options))
            : Task.FromResult<string?>("The popup is not open.");
    }

    /// <summary>Runs <c>ui.popup.cancel</c>.</summary>
    /// <returns>A task.</returns>
    protected Task CancelAsync() => _Frame is { } frame
        ? frame.CancelAsync()
        : Task.CompletedTask;

    /// <summary>Opens another popup on top of this one and waits for its answer (for example a confirmation).</summary>
    /// <typeparam name="TOtherParameters">Its parameters record.</typeparam>
    /// <typeparam name="TOtherResult">Its answer record.</typeparam>
    /// <param name="type">The popup type.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>The outcome; not answered on cancel or when the open was refused.</returns>
    protected Task<PopupOutcome<TOtherResult>> OpenAsync<TOtherParameters, TOtherResult>(PopupType<TOtherParameters,
        TOtherResult> type,
        TOtherParameters parameters)
        where TOtherParameters : class
        where TOtherResult : class => _Frame is { } frame
        ? frame.Launcher.OpenAsync(type, parameters, CancellationToken.None)
        : Task.FromResult(new PopupOutcome<TOtherResult>(false, null, null));

    /// <summary>Escape and the frame's close button call this; the default cancels.</summary>
    /// <returns>A task.</returns>
    protected internal virtual Task OnCancelRequestedAsync() => CancelAsync();

    /// <inheritdoc/>
    Task IPopupCancel.CancelRequestedAsync() => OnCancelRequestedAsync();
}

/// <summary>What a popup frame can ask its view: the cancel request of Escape and the close button.</summary>
public interface IPopupCancel
{
    /// <summary>Runs the view's cancel request.</summary>
    /// <returns>A task.</returns>
    Task CancelRequestedAsync();
}

/// <summary>The frame of one open popup, cascaded to its view: answer and cancel by command.</summary>
/// <param name="Id">The popup id.</param>
/// <param name="Commands">Runs commands with origin Ui.</param>
/// <param name="Launcher">Opens popups from a view.</param>
internal sealed record PopupFrameContext(PopupId Id, ShellCommands Commands, PopupLauncher Launcher)
{
    /// <summary>Answers the popup.</summary>
    /// <param name="button">The button.</param>
    /// <param name="valuesJson">The values.</param>
    /// <returns>The refusal sentence, or null.</returns>
    internal async Task<string?> AnswerAsync(string button, string valuesJson)
    {
        JsonObject parameters = new() { ["id"] = Id.Value, ["button"] = button, ["values"] = JsonNode.Parse(valuesJson) };
        JsonCommandAnswer answer = await Commands.RunAsync("ui.popup.answer", parameters.ToJsonString(), toastOnRefusal: false)
            .ConfigureAwait(true);
        if (answer.Ok)
        {
            return null;
        }

        return answer.Error is { } error
            ? error.Message
            : "The answer was refused.";
    }

    /// <summary>Cancels the popup.</summary>
    /// <returns>A task.</returns>
    internal async Task CancelAsync() =>
        _ = await Commands.RunAsync("ui.popup.cancel", Invariant($"{{\"id\":{Id.Value}}}"), toastOnRefusal: false).ConfigureAwait(true);
}
