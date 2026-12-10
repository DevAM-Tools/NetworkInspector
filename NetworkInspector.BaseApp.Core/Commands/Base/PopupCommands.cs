// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>ui.popup.open</c>.</summary>
/// <param name="Type">The popup type id.</param>
/// <param name="Parameters">The popup's parameters, or null.</param>
/// <param name="Widget">The widget of a widget popup (a widget of the layout, at most one popup each), or null for a
/// page popup.</param>
/// <param name="Page">The page the popup shows on (a visible page id, at most 64 characters), or null: a window's
/// command uses the
/// open page, an agent the start page.</param>
/// <example>
/// An agent opens a rename popup on Counter:
/// <c>{"type":"sample.rename","parameters":{"name":"A"},"page":"counter"}</c>.
/// </example>
public sealed record PopupOpenParameters(string Type, JsonElement? Parameters = null, long? Widget = null,
    string? Page = null);

/// <summary>The answer of <c>ui.popup.open</c>.</summary>
/// <param name="Id">The popup id.</param>
public sealed record PopupOpened(long Id);

/// <summary>Parameters of <c>ui.popup.answer</c>.</summary>
/// <param name="Id">The popup id.</param>
/// <param name="Button">The button.</param>
/// <param name="Values">The answer values, or null.</param>
public sealed record PopupAnswerParameters(long Id, string Button, JsonElement? Values = null);

/// <summary>Parameters of <c>ui.popup.cancel</c>.</summary>
/// <param name="Id">The popup id.</param>
public sealed record PopupIdParameters(long Id);

/// <summary>The commands of the popup stack shared by every window and agent.</summary>
public static class PopupCommands
{
    /// <summary>Longest type id or button.</summary>
    private const int _MaxText = 256;

    /// <summary>Longest page id: a format fact of page ids (<c>PageRegistry</c> refuses longer ones), checked before
    /// the registry
    /// lookup so an over-long text never reaches the refusal sentence.</summary>
    private const int _MaxPage = 64;

    /// <summary><c>ui.popup.open</c>: opens a popup with typed parameters on top of its page's stack.</summary>
    public static CommandDefinition<PopupOpenParameters, PopupOpened> Open { get; } = new("ui.popup.open",
        "Opens a popup of a registered type with its typed parameters on a page (default: the open page from a window, the start "
        + "page for an agent); every window that shows the page shows it. With widget, it is that widget's one widget popup and "
        + "covers only the widget.", CommandKind.Change,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Type, _MaxText, "type")
            ?? BaseCommandSet.CheckLength(parameters.Page, _MaxPage, "page")
            ?? (parameters.Widget is { } widget
                ? DashboardCommands.CheckWidget(widget)
                : null));

    /// <summary><c>ui.popup.answer</c>: answers an open popup with one of its buttons and typed values.</summary>
    public static CommandDefinition<PopupAnswerParameters, Done> Answer { get; } = new("ui.popup.answer",
        "Answers an open popup with one of its buttons and its typed values.", CommandKind.Change,
        validate: static parameters => BaseCommandSet.CheckId(parameters.Id) ?? BaseCommandSet.CheckLength(parameters
            .Button, _MaxText, "button"));

    /// <summary><c>ui.popup.cancel</c>: closes an open popup without an answer.</summary>
    public static CommandDefinition<PopupIdParameters, Done> Cancel { get; } = new("ui.popup.cancel",
        "Closes an open popup without an answer.", CommandKind.Change, validate: static parameters => BaseCommandSet.CheckId(parameters.Id));
}

/// <summary>The handlers of <see cref="PopupCommands"/>. Thread-safe: the popup service is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class PopupCommandHandlers(BaseServices services)
{
    /// <summary>Opens a popup on the named page, or on the default page of the caller's origin; with a widget, as that
    /// widget's widget
    /// popup.</summary>
    /// <param name="parameters">Type, parameters, widget, page.</param>
    /// <param name="context">The call (its origin decides the default page).</param>
    /// <returns>The id, or the refusal: a widget that is not in the layout answers <c>NotFound</c> naming
    /// <c>widget</c>.</returns>
    /// <remarks>Invariant: a widget popup's widget is in the layout when it opens. The check and the push are not one
    /// step, but both
    /// this command and every remover of a widget (<c>widget.close</c>, <c>dashboard.reset</c>) are untargeted changing
    /// commands on
    /// queue <c>app</c>, which runs them one at a time, so no close slips between them.</remarks>
    internal ValueTask<CommandResult<PopupOpened>> OpenAsync(PopupOpenParameters parameters, CommandContext context)
    {
        if (parameters.Widget is { } widget && !_InLayout(widget))
        {
            return ValueTask.FromResult(CommandResult.Fail<PopupOpened>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"Widget {widget} does not exist."), "widget")));
        }

        return services.Ui.Popups.OpenJsonAsync(parameters.Type, Utf8Of(parameters.Parameters), parameters.Widget,
            parameters.Page, context.Origin);
    }

    /// <summary>Whether a widget is in the dashboard layout (shown or hidden for a missing plugin).</summary>
    /// <param name="widget">The widget id.</param>
    /// <returns><see langword="true"/> when the layout holds it.</returns>
    /// <remarks>Cost: one pass over the layout (at most <c>ui.widgets</c> columns), without allocation.</remarks>
    private bool _InLayout(long widget)
    {
        IReadOnlyList<DashboardColumn> columns = services.Ui.Dashboard.Part.Value.Columns;
        for (int index = 0; index < columns.Count; index++)
        {
            if (columns[index].Widget.Value == widget)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Answers a popup.</summary>
    /// <param name="parameters">Id, button, values.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or the refusal.</returns>
    internal async ValueTask<CommandResult<Done>> AnswerAsync(PopupAnswerParameters parameters, CommandContext context)
    {
        CommandError? refused = await services.Ui.Popups.AnswerAsync(new PopupId(parameters.Id), parameters.Button,
            Utf8Of(parameters.Values),
            context.Origin, context.Cancellation).ConfigureAwait(false);
        return refused is { } error
            ? CommandResult.Fail<Done>(error)
            : CommandResult.Ok<Done>(new());
    }

    /// <summary>Cancels a popup.</summary>
    /// <param name="parameters">The id.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or <c>NotFound</c>.</returns>
    internal ValueTask<CommandResult<Done>> CancelAsync(PopupIdParameters parameters, CommandContext context) =>
        ValueTask.FromResult(services.Ui.Popups.TryCancel(new PopupId(parameters.Id), out CommandError? error)
            ? CommandResult.Ok<Done>(new())
            : CommandResult.Fail<Done>(error.Value));

    /// <summary>The UTF-8 of an optional JSON element; empty for none.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Utf8Of(JsonElement? element) => element is { ValueKind: not JsonValueKind
        .Null and not JsonValueKind.Undefined } value
        ? JsonSerializer.SerializeToUtf8Bytes(value)
        : [];
}
