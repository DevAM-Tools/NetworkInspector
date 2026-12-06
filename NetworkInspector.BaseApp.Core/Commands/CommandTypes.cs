// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>What a command does to the application's state.</summary>
public enum CommandKind : byte
{
    /// <summary>Reads only; runs at once on the caller's flow, never queued.</summary>
    Read,

    /// <summary>Changes state; runs one at a time on its queue.</summary>
    Change,

    /// <summary>Removes data; runs on its queue and needs <c>confirm</c> (or <c>dryRun</c>) from every origin but the
    /// UI.</summary>
    Destructive,
}

/// <summary>Where a command came from.</summary>
public enum CommandOrigin : byte
{
    /// <summary>The application window.</summary>
    Ui,

    /// <summary>The local REST surface.</summary>
    Rest,

    /// <summary>The MCP surface.</summary>
    Mcp,

    /// <summary>The command line.</summary>
    Cli,

    /// <summary>A plugin.</summary>
    Plugin,

    /// <summary>A replay of the command journal.</summary>
    Replay,
}

/// <summary>A set of origins, for the origins a command refuses.</summary>
[Flags]
public enum CommandOrigins : byte
{
    /// <summary>No origin.</summary>
    None = 0,

    /// <summary>The application window.</summary>
    Ui = 1,

    /// <summary>The local REST surface.</summary>
    Rest = 2,

    /// <summary>The MCP surface.</summary>
    Mcp = 4,

    /// <summary>The command line.</summary>
    Cli = 8,

    /// <summary>A plugin.</summary>
    Plugin = 16,

    /// <summary>A replay of the command journal.</summary>
    Replay = 32,
}

/// <summary>The stable code of a command answer that is not ok; agents branch on it.</summary>
public enum CommandErrorCode : byte
{
    /// <summary>No command has this name.</summary>
    UnknownCommand,

    /// <summary>A parameter, the target, <c>confirm</c>, or <c>dryRun</c> is wrong;
    /// <see cref="CommandError.Parameter"/> names it.</summary>
    InvalidParameters,

    /// <summary>The command cannot run in the application's current state.</summary>
    InvalidState,

    /// <summary>The target or an object the command names does not exist.</summary>
    NotFound,

    /// <summary>The command is not allowed from this origin.</summary>
    NotAllowed,

    /// <summary>The licenses of this start are not accepted yet.</summary>
    LicenseNotAccepted,

    /// <summary>A limit refused the command; the message is the hit sentence.</summary>
    LimitExceeded,

    /// <summary>The command was cancelled.</summary>
    Cancelled,

    /// <summary>The command failed while it ran; the Messages page holds the details.</summary>
    Failed,
}

/// <summary>Why a command answered with an error: a stable code, one sentence that says what to do, and the parameter
/// it names.</summary>
/// <param name="Code">The stable code.</param>
/// <param name="Message">One or two sentences for people and agents; never an exception text.</param>
/// <param name="Parameter">The parameter the error names (<c>amount</c>, <c>target</c>, <c>confirm</c>,
/// <c>parameters</c>), or
/// <see langword="null"/>.</param>
public readonly record struct CommandError(CommandErrorCode Code, string Message, string? Parameter = null);

/// <summary>The answer of one command: a value, or an error. Immutable.</summary>
/// <typeparam name="TResult">The result record.</typeparam>
/// <seealso cref="CommandResult"/>
public readonly struct CommandResult<TResult>
    where TResult : class
{
    /// <summary>Creates an answer; only <see cref="CommandResult"/> calls it.</summary>
    /// <param name="value">The result of a successful command.</param>
    /// <param name="error">The error of a failed command.</param>
    /// <param name="isOk">Whether the command succeeded.</param>
    internal CommandResult(TResult? value, CommandError error, bool isOk)
    {
        Value = value;
        Error = error;
        IsOk = isOk;
    }

    /// <summary>Whether the command succeeded; <see cref="Value"/> is then not null.</summary>
    [MemberNotNullWhen(true, nameof(Value))]
    public bool IsOk { get; }

    /// <summary>The result of a successful command; null otherwise.</summary>
    public TResult? Value { get; }

    /// <summary>The error of a failed command; <c>default</c> (no message) when <see cref="IsOk"/>.</summary>
    public CommandError Error { get; }
}

/// <summary>Creates command answers. The factories live here because a static member on the generic struct breaks
/// CA1000.
/// Stateless; thread-safe.</summary>
public static class CommandResult
{
    /// <summary>A successful answer.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="value">The result.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static CommandResult<TResult> Ok<TResult>(TResult value)
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(value);
        return new CommandResult<TResult>(value, default, true);
    }

    /// <summary>An answer with an error.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="error">The error; its message must not be null.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentException">The error has no message.</exception>
    public static CommandResult<TResult> Fail<TResult>(CommandError error)
        where TResult : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error.Message, nameof(error));
        return new CommandResult<TResult>(null, error, false);
    }
}

/// <summary>Marks a text parameter whose value is a secret: the command log and the journal write <c>***</c> instead.
/// Allowed on <see cref="string"/> properties only; the start refuses it elsewhere.</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class CommandSecretAttribute : Attribute;

/// <summary>Marks a result property whose text came from files, plugins, or other clients; agent answers mark it
/// untrusted.</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class UntrustedTextAttribute : Attribute;

/// <summary>A worked example of a command, listed in the catalog; its parameters are read strictly at start.</summary>
/// <param name="Title">What the example shows, one short phrase.</param>
/// <param name="ParametersJson">The parameters as one JSON object.</param>
public sealed record CommandExample(string Title, string ParametersJson);

/// <summary>What a running handler knows about its call.</summary>
/// <param name="Origin">Where the command came from.</param>
/// <param name="Target">The target instance, or <see langword="null"/> for an untargeted command.</param>
/// <param name="DryRun">Whether the command only reports what it would do.</param>
/// <param name="Confirmed">Whether the caller passed <c>confirm</c> (or the origin is the UI, which confirms
/// itself).</param>
/// <param name="Sequence">The sequence number of the submission, as in the command log.</param>
/// <param name="Cancellation">Cancelled when the caller gives up or a plugin call is abandoned.</param>
/// <param name="ViaHttp">Whether the call came over the loopback HTTP surface (REST), whatever its origin label says;
/// the access
/// rules treat such a call as an agent call (see <see cref="CommandCallOptions.ViaHttp"/>).</param>
public sealed record CommandContext(CommandOrigin Origin, TargetInstanceId? Target, bool DryRun, bool Confirmed,
    long Sequence,
    CancellationToken Cancellation, bool ViaHttp = false);

/// <summary>Runs one command.</summary>
/// <typeparam name="TParameters">The parameters record.</typeparam>
/// <typeparam name="TResult">The result record.</typeparam>
/// <param name="parameters">The parameters, read strictly.</param>
/// <param name="context">The call.</param>
/// <returns>The answer.</returns>
public delegate ValueTask<CommandResult<TResult>> CommandHandler<in TParameters, TResult>(TParameters parameters,
    CommandContext context)
    where TParameters : class
    where TResult : class;

/// <summary>The options of one call besides its parameters.</summary>
/// <param name="Target">The target instance as <c>kind:instance</c>, or <see langword="null"/>.</param>
/// <param name="DryRun">Only report what the command would do.</param>
/// <param name="Confirm">Confirm a destructive command.</param>
/// <param name="ViaHttp">The call came over the loopback HTTP surface; set by the REST routes only. Security: the
/// origin label
/// <c>cli</c> of an attached command line is a header, not a proof, so the settings that bound agents (<c>access.*</c>)
/// refuse
/// every call that carries this flag. The standalone command line runs in process and never sets it.</param>
public sealed record CommandCallOptions(string? Target = null, bool DryRun = false, bool Confirm = false, bool ViaHttp =
    false);

/// <summary>How a submission ended, in the command log.</summary>
public enum CommandOutcome : byte
{
    /// <summary>The command ran and answered ok.</summary>
    Ok,

    /// <summary>A check refused the command before it ran.</summary>
    Refused,

    /// <summary>The command ran and failed.</summary>
    Failed,

    /// <summary>The command was cancelled.</summary>
    Cancelled,
}
