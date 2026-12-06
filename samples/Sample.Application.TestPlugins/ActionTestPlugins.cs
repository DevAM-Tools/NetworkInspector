// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>A test plugin that defines the action <c>sample.counter.reset</c> a second time, beside a command, a
/// subject kind, and an
/// action of its own: its commit must fail with a reason that names the id and both owners, and none of its
/// contributions may stay.</summary>
/// <remarks>It fails in every run that loads this assembly, on purpose: a duplicate definition is refused at the
/// commit, before any
/// setting could switch it off. The other plugins of this assembly are not touched by its failure.
/// Sync: ActionDefinitionTests (the
/// plugin name, the ids, the reason).</remarks>
[PluginEntry("testplugins.duplicateaction", "Duplicate Action Plugin", "Defines the sample's action sample.counter.reset a second time.")]
public sealed class DuplicateActionPlugin : ISamplePlugin
{
    /// <summary>The subject kind the plugin declares; it must be gone after the failed commit.</summary>
    public const string Kind = "duplicatething";

    /// <summary><c>testplugins.duplicateaction.hello</c>: answers done; it must be gone after the failed
    /// commit.</summary>
    public static CommandDefinition<NoParameters, Done> Hello { get; } = new("testplugins.duplicateaction.hello",
        "Answers done; the actions of the Duplicate Action Plugin name it.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Hello, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddSubjectKind(Kind, LocalText.Fixed("Duplicate thing"));
        builder.AddAction(new ActionDefinition("testplugins.duplicateaction.other", LocalText.Fixed("Other"), null, LocalText.Fixed("Answers done"),
            Kind, Hello.Name, static _ => "{}"));

        // The same id as the sample's own action: the sample registered it first, so this plugin is the one refused.
        builder.AddAction(new ActionDefinition("sample.counter.reset", LocalText.Fixed("Reset again"), null, LocalText.Fixed("Answers done"),
            "counter", Hello.Name, static _ => "{}"));
    }
}

/// <summary>A test plugin whose action names the subject kind <c>nosuch</c>, which nobody declares: its commit must
/// fail with the
/// sentence <c>Subject kind nosuch is not declared.</c></summary>
/// <remarks>It fails in every run that loads this assembly, on purpose (see <see cref="DuplicateActionPlugin"/>). Sync:
/// ActionDefinitionTests (the plugin name, the sentence).</remarks>
[PluginEntry("testplugins.unknownkind", "Unknown Kind Plugin", "Defines an action for the subject kind nosuch, which nobody declares.")]
public sealed class UnknownKindActionPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddAction(new ActionDefinition("testplugins.unknownkind.status", LocalText.Fixed("Status"), null, LocalText.Fixed("Reads the status"),
            "nosuch", AppCommands.Status.Name, static _ => "{}"));
    }
}

/// <summary>A test plugin with one action for counters whose check throws: the menu must leave it out with one Error,
/// whatever how often
/// it opens, and keep every other entry.</summary>
/// <remarks>Sync: ActionMenuTests (the plugin name, the action id).</remarks>
[PluginEntry("testplugins.throwingaction", "Throwing Action Plugin", "An action for counters whose check throws.")]
public sealed class ThrowingCheckActionPlugin : ISamplePlugin
{
    /// <summary><c>testplugins.throwingaction.run</c>: answers done; the action names it.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("testplugins.throwingaction.run",
        "Answers done; the action of the Throwing Action Plugin names it.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddAction(new ActionDefinition("testplugins.throwingaction.check", LocalText.Fixed("Throwing check"), null,
            LocalText.Fixed("Never shows"), "counter", Run.Name, static _ => "{}",
            static _ => throw new InvalidOperationException("The action check failed on purpose.")));
    }
}

/// <summary>A test plugin with two actions for counters, in this order: First action, Second action. It is the second
/// plugin with
/// counter actions (after the sample plugin), so a counter's menu shows two plugin submenus in load order.</summary>
/// <remarks>Sync: ActionMenuTests (the plugin name, the labels and their order).</remarks>
[PluginEntry("testplugins.twoactions", "Two Actions Plugin", "Two actions for counters.")]
public sealed class TwoActionsPlugin : ISamplePlugin
{
    /// <summary><c>testplugins.twoactions.run</c>: answers done; both actions name it.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("testplugins.twoactions.run",
        "Answers done; the actions of the Two Actions Plugin name it.", CommandKind.Change);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddAction(new ActionDefinition("testplugins.twoactions.first", LocalText.Fixed("First action"), null, LocalText.Fixed("The first"),
            "counter", Run.Name, static _ => "{}"));
        builder.AddAction(new ActionDefinition("testplugins.twoactions.second", LocalText.Fixed("Second action"), null,
            LocalText.Fixed("The second"), "counter", Run.Name, static _ => "{}"));
    }
}

/// <summary>A test plugin with one action for the base's subject kind <c>message</c>: <c>Mark this message</c> runs
/// <c>testplugins.messageaction.mark</c> with the id of the message the row stands for, so a row of the Messages page
/// shows the action
/// in this plugin's submenu and the command log names the message.</summary>
/// <remarks>
/// The base defines no message action of its own; this plugin is the one that proves a message row declares its
/// subject. Sync:
/// ActionMenuTests of NetworkInspector.BaseApp.UiTest and NetworkInspector.BaseApp.Tests (the plugin name, the label,
/// the command, the
/// answer text).</remarks>
[PluginEntry("testplugins.messageaction", "Message Action Plugin", "An action for messages: Mark this message.")]
public sealed class MessageActionPlugin : ISamplePlugin
{
    /// <summary><c>testplugins.messageaction.mark</c>: answers <c>Marked message {message}</c> and changes nothing; the
    /// action
    /// <c>testplugins.messageaction.mark</c> runs it.</summary>
    /// <remarks>Security: the id is checked as a positive whole number that fits a <see cref="long"/> (the type of a
    /// message id, a
    /// format fact), so a value the browser never sends but an agent might is refused by the pipeline, not
    /// echoed.</remarks>
    public static CommandDefinition<MarkMessageParameters, MarkedMessage> Mark { get; } = new("testplugins.messageaction.mark",
        "Marks a message for a test: answers Marked message {message}; message is the id of a message as messages.list names it.",
        CommandKind.Change,
        validate: static parameters => IsMessageId(parameters.Message)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters, "message is not a message id: a positive whole number.", "message"),
        examples: [new CommandExample("Mark message 1", "{\"message\":\"1\"}")]);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(Mark, static (parameters, _) =>
            ValueTask.FromResult(CommandResult.Ok(new MarkedMessage(Invariant($"Marked message {parameters.Message}")))));
        builder.AddAction(new ActionDefinition("testplugins.messageaction.mark", LocalText.Fixed("Mark this message"), Icons.Check,
            LocalText.Fixed("Marks this message for the test"), "message", Mark.Name, MarkParameters));
    }

    /// <summary>The parameters of <c>testplugins.messageaction.mark</c> for a message subject.</summary>
    /// <param name="subject">The message, for example <c>message:7</c>.</param>
    /// <returns>The JSON text, for example <c>{"message":"7"}</c>.</returns>
    /// <remarks>Security: written by the JSON serializer, so a value with a quote stays one string; the command still
    /// checks it.</remarks>
    internal static string MarkParameters(Subject subject) => JsonSerializer.Serialize(new MarkMessageParameters(subject
        .Value), BaseJson.Options);

    /// <summary>Whether a text is a message id: ASCII digits only (no sign, no space) whose value fits a
    /// <see cref="long"/> and is
    /// above 0.</summary>
    /// <param name="text">The text; null is no id.</param>
    /// <returns><see langword="true"/> for an id.</returns>
    internal static bool IsMessageId(string? text) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
            out long id) && id > 0;
}

/// <summary>Parameters of <c>testplugins.messageaction.mark</c>.</summary>
/// <param name="Message">The id of the message, for example <c>7</c>: a positive whole number that fits a 64-bit
/// integer.</param>
public sealed record MarkMessageParameters(string Message);

/// <summary>The answer of <c>testplugins.messageaction.mark</c>.</summary>
/// <param name="Text">The answer, for example <c>Marked message 7</c>; the menu shows it as the toast of the
/// action.</param>
public sealed record MarkedMessage(string Text);
