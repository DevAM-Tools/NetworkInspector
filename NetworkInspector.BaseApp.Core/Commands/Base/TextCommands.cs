// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>The answer of <c>texts.languages</c>.</summary>
/// <param name="Languages">The registered languages.</param>
public sealed record TextLanguagesResult(IReadOnlyList<TextLanguage> Languages);

/// <summary>Parameters of <c>texts.coverage</c>.</summary>
/// <param name="Language">A registered language code (<c>de</c>).</param>
public sealed record TextCoverageParameters(string Language);

/// <summary>The answer of <c>texts.coverage</c>.</summary>
/// <param name="Language">The language code.</param>
/// <param name="Untranslated">The members that show the English text in that language.</param>
public sealed record TextCoverageResult(string Language, IReadOnlyList<UntranslatedText> Untranslated);

/// <summary>The commands of the typed texts.</summary>
public static class TextCommands
{
    /// <summary><c>texts.languages</c>: the registered languages.</summary>
    public static CommandDefinition<NoParameters, TextLanguagesResult> Languages { get; } = new("texts.languages",
        "Lists the languages the application's texts are available in.", CommandKind.Read, reachableBeforeAcceptance: true);

    /// <summary><c>texts.coverage</c>: what a language does not translate.</summary>
    public static CommandDefinition<TextCoverageParameters, TextCoverageResult> Coverage { get; } = new("texts.coverage",
        "Lists the texts a language does not translate.", CommandKind.Read,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Language, 35, "language"));
}

/// <summary>The handlers of <see cref="TextCommands"/>. Thread-safe: the text registry is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class TextCommandHandlers(BaseServices services)
{
    /// <summary>Lists the languages.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The languages.</returns>
    internal ValueTask<CommandResult<TextLanguagesResult>> LanguagesAsync(NoParameters parameters,
        CommandContext context) =>
        ValueTask.FromResult(CommandResult.Ok(new TextLanguagesResult(services.Texts.Languages)));

    /// <summary>Lists what a language does not translate.</summary>
    /// <param name="parameters">The language.</param>
    /// <param name="context">The call.</param>
    /// <returns>The untranslated members, or InvalidParameters listing the codes.</returns>
    internal ValueTask<CommandResult<TextCoverageResult>> CoverageAsync(TextCoverageParameters parameters,
        CommandContext context)
    {
        IReadOnlyList<TextLanguage> languages = services.Texts.Languages;
        if (!languages.Any(language => string.Equals(language.Code, parameters.Language, StringComparison.Ordinal)))
        {
            string codes = string.Join(", ", languages.Select(static language => language.Code));
            return ValueTask.FromResult(CommandResult.Fail<TextCoverageResult>(new CommandError(CommandErrorCode
                .InvalidParameters,
                Invariant($"Unknown language '{StrictParameters.Clip(parameters.Language)}'; the languages are: {codes}."), "language")));
        }

        return ValueTask.FromResult(CommandResult.Ok(new TextCoverageResult(parameters.Language, services.Texts
            .Untranslated(parameters.Language))));
    }
}
