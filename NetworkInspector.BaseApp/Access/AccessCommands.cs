// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>Parameters of <c>access.token.show</c>.</summary>
/// <param name="Reveal">True shows the token itself (window and command line only); false shows a fixed mask.</param>
public sealed record TokenShowParameters(bool Reveal = false);

/// <summary>Parameters of <c>access.token.rotate</c>: none.</summary>
public sealed record TokenRotateParameters();

/// <summary>The token answer: the token (or the mask) and whether the setting requires it.</summary>
/// <param name="Token">The token, or the mask.</param>
/// <param name="Masked">Whether <paramref name="Token"/> is the mask.</param>
/// <param name="Required">Whether the setting requires a token.</param>
public sealed record TokenAnswer(string Token, bool Masked, bool Required);

/// <summary>
/// The commands of the access token: show (masked unless asked in the window or on the command line) and rotate. REST
/// and MCP are
/// refused: an agent never reads or replaces the token that guards it.
/// </summary>
internal static class AccessCommands
{
    /// <summary>The mask shown in place of the token.</summary>
    internal const string Mask = "••••••••••••";

    /// <summary>The refusal while the check is off.</summary>
    private const string _Off = "The access check is off: this process has no access token. Switch on 'Require access token' first.";

    /// <summary>Where the denied origins may do it.</summary>
    private const string _Hint = "the application window or on the command line";

    /// <summary><c>access.token.show</c>.</summary>
    internal static CommandDefinition<TokenShowParameters, TokenAnswer> Show { get; } = new("access.token.show",
        "Shows the access token of this run, masked unless reveal is asked in the window or on the command line.", CommandKind.Read,
        deniedOrigins: CommandOrigins.Rest | CommandOrigins.Mcp, deniedHint: _Hint,
        examples: [new CommandExample("Masked", "{\"reveal\":false}")]);

    /// <summary><c>access.token.rotate</c>.</summary>
    internal static CommandDefinition<TokenRotateParameters, TokenAnswer> Rotate { get; } = new("access.token.rotate",
        "Replaces the access token; the new one is printed on standard output and shown on the Settings page, never in the answer.",
        CommandKind.Change, deniedOrigins: CommandOrigins.Rest | CommandOrigins.Mcp, deniedHint: _Hint,
        examples: [new CommandExample("Rotate", "{}")]);

    /// <summary>Registers both commands.</summary>
    /// <param name="commands">The registry.</param>
    /// <param name="web">The web registrations the handlers read.</param>
    public static void Register(CommandRegistry commands, WebRegistrations web)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(web);
        commands.Add(Show, (parameters, context) => ValueTask.FromResult(_Show(web, parameters, context)), WebMessages
            .Owner);
        commands.Add(Rotate, (_, _) => ValueTask.FromResult(_Rotate(web)), WebMessages.Owner);
    }

    /// <summary>Shows the token or the mask.</summary>
    /// <param name="web">The registrations.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>The answer.</returns>
    private static CommandResult<TokenAnswer> _Show(WebRegistrations web, TokenShowParameters parameters,
        CommandContext context)
    {
        if (web.Token is not { IsOn: true } token || !token.TryRead(out string? value))
        {
            return CommandResult.Fail<TokenAnswer>(new CommandError(CommandErrorCode.InvalidState, _Off));
        }

        if (parameters.Reveal && context.Origin is not (CommandOrigin.Ui or CommandOrigin.Cli))
        {
            return CommandResult.Fail<TokenAnswer>(new CommandError(CommandErrorCode.NotAllowed,
                "The token is shown in the application window or on the command line only.", "reveal"));
        }

        return CommandResult.Ok(new TokenAnswer(parameters.Reveal ? value : Mask, !parameters.Reveal, true));
    }

    /// <summary>Rotates the token.</summary>
    /// <param name="web">The registrations.</param>
    /// <returns>The masked answer.</returns>
    private static CommandResult<TokenAnswer> _Rotate(WebRegistrations web) => web.Token is { } token && token
        .TryRotate()
        ? CommandResult.Ok(new TokenAnswer(Mask, true, true))
        : CommandResult.Fail<TokenAnswer>(new CommandError(CommandErrorCode.InvalidState, _Off));
}
