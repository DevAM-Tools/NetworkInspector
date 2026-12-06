// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>
/// The declaration of one command: name, description, kind, target kind, the origins it refuses, and how it behaves
/// before the
/// licenses are accepted. Immutable; the constructor refuses a broken declaration (a programming error).
/// </summary>
/// <seealso cref="CommandDefinition{TParameters, TResult}"/>
/// <seealso cref="CommandRegistry"/>
public abstract class CommandDefinition
{
    #region Rules

    /// <summary>Longest command name: a display and catalog rule.</summary>
    private const int _MaxNameLength = 128;

    /// <summary>Longest description: one sentence for a catalog row.</summary>
    private const int _MaxDescriptionLength = 300;

    /// <summary>Longest target kind.</summary>
    internal const int MaxKindLength = 64;

    #endregion

    #region Construction

    /// <summary>Validates and stores the declaration.</summary>
    /// <param name="name">Lowercase dot-separated name of at least two parts (<c>sample.counter.add</c>), at most 128
    /// characters;
    /// each part starts with a lower-case letter and holds letters and digits.</param>
    /// <param name="description">English, one sentence, 1 to 300 characters, no control character.</param>
    /// <param name="kind">What the command does.</param>
    /// <param name="targetKind">The target kind it needs (<c>[a-z][a-z0-9]*</c>, at most 64 characters), or
    /// <see langword="null"/>.</param>
    /// <param name="deniedOrigins">The origins it refuses.</param>
    /// <param name="deniedHint">Where to run it instead; required when <paramref name="deniedOrigins"/> is not
    /// empty.</param>
    /// <param name="reachableBeforeAcceptance">Whether it runs before the licenses are accepted.</param>
    /// <param name="needsRunningApplication">Whether it needs the running application (refused in tool mode).</param>
    /// <param name="supportsDryRun">Whether it offers a dry run; a Read command cannot.</param>
    /// <param name="examples">Worked examples, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">A value breaks its rule; the message names the field.</exception>
    private protected CommandDefinition(string name, string description, CommandKind kind, string? targetKind,
        CommandOrigins deniedOrigins,
        string? deniedHint, bool reachableBeforeAcceptance, bool needsRunningApplication, bool supportsDryRun,
        IReadOnlyList<CommandExample>? examples)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(description);
        if (!IsValidName(name))
        {
            throw new ArgumentException(Invariant($"The command name '{name}' is not 2 or more dot-separated parts of a lower-case letter followed by letters and digits, at most {_MaxNameLength} characters."), nameof(name));
        }

        if (description.Length is 0 or > _MaxDescriptionLength || _HasControl(description))
        {
            throw new ArgumentException(Invariant($"The description of {name} is not 1 to {_MaxDescriptionLength} characters without control characters."), nameof(description));
        }

        if (targetKind is not null && !IsValidKind(targetKind))
        {
            throw new ArgumentException(Invariant($"The target kind '{targetKind}' of {name} is not a lower-case letter followed by lower-case letters and digits, at most {MaxKindLength} characters."), nameof(targetKind));
        }

        if (deniedOrigins != CommandOrigins.None && string.IsNullOrWhiteSpace(deniedHint))
        {
            throw new ArgumentException(Invariant($"{name} refuses origins and needs a hint where to run it instead."), nameof(deniedHint));
        }

        if (kind == CommandKind.Read && supportsDryRun)
        {
            throw new ArgumentException(Invariant($"{name} only reads; a dry run would have nothing to preview."), nameof(supportsDryRun));
        }

        Name = name;
        Description = description;
        Kind = kind;
        TargetKind = targetKind;
        DeniedOrigins = deniedOrigins;
        DeniedHint = deniedHint;
        ReachableBeforeAcceptance = reachableBeforeAcceptance;
        NeedsRunningApplication = needsRunningApplication;
        SupportsDryRun = supportsDryRun;
        Examples = examples is null
            ? []
            : [.. examples];
    }

    #endregion

    #region Declaration

    /// <summary>Lowercase dot-separated name, for example <c>sample.counter.add</c>.</summary>
    public string Name { get; }

    /// <summary>English, one sentence.</summary>
    public string Description { get; }

    /// <summary>What the command does to the state.</summary>
    public CommandKind Kind { get; }

    /// <summary>The target kind the command needs, or <see langword="null"/> for an untargeted command.</summary>
    public string? TargetKind { get; }

    /// <summary>The origins the command refuses.</summary>
    public CommandOrigins DeniedOrigins { get; }

    /// <summary>Where to run the command instead, for example
    /// <c>the application window or the command line</c>.</summary>
    public string? DeniedHint { get; }

    /// <summary>Whether the command runs before the licenses of this start are accepted.</summary>
    public bool ReachableBeforeAcceptance { get; }

    /// <summary>Whether the command needs the running application (refused in tool mode).</summary>
    public bool NeedsRunningApplication { get; }

    /// <summary>Whether the command offers a dry run; a Destructive definition without it is refused at
    /// start.</summary>
    public bool SupportsDryRun { get; }

    /// <summary>Worked examples for the catalog.</summary>
    public IReadOnlyList<CommandExample> Examples { get; }

    /// <summary>The parameters record type.</summary>
    public abstract Type ParametersType { get; }

    /// <summary>The result record type.</summary>
    public abstract Type ResultType { get; }

    /// <summary>The queue of a base command that runs other commands, or <see langword="null"/> for the usual
    /// key.</summary>
    internal string? OwnQueue { get; init; }

    #endregion

    #region Name rules

    /// <summary>Whether <paramref name="name"/> is a valid command name.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    /// <remarks>A character loop instead of a regular expression: no backtracking on client text.</remarks>
    internal static bool IsValidName(string name)
    {
        if (name.Length is 0 or > _MaxNameLength)
        {
            return false;
        }

        int parts = 1;
        bool partStart = true;
        foreach (char c in name)
        {
            if (c == '.')
            {
                if (partStart)
                {
                    return false;
                }

                parts++;
                partStart = true;
                continue;
            }

            bool valid = partStart
                ? char.IsAsciiLetterLower(c)
                : char.IsAsciiLetterOrDigit(c);
            if (!valid)
            {
                return false;
            }

            partStart = false;
        }

        return !partStart && parts >= 2;
    }

    /// <summary>Whether <paramref name="kind"/> is a valid target kind: <c>[a-z][a-z0-9]*</c>, at most 64
    /// characters.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    internal static bool IsValidKind(ReadOnlySpan<char> kind)
    {
        if (kind.Length is 0 or > MaxKindLength || !char.IsAsciiLetterLower(kind[0]))
        {
            return false;
        }

        foreach (char c in kind)
        {
            if (!char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether <paramref name="text"/> holds a control character.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool _HasControl(string text)
    {
        foreach (char c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }

    #endregion
}

/// <summary>The declaration of one typed command.</summary>
/// <typeparam name="TParameters">The parameters record, read strictly from JSON.</typeparam>
/// <typeparam name="TResult">The result record.</typeparam>
public sealed class CommandDefinition<TParameters, TResult> : CommandDefinition
    where TParameters : class
    where TResult : class
{
    /// <summary>Declares a command.</summary>
    /// <param name="name">Lowercase dot-separated name of at least two parts.</param>
    /// <param name="description">English, one sentence.</param>
    /// <param name="kind">What the command does.</param>
    /// <param name="targetKind">The target kind it needs, or <see langword="null"/>.</param>
    /// <param name="deniedOrigins">The origins it refuses.</param>
    /// <param name="deniedHint">Where to run it instead; required with denied origins.</param>
    /// <param name="reachableBeforeAcceptance">Whether it runs before the licenses are accepted.</param>
    /// <param name="needsRunningApplication">Whether it needs the running application.</param>
    /// <param name="supportsDryRun">Whether it offers a dry run.</param>
    /// <param name="examples">Worked examples, or <see langword="null"/>.</param>
    /// <param name="validate">Checks the parameters after the strict read; returns the error or
    /// <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">A value breaks its rule.</exception>
    /// <example>
    /// <code>
    /// CommandDefinition&lt;CounterAddParameters, CounterValue&gt; add = new("sample.counter.add", "Adds an amount to
    /// the counter.",
    ///     CommandKind.Change);
    /// </code>
    /// </example>
    public CommandDefinition(string name, string description, CommandKind kind, string? targetKind = null,
        CommandOrigins deniedOrigins = CommandOrigins.None, string? deniedHint = null, bool reachableBeforeAcceptance =
            false,
        bool needsRunningApplication = false, bool supportsDryRun = false, IReadOnlyList<CommandExample>? examples =
            null,
        Func<TParameters, CommandError?>? validate = null)
        : base(name, description, kind, targetKind, deniedOrigins, deniedHint, reachableBeforeAcceptance,
            needsRunningApplication,
            supportsDryRun, examples) => Validate = validate;

    /// <inheritdoc/>
    public override Type ParametersType => typeof(TParameters);

    /// <inheritdoc/>
    public override Type ResultType => typeof(TResult);

    /// <summary>Checks the parameters after the strict read, or <see langword="null"/>.</summary>
    internal Func<TParameters, CommandError?>? Validate { get; }
}
