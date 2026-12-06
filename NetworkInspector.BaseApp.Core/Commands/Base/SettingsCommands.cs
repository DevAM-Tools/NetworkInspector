// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>Parameters of <c>settings.read</c>; every given member narrows.</summary>
/// <param name="Scope"><c>application</c>, <c>profile</c>, <c>kind:instance</c>, or null for every scope.</param>
/// <param name="Group">One group name, or null.</param>
/// <param name="Key">One key, or null.</param>
/// <param name="Search">A text found ignoring case in key, UI name, description, or group UI name, or null.</param>
public sealed record SettingsReadParameters(string? Scope = null, string? Group = null, string? Key = null,
    string? Search = null);

/// <summary>The answer of <c>settings.read</c>.</summary>
/// <param name="Rows">The rows; each row marks its own untrusted texts.</param>
public sealed record SettingsReadResult(IReadOnlyList<SettingRow> Rows);

/// <summary>Parameters of <c>settings.set</c>.</summary>
/// <param name="Scope">The scope.</param>
/// <param name="Key">The setting key.</param>
/// <param name="Value">The value in the text form (compact JSON for lists).</param>
public sealed record SettingsSetParameters(string Scope, string Key, string Value);

/// <summary>Parameters of <c>settings.apply</c> and <c>settings.discard</c>.</summary>
/// <param name="Scope">The scope.</param>
public sealed record SettingsScopeParameters(string Scope);

/// <summary>Parameters of <c>settings.restoreDefault</c>.</summary>
/// <param name="Scope">The scope.</param>
/// <param name="Key">The setting key.</param>
public sealed record SettingsKeyParameters(string Scope, string Key);

/// <summary>The commands of the settings: read, set pending, apply, discard, restore the default.</summary>
/// <remarks>Before the licenses are accepted only the plugin paths can be read and set and only the application scope
/// applied or
/// discarded, so a person can fix a plugin path before any plugin code runs; every other use answers the gate's
/// refusal.</remarks>
public static class SettingsCommands
{
    /// <summary>Longest scope, key, group, or search text.</summary>
    private const int _MaxName = 256;

    /// <summary><c>settings.read</c>: the rows of every scope, narrowed by scope, group, key, and search.</summary>
    public static CommandDefinition<SettingsReadParameters, SettingsReadResult> Read { get; } = new("settings.read",
        "Reads settings with their values, defaults, pending values, and states; narrow by scope, group, key, or search text.", CommandKind.Read,
        reachableBeforeAcceptance: true, validate: static parameters => _CheckScope(parameters.Scope, optional: true)
            ?? BaseCommandSet.CheckLength(parameters.Group, _MaxName, "group")
            ?? BaseCommandSet.CheckLength(parameters.Key, _MaxName, "key")
            ?? BaseCommandSet.CheckLength(parameters.Search, _MaxName, "search"));

    /// <summary><c>settings.set</c>: makes a value pending in one scope; nothing is saved before
    /// <c>settings.apply</c>.</summary>
    public static CommandDefinition<SettingsSetParameters, SettingRow> Set { get; } = new("settings.set",
        "Sets the pending value of one setting in one scope, shared by every window and agent; settings.apply makes it effective.",
        CommandKind.Change, reachableBeforeAcceptance: true, validate: static parameters => _CheckScope(parameters
            .Scope, optional: false)
            ?? _CheckKey(parameters.Key),
        examples: [new CommandExample("Light theme", "{\"scope\":\"profile\",\"key\":\"ui.theme\",\"value\":\"light\"}")]);

    /// <summary><c>settings.apply</c>: applies every pending value of one scope and saves the persisted
    /// scopes.</summary>
    public static CommandDefinition<SettingsScopeParameters, ApplyResult> Apply { get; } = new("settings.apply",
        "Applies every pending value of one scope; lists the keys in effect now and those waiting for a reset or a restart.",
        CommandKind.Change, reachableBeforeAcceptance: true, validate: static parameters => _CheckScope(parameters
            .Scope, optional: false));

    /// <summary><c>settings.discard</c>: drops every pending value of one scope.</summary>
    public static CommandDefinition<SettingsScopeParameters, Done> Discard { get; } = new("settings.discard",
        "Drops every pending value and refused text of one scope.", CommandKind.Change, reachableBeforeAcceptance: true,
        validate: static parameters => _CheckScope(parameters.Scope, optional: false));

    /// <summary><c>settings.restoreDefault</c>: returns one key to its default and saves that.</summary>
    public static CommandDefinition<SettingsKeyParameters, SettingRow> RestoreDefault { get; } = new("settings.restoreDefault",
        "Returns one setting to its default at once and removes it from the settings file.", CommandKind.Change,
        validate: static parameters => _CheckScope(parameters.Scope, optional: false) ?? _CheckKey(parameters.Key));

    /// <summary>The refusal of a scope text that does not parse.</summary>
    /// <param name="scope">The text.</param>
    /// <param name="optional">Whether null is allowed.</param>
    /// <returns>The refusal, or null.</returns>
    private static CommandError? _CheckScope(string? scope, bool optional)
    {
        if (scope is null)
        {
            return optional
                ? null
                : new CommandError(CommandErrorCode.InvalidParameters, "The scope is required: application, profile, or kind:instance.", "scope");
        }

        return SettingScopeId.TryParse(scope, out _, out string? problem)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters, problem, "scope");
    }

    /// <summary>The refusal of a blank or too long key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The refusal, or null.</returns>
    private static CommandError? _CheckKey(string key) => string.IsNullOrWhiteSpace(key)
        ? new CommandError(CommandErrorCode.InvalidParameters, "The key must not be blank.", "key")
        : BaseCommandSet.CheckLength(key, _MaxName, "key");
}

/// <summary>The handlers of <see cref="SettingsCommands"/>. Thread-safe: the settings service is.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class SettingsCommandHandlers(BaseServices services)
{
    /// <summary>The first word of the settings that bound agents; agents cannot set them.</summary>
    internal const string AccessPrefix = "access.";

    /// <summary>Reads the rows; before acceptance only the group <c>plugins</c>.</summary>
    /// <param name="parameters">The narrowing.</param>
    /// <param name="context">The call.</param>
    /// <returns>The rows, or the refusal.</returns>
    internal ValueTask<CommandResult<SettingsReadResult>> ReadAsync(SettingsReadParameters parameters,
        CommandContext context)
    {
        if (!services.Gate.IsOpen && !string.Equals(parameters.Group, PluginPathsSetting.GroupName, StringComparison
            .Ordinal))
        {
            return _Refuse<SettingsReadResult>(CommandPipeline.LicenseNotAccepted);
        }

        SettingScopeId? scope = null;
        if (parameters.Scope is { } text)
        {
            // Parsed by the validator already; an instance that ended meanwhile is named.
            _ = SettingScopeId.TryParse(text, out SettingScopeId parsed, out _);
            if (_MissingScope(parsed) is { } missing)
            {
                return _Refuse<SettingsReadResult>(missing);
            }

            scope = parsed;
        }

        IReadOnlyList<SettingRow> rows = services.Settings.Read(new SettingsQuery(scope, parameters.Group, parameters
            .Key, parameters.Search));
        return ValueTask.FromResult(CommandResult.Ok(new SettingsReadResult(rows)));
    }

    /// <summary>Sets a pending value; before acceptance only <c>plugins.paths</c> of the application scope.</summary>
    /// <param name="parameters">Scope, key, value.</param>
    /// <param name="context">The call.</param>
    /// <returns>The row after the set, or the refusal naming scope, key, or value.</returns>
    internal ValueTask<CommandResult<SettingRow>> SetAsync(SettingsSetParameters parameters, CommandContext context)
    {
        _ = SettingScopeId.TryParse(parameters.Scope, out SettingScopeId scope, out _);
        if (!services.Gate.IsOpen && !_IsPluginPaths(scope, parameters.Key))
        {
            return _Refuse<SettingRow>(CommandPipeline.LicenseNotAccepted);
        }

        if (_AccessRefusal("settings.set", parameters.Key, context) is { } refused)
        {
            return _Refuse<SettingRow>(refused);
        }

        SettingsService settings = services.Settings;
        if (!settings.TrySetPending(scope, parameters.Key, parameters.Value, out string? problem))
        {
            // The sentence says what is wrong; the parameter tells an agent which input to change.
            string parameter = !settings.Exists(scope, out _) ? "scope"
                : _RowOf(scope, parameters.Key) is null ? "key"
                : "value";
            return _Refuse<SettingRow>(new CommandError(CommandErrorCode.InvalidParameters, problem, parameter));
        }

        return ValueTask.FromResult(CommandResult.Ok(_RowOf(scope, parameters
            .Key)!)); // Non-null: the key exists, the set succeeded.
    }

    /// <summary>Applies the pending values of a scope; before acceptance only the application scope.</summary>
    /// <param name="parameters">The scope.</param>
    /// <param name="context">The call.</param>
    /// <returns>The keys by activation.</returns>
    internal async ValueTask<CommandResult<ApplyResult>> ApplyAsync(SettingsScopeParameters parameters,
        CommandContext context)
    {
        if (_ScopeRefusal(parameters.Scope, out SettingScopeId scope) is { } refusal)
        {
            return CommandResult.Fail<ApplyResult>(refusal);
        }

        return CommandResult.Ok(await services.Settings.ApplyAsync(scope).ConfigureAwait(false));
    }

    /// <summary>Discards the pending values of a scope; before acceptance only the application scope.</summary>
    /// <param name="parameters">The scope.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> DiscardAsync(SettingsScopeParameters parameters, CommandContext context)
    {
        if (_ScopeRefusal(parameters.Scope, out SettingScopeId scope) is { } refusal)
        {
            return _Refuse<Done>(refusal);
        }

        services.Settings.Discard(scope);
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Restores the default of one key.</summary>
    /// <param name="parameters">Scope and key.</param>
    /// <param name="context">The call.</param>
    /// <returns>The row afterwards, or the refusal of an access key from an agent (see
    /// <see cref="_AccessRefusal"/>).</returns>
    internal async ValueTask<CommandResult<SettingRow>> RestoreDefaultAsync(SettingsKeyParameters parameters,
        CommandContext context)
    {
        if (_AccessRefusal("settings.restoreDefault", parameters.Key, context) is { } refused)
        {
            return CommandResult.Fail<SettingRow>(refused);
        }

        _ = SettingScopeId.TryParse(parameters.Scope, out SettingScopeId scope, out _);
        if (await services.Settings.RestoreDefaultAsync(scope, parameters.Key).ConfigureAwait(false) is { } problem)
        {
            string parameter = services.Settings.Exists(scope, out _)
                ? "key"
                : "scope";
            return CommandResult.Fail<SettingRow>(new CommandError(CommandErrorCode.InvalidParameters, problem,
                parameter));
        }

        return CommandResult.Ok(_RowOf(scope, parameters.Key)!); // Non-null: the key exists.
    }

    /// <summary>The refusal of a change to an access key from an agent, or null.</summary>
    /// <param name="command">The command name for the sentence.</param>
    /// <param name="key">The key the call changes.</param>
    /// <param name="context">The call: its origin and whether it came over HTTP.</param>
    /// <returns><see cref="CommandErrorCode.NotAllowed"/> naming <c>key</c> for a key that starts with
    /// <see cref="AccessPrefix"/>
    /// from origin REST, MCP, or replay, or from any call over HTTP; else null.</returns>
    /// <remarks>Security: the access settings bound what agents may do, and both switches are open by default, so a
    /// restore
    /// loosens them as much as a set. Threat: an agent turns off the file restriction or the token check, or adds a
    /// folder to
    /// its own list. Mitigation: set and restore of an access key are refused for REST, MCP, and replay, and for every
    /// call over
    /// HTTP, because the <c>cli</c> label of an attached command line is a header any local process can send; the
    /// window and
    /// the standalone command line may. Rejected: refusing the whole family for agents (they may change every other
    /// setting);
    /// trusting the label (it turns the restriction into a request to well-behaved agents). Residual risk: a person who
    /// applies
    /// a pending value an agent cannot set is the person's choice.</remarks>
    private static CommandError? _AccessRefusal(string command, string key, CommandContext context)
    {
        bool agent = context.ViaHttp || context.Origin is CommandOrigin.Rest or CommandOrigin.Mcp or CommandOrigin
            .Replay;
        if (!agent || !key.StartsWith(AccessPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        // An attached command line is named as itself, so its user learns why the label does not help.
        string origin = context.ViaHttp && context.Origin == CommandOrigin.Cli
            ? "cli over HTTP"
            : JsonNamingPolicy.CamelCase.ConvertName(context.Origin.ToString());
        const string Where = "it can only be done in the application window or on the command line without a running instance.";
        return new CommandError(CommandErrorCode.NotAllowed,
            Invariant($"{command} of {StrictParameters.Clip(key)} is not allowed from origin {origin}: {Where}"), "key");
    }

    /// <summary>The refusal of a scope of apply or discard: the closed gate for every scope but the application, or a
    /// missing scope.</summary>
    /// <param name="text">The scope text (parsed by the validator).</param>
    /// <param name="scope">The parsed scope.</param>
    /// <returns>The refusal, or null.</returns>
    private CommandError? _ScopeRefusal(string text, out SettingScopeId scope)
    {
        _ = SettingScopeId.TryParse(text, out scope, out _);
        if (!services.Gate.IsOpen && scope != SettingScopeId.Application)
        {
            return CommandPipeline.LicenseNotAccepted;
        }

        return _MissingScope(scope);
    }

    /// <summary>The refusal of a scope that does not exist now.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The refusal, or null.</returns>
    private CommandError? _MissingScope(SettingScopeId scope) => services.Settings.Exists(scope, out string? problem)
        ? null
        : new CommandError(CommandErrorCode.InvalidParameters, problem, "scope");

    /// <summary>Whether a set is the one allowed before acceptance: <c>plugins.paths</c> of the application
    /// scope.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> for the plugin paths.</returns>
    /// <remarks>Security: before acceptance no plugin code runs, and the plugin paths are the one setting a person may
    /// need to fix
    /// to get there. Threat: a gate hole for every other setting. Rejected: making the whole family unreachable (a
    /// broken plugin
    /// path could then not be fixed through any client). Residual risk: none; the paths are checked by the value
    /// rules.</remarks>
    private static bool _IsPluginPaths(SettingScopeId scope, string key) =>
        scope == SettingScopeId.Application && string.Equals(key, PluginPathsSetting.Name, StringComparison.Ordinal);

    /// <summary>The row of one key, or null.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns>The row.</returns>
    private SettingRow? _RowOf(SettingScopeId scope, string key)
    {
        IReadOnlyList<SettingRow> rows = services.Settings.Read(new SettingsQuery(scope, Key: key));
        return rows.Count > 0
            ? rows[0]
            : null;
    }

    /// <summary>An error answer.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="error">The error.</param>
    /// <returns>The answer.</returns>
    private static ValueTask<CommandResult<T>> _Refuse<T>(CommandError error)
        where T : class => ValueTask.FromResult(CommandResult.Fail<T>(error));
}
