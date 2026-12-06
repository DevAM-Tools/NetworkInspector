// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>instances.list</c>.</summary>
/// <param name="Kind">Only the instances of this target kind, or null for every kind.</param>
/// <param name="PageSize">The most rows of this page, 1 to the ceiling of <c>agent.pageRows</c>; that ceiling when
/// omitted.</param>
/// <param name="Cursor">The cursor of the previous page of the same list and the same <paramref name="Kind"/>; the
/// first page when
/// omitted.</param>
public sealed record InstanceListParameters(string? Kind = null, int? PageSize = null, string? Cursor = null);

/// <summary>Parameters of <c>instances.rename</c>.</summary>
/// <param name="Target">The instance, <c>kind:instance</c>, for example <c>counter:1</c>.</param>
/// <param name="Name">The new display name under the rule of <see cref="InstanceName.TryCheck"/>.</param>
public sealed record InstanceRenameParameters(string Target, string Name);

/// <summary>Parameters of <c>instances.setColor</c>.</summary>
/// <param name="Target">The instance, <c>kind:instance</c>.</param>
/// <param name="Color">1 to <see cref="DataPalette.Count"/>, or null for none.</param>
public sealed record InstanceColorParameters(string Target, int? Color);

/// <summary>One instance with its face. The display name is marked untrusted: an agent or another window typed
/// it.</summary>
/// <param name="Target">The id, <c>kind:instance</c>.</param>
/// <param name="Kind">The target kind.</param>
/// <param name="KindName">The UI name of the kind in English, for example <c>Counter</c>.</param>
/// <param name="Instance">The instance text.</param>
/// <param name="Name">The display name.</param>
/// <param name="Color">The palette color, 1 to <see cref="DataPalette.Count"/>, or null for none.</param>
/// <param name="ColorName">The English name of the color (<see cref="DataPalette.NameOf"/>), or null for none.</param>
public sealed record InstanceItem(string Target, string Kind, string KindName, string Instance,
    [property: UntrustedText] string Name, int? Color,
    string? ColorName);

/// <summary>The commands of the instances: list them with their faces, rename one, set its color. Every window that
/// shows an
/// instance follows a change at once (<see cref="TargetRegistry.Changed"/>).</summary>
/// <remarks>The commands take the instance as the parameter <c>target</c>, not as the call's target: they serve every
/// kind, while a
/// call's target belongs to the one kind of its command. So they run on the queue <c>app</c>; the registry keeps two
/// renames of
/// one kind apart on its own.
/// Sync: NetworkInspector.BaseApp/README.md § Instances and docs/agents.md (names and parameters).
/// </remarks>
/// <seealso cref="TargetRegistry"/>
/// <seealso cref="InstanceName"/>
public static class InstanceCommands
{
    /// <summary><c>instances.list</c>: one page of the instances that exist now with kind, kind name, display name, and
    /// color, ordered
    /// by kind, then instance text (ordinal).</summary>
    public static CommandDefinition<InstanceListParameters, ReadPage<InstanceItem>> List { get; } = new("instances.list",
        "Lists the instances, one page at a time, with kind, kind name, display name, and palette color; kind narrows to one kind.",
        CommandKind.Read, validate: static parameters => _CheckKind(parameters.Kind));

    /// <summary><c>instances.rename</c>: gives an instance a new display name, unique within its kind.</summary>
    public static CommandDefinition<InstanceRenameParameters, InstanceItem> Rename { get; } = new("instances.rename",
        "Renames an instance: 1 to 64 letters, digits, spaces, and . _ - ( ) #, no space at either end, unique within its kind.",
        CommandKind.Change, validate: static parameters => _CheckTarget(parameters.Target) ?? _CheckName(parameters
            .Name),
        examples: [new CommandExample("Rename counter 1", "{\"target\":\"counter:1\",\"name\":\"Front door\"}")]);

    /// <summary><c>instances.setColor</c>: gives an instance a palette color, or none.</summary>
    /// <remarks>Sync: <see cref="DataPalette.Count"/> (the 10 in the description).</remarks>
    public static CommandDefinition<InstanceColorParameters, InstanceItem> SetColor { get; } = new("instances.setColor",
        "Sets the palette color of an instance, 1 to 10, or null for none.", CommandKind.Change,
        validate: static parameters => _CheckTarget(parameters.Target) ?? _CheckColor(parameters.Color),
        examples: [new CommandExample("Color counter 1 orange", "{\"target\":\"counter:1\",\"color\":4}")]);

    /// <summary>The refusal of a kind that is no valid kind text.</summary>
    /// <param name="kind">The kind, or null.</param>
    /// <returns><c>InvalidParameters</c> naming <c>kind</c>, or null; an unknown but valid kind lists
    /// nothing.</returns>
    private static CommandError? _CheckKind(string? kind) => kind is null || CommandDefinition.IsValidKind(kind)
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters,
            Invariant($"The kind '{StrictParameters.Clip(kind)}' is not a lower-case letter followed by lower-case letters and digits."), "kind");

    /// <summary>The refusal of a target that is not of the form <c>kind:instance</c>.</summary>
    /// <param name="target">The target text.</param>
    /// <returns><c>InvalidParameters</c> naming <c>target</c>, or null.</returns>
    private static CommandError? _CheckTarget(string target) => TargetInstanceId.TryParse(target ?? string.Empty, out _,
        out string? problem)
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters, problem, "target");

    /// <summary>The refusal of a name that breaks the name rule; the registry checks it again for code
    /// callers.</summary>
    /// <param name="name">The name.</param>
    /// <returns><c>InvalidParameters</c> naming <c>name</c> with the rule's sentence, or null.</returns>
    private static CommandError? _CheckName(string name) => InstanceName.TryCheck(name, out string? problem)
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters, problem, "name");

    /// <summary>The refusal of a color outside the palette.</summary>
    /// <param name="color">The color.</param>
    /// <returns><c>InvalidParameters</c> naming <c>color</c>, or null.</returns>
    private static CommandError? _CheckColor(int? color) => TargetRegistry.ColorProblem(color) is { } problem
        ? new CommandError(CommandErrorCode.InvalidParameters, problem, "color")
        : null;
}

/// <summary>The handlers of <see cref="InstanceCommands"/>. Thread-safe: the target registry is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class InstanceCommandHandlers(BaseServices services)
{
    /// <summary>The language of the kind names agents read.</summary>
    private const string _AgentLanguage = "en";

    /// <summary>Lists one page of the instances with their faces.</summary>
    /// <param name="parameters">The kind filter, the page size, and the cursor.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page (empty for a kind nobody registered), or the refusal of the page size or the cursor.</returns>
    /// <remarks>The version is read before the snapshot: a change in between makes the next cursor stale (refused),
    /// never a cursor
    /// that silently points into a shifted list. The list name carries the kind filter, so a cursor of another filter
    /// is refused
    /// too; the kind enters as its per-process hash, because a list name has at most 64 characters and a kind may have
    /// 64 itself
    /// (cursors are per process anyway, and a collision only lets a cursor through whose version must still
    /// match).</remarks>
    internal ValueTask<CommandResult<ReadPage<InstanceItem>>> ListAsync(InstanceListParameters parameters,
        CommandContext context)
    {
        long version = services.Targets.Version;
        IReadOnlyList<KeyValuePair<TargetInstanceId, InstanceFace>> rows = services.Targets.Snapshot(parameters.Kind);
        InstanceItem[] items = new InstanceItem[rows.Count];
        for (int index = 0; index < items.Length; index++)
        {
            items[index] = _Item(rows[index].Key, rows[index].Value);
        }

        string listName = parameters.Kind is { } kind
            ? Invariant($"instances.{StringComparer.Ordinal.GetHashCode(kind):x8}")
            : "instances";
        return ValueTask.FromResult(services.Paging.TryPage(listName, version, items, parameters.PageSize, parameters
            .Cursor,
            out ReadPage<InstanceItem>? page, out CommandError? error)
            ? CommandResult.Ok(page)
            : CommandResult.Fail<ReadPage<InstanceItem>>(error.Value));
    }

    /// <summary>Renames an instance.</summary>
    /// <param name="parameters">The target and the name (both checked by the validator).</param>
    /// <param name="context">The call.</param>
    /// <returns>The instance after the change, NotFound for an instance that does not exist, or InvalidParameters
    /// naming
    /// <c>name</c> with the uniqueness sentence.</returns>
    internal ValueTask<CommandResult<InstanceItem>> RenameAsync(InstanceRenameParameters parameters,
        CommandContext context)
    {
        _ = TargetInstanceId.TryParse(parameters.Target, out TargetInstanceId id,
            out _); // True: the validator parsed it.
        return ValueTask.FromResult(services.Targets.TrySetName(id, parameters.Name, out string? problem)
            ? _Answer(id)
            : _Refuse(id, problem, "name"));
    }

    /// <summary>Sets the color of an instance.</summary>
    /// <param name="parameters">The target and the color (both checked by the validator).</param>
    /// <param name="context">The call.</param>
    /// <returns>The instance after the change, or NotFound for an instance that does not exist.</returns>
    internal ValueTask<CommandResult<InstanceItem>> SetColorAsync(InstanceColorParameters parameters,
        CommandContext context)
    {
        _ = TargetInstanceId.TryParse(parameters.Target, out TargetInstanceId id,
            out _); // True: the validator parsed it.
        return ValueTask.FromResult(services.Targets.TrySetColor(id, parameters.Color, out string? problem)
            ? _Answer(id)
            : _Refuse(id, problem, "color"));
    }

    /// <summary>The ok answer with the instance's face now.</summary>
    /// <param name="id">The instance.</param>
    /// <returns>The answer; NotFound when the instance ended right after the change.</returns>
    private CommandResult<InstanceItem> _Answer(TargetInstanceId id) => services.Targets.TryGetFace(id,
        out InstanceFace? face)
        ? CommandResult.Ok(_Item(id, face))
        : _Refuse(id, Invariant($"There is no instance {id}."), "target");

    /// <summary>A refusal: NotFound naming <c>target</c> when the instance does not exist, else InvalidParameters
    /// naming
    /// <paramref name="parameter"/>.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="problem">The registry's sentence.</param>
    /// <param name="parameter">The parameter a refusal of an existing instance names.</param>
    /// <returns>The answer.</returns>
    private CommandResult<InstanceItem> _Refuse(TargetInstanceId id, string problem, string parameter) => services
        .Targets.Exists(id)
        ? CommandResult.Fail<InstanceItem>(new CommandError(CommandErrorCode.InvalidParameters, problem, parameter))
        : CommandResult.Fail<InstanceItem>(new CommandError(CommandErrorCode.NotFound, problem, "target"));

    /// <summary>One row of the answer.</summary>
    /// <param name="id">The instance.</param>
    /// <param name="face">Its face.</param>
    /// <returns>The row; the kind name falls back to the kind text for a kind without a UI name (none exists after the
    /// freeze).</returns>
    private InstanceItem _Item(TargetInstanceId id, InstanceFace face)
    {
        string kindName = services.Targets.TryGetKindName(id.Kind, out LocalText? uiName)
            ? uiName.Resolve(services.Texts, _AgentLanguage)
            : id.Kind;
        string? colorName = face.Color is { } color
            ? DataPalette.NameOf(color)
            : null;
        return new InstanceItem(id.ToString(), id.Kind, kindName, id.Instance, face.Name, face.Color, colorName);
    }
}
