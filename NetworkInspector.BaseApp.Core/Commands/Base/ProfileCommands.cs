// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>The profiles and the active one. Names are marked untrusted: another client typed them.</summary>
/// <param name="Names">The profile names, sorted ignoring case.</param>
/// <param name="Active">The active profile.</param>
public sealed record ProfileList([property: UntrustedText] IReadOnlyList<string> Names,
    [property: UntrustedText] string Active);

/// <summary>Parameters of <c>profiles.switch</c> and <c>profiles.delete</c>.</summary>
/// <param name="Name">The profile name.</param>
public sealed record ProfileNameParameters(string Name);

/// <summary>Parameters of <c>profiles.create</c>.</summary>
/// <param name="Name">The new name.</param>
/// <param name="CopyFrom">The profile whose values are copied, or null for an empty profile.</param>
public sealed record ProfileCreateParameters(string Name, string? CopyFrom = null);

/// <summary>Parameters of <c>profiles.rename</c>.</summary>
/// <param name="OldName">The current name.</param>
/// <param name="NewName">The new name.</param>
public sealed record ProfileRenameParameters(string OldName, string NewName);

/// <summary>The commands of the profiles: list, switch, create, rename, delete. Each answers the profile list
/// afterwards.</summary>
public static class ProfileCommands
{
    /// <summary><c>profiles.list</c>: the profiles and the active one.</summary>
    public static CommandDefinition<NoParameters, ProfileList> List { get; } = new("profiles.list", "Lists the profiles and names the active one.",
        CommandKind.Read);

    /// <summary><c>profiles.switch</c>: makes another profile active; its pending values start empty.</summary>
    public static CommandDefinition<ProfileNameParameters, ProfileList> Switch { get; } = new("profiles.switch",
        "Makes another profile active for every window and agent; pending values of the old profile are discarded.", CommandKind.Change,
        validate: static parameters => _CheckName(parameters.Name, "name"));

    /// <summary><c>profiles.create</c>: creates an empty profile or a copy.</summary>
    public static CommandDefinition<ProfileCreateParameters, ProfileList> Create { get; } = new("profiles.create",
        "Creates a profile, empty or as a copy of another profile.", CommandKind.Change,
        validate: static parameters => _CheckName(parameters.Name, "name")
            ?? (parameters.CopyFrom is null ? null : _CheckName(parameters.CopyFrom, "copyFrom")),
        examples: [new CommandExample("Create work", "{\"name\":\"work\"}")]);

    /// <summary><c>profiles.rename</c>: renames a profile that is not active.</summary>
    public static CommandDefinition<ProfileRenameParameters, ProfileList> Rename { get; } = new("profiles.rename",
        "Renames a profile that is not active.", CommandKind.Change,
        validate: static parameters => _CheckName(parameters.OldName, "oldName") ?? _CheckName(parameters.NewName, "newName"));

    /// <summary><c>profiles.delete</c>: deletes a profile that is neither active nor the last; a dry run shows the list
    /// after it.</summary>
    public static CommandDefinition<ProfileNameParameters, ProfileList> Delete { get; } = new("profiles.delete",
        "Deletes a profile with its settings; the active and the last profile cannot be deleted. A dry run shows the list afterwards.",
        CommandKind.Destructive, supportsDryRun: true, validate: static parameters => _CheckName(parameters.Name, "name"));

    /// <summary>The refusal of a blank name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameter">The parameter name.</param>
    /// <returns>The refusal, or null; the name rule itself is the profile service's.</returns>
    private static CommandError? _CheckName(string name, string parameter) => string.IsNullOrWhiteSpace(name)
        ? new CommandError(CommandErrorCode.InvalidParameters, Invariant($"The parameter {parameter} must not be blank."), parameter)
        : null;
}

/// <summary>The handlers of <see cref="ProfileCommands"/>. Thread-safe: the profile service is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class ProfileCommandHandlers(BaseServices services)
{
    /// <summary>Lists the profiles.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The list.</returns>
    internal ValueTask<CommandResult<ProfileList>> ListAsync(NoParameters parameters, CommandContext context) => _Ok();

    /// <summary>Switches the active profile.</summary>
    /// <param name="parameters">The name.</param>
    /// <param name="context">The call.</param>
    /// <returns>The list, or NotFound naming the name.</returns>
    internal ValueTask<CommandResult<ProfileList>> SwitchAsync(ProfileNameParameters parameters,
        CommandContext context) =>
        services.Profiles.TrySwitch(parameters.Name, out string? problem)
            ? _Ok()
            : _Refuse(CommandErrorCode.NotFound, problem, "name");

    /// <summary>Creates a profile.</summary>
    /// <param name="parameters">The name and the copy source.</param>
    /// <param name="context">The call.</param>
    /// <returns>The list, or the refusal naming the name.</returns>
    internal ValueTask<CommandResult<ProfileList>> CreateAsync(ProfileCreateParameters parameters,
        CommandContext context) =>
        services.Profiles.TryCreate(parameters.Name, parameters.CopyFrom, out string? problem)
            ? _Ok()
            : _Refuse(CommandErrorCode.InvalidParameters, problem, "name");

    /// <summary>Renames a profile.</summary>
    /// <param name="parameters">The old and the new name.</param>
    /// <param name="context">The call.</param>
    /// <returns>The list, or InvalidState for the active profile, or the refusal of the new name.</returns>
    internal ValueTask<CommandResult<ProfileList>> RenameAsync(ProfileRenameParameters parameters,
        CommandContext context)
    {
        ProfileService profiles = services.Profiles;
        if (profiles.TryRename(parameters.OldName, parameters.NewName, out string? problem))
        {
            return _Ok();
        }

        // The active profile is a state of the application; any other refusal is about the names.
        return string.Equals(profiles.Active, parameters.OldName, StringComparison.OrdinalIgnoreCase)
            ? _Refuse(CommandErrorCode.InvalidState, problem, "oldName")
            : _Refuse(CommandErrorCode.InvalidParameters, problem, "newName");
    }

    /// <summary>Deletes a profile; a dry run answers the list as it would be.</summary>
    /// <param name="parameters">The name.</param>
    /// <param name="context">The call (dry run).</param>
    /// <returns>The list, or InvalidState for the last or the active profile.</returns>
    internal ValueTask<CommandResult<ProfileList>> DeleteAsync(ProfileNameParameters parameters, CommandContext context)
    {
        ProfileService profiles = services.Profiles;
        if (profiles.CheckDelete(parameters.Name) is { } refused)
        {
            return _Refuse(CommandErrorCode.InvalidState, refused, "name");
        }

        if (context.DryRun)
        {
            // Nothing is deleted: the answer is the list without the name.
            string[] after = [.. profiles.List().Where(name => !string.Equals(name, parameters.Name, StringComparison
                .OrdinalIgnoreCase))];
            return ValueTask.FromResult(CommandResult.Ok(new ProfileList(after, profiles.Active)));
        }

        return profiles.TryDelete(parameters.Name, out string? problem)
            ? _Ok()
            : _Refuse(CommandErrorCode.InvalidParameters, problem, "name");
    }

    /// <summary>The list now.</summary>
    /// <returns>The ok answer.</returns>
    private ValueTask<CommandResult<ProfileList>> _Ok()
    {
        ProfileService profiles = services.Profiles;
        return ValueTask.FromResult(CommandResult.Ok(new ProfileList(profiles.List(), profiles.Active)));
    }

    /// <summary>An error answer.</summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The sentence.</param>
    /// <param name="parameter">The parameter it names.</param>
    /// <returns>The answer.</returns>
    private static ValueTask<CommandResult<ProfileList>> _Refuse(CommandErrorCode code, string message,
        string parameter) =>
        ValueTask.FromResult(CommandResult.Fail<ProfileList>(new CommandError(code, message, parameter)));
}
