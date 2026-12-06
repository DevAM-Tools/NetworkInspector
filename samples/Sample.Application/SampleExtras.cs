// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample's message and secret commands and the environment hooks of the time tests.</summary>
/// <remarks>Thread safety: the composition is written once at compose time and read with
/// <see cref="Volatile"/>.</remarks>
internal sealed class SampleExtras
{
    /// <summary>The composition, after compose.</summary>
    private CoreComposition? _Composition;

    /// <summary>Keeps the composition.</summary>
    /// <param name="composition">The composition.</param>
    internal void Attach(CoreComposition composition) => Volatile.Write(ref _Composition, composition);

    /// <summary>Emits the messages.</summary>
    /// <param name="parameters">Text, count, distinct, type, and exception; the definition checked them.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> EmitAsync(SampleMessagesEmitParameters parameters, CommandContext context)
    {
        MessageHub messages = Volatile.Read(ref _Composition)!
            .Messages; // Non-null: commands run only after the composition.
        MessageType type = TypeOf(parameters.Type);

        // One exception for the whole call: its text is what the demo shows in the message's details.
        InvalidOperationException? exception = parameters.Exception
            ? new InvalidOperationException("Demo failure raised by sample.messages.emit.")
            : null;
        for (int i = 1; i <= parameters.Count; i++)
        {
            messages.Emit(type, SampleOwner.Name, parameters.Distinct
                ? Invariant($"{parameters.Text} {i}")
                : parameters.Text, exception);
        }

        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>The message type of a checked type word.</summary>
    /// <param name="type"><c>info</c>, <c>warning</c>, or <c>error</c> (the definition refused every other
    /// word).</param>
    /// <returns>The type.</returns>
    internal static MessageType TypeOf(string type) => type switch
    {
        "warning" => MessageType.Warning,
        "error" => MessageType.Error,
        _ => MessageType.Info,
    };

    /// <summary>Takes a secret (the command log masks it).</summary>
    /// <param name="parameters">The secret.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal static ValueTask<CommandResult<Done>> SecretAsync(SampleSecretParameters parameters,
        CommandContext context) =>
        ValueTask.FromResult(CommandResult.Ok<Done>(new()));
}
