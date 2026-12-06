// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Mcp;

/// <summary>The six MCP tools: a thin adapter that maps tool arguments to base commands and command answers to tool
/// results.</summary>
/// <remarks>
/// No logic of its own beyond argument mapping: every call runs one command of the catalog through AgentCommandRunner
/// (origin
/// mcp), so tools and commands cannot drift. The set is fixed; it does not grow with the catalog. All texts are
/// English.
/// Security: tool arguments are untrusted; unknown or mistyped arguments answer InvalidParameters naming them, and the
/// command
/// parameters pass the pipeline's strict reader. Thread-safe: immutable after construction.
/// Sync: docs/agents.md § Tools (names, arguments, descriptions).
/// </remarks>
internal sealed class AgentTools
{
    #region Tool table

    /// <summary>The JSON kind of a tool argument.</summary>
    private enum ArgumentKind : byte
    {
        /// <summary>A JSON string.</summary>
        Text,

        /// <summary>A JSON number that fits a 32-bit integer, at least 1.</summary>
        Count,

        /// <summary>true or false.</summary>
        Flag,

        /// <summary>A JSON object.</summary>
        Object,
    }

    /// <summary>One argument of a tool.</summary>
    /// <param name="Name">The argument name.</param>
    /// <param name="Kind">Its kind.</param>
    /// <param name="Required">Whether a call must give it.</param>
    /// <param name="Description">One English sentence.</param>
    private sealed record ToolArgument(string Name, ArgumentKind Kind, bool Required, string Description);

    /// <summary>One tool: its protocol facts and the command it runs.</summary>
    /// <param name="Name">The tool name.</param>
    /// <param name="Title">The title.</param>
    /// <param name="Description">One English sentence as to a new colleague.</param>
    /// <param name="Command">The base command, or null for run_command (the name comes from the call).</param>
    /// <param name="Arguments">The arguments.</param>
    /// <param name="ReadOnly">Read-only hint.</param>
    /// <param name="Destructive">Destructive hint.</param>
    /// <param name="Idempotent">Idempotent hint.</param>
    private sealed record ToolSpec(string Name, string Title, string Description, string? Command,
        ToolArgument[] Arguments, bool ReadOnly,
        bool Destructive, bool Idempotent);

    /// <summary>The six tools in their fixed order. Sync: docs/agents.md § Tools.</summary>
    private static readonly ToolSpec[] _Specs =
    [
        new("search_commands", "Search commands", "Finds commands of the catalog by words in their names and descriptions; start here.",
            "commands.search", [new("text", ArgumentKind.Text, true, "Words to find; empty lists every command."),
                new("max", ArgumentKind.Count, false, "The most commands to answer; agent.pageRows when omitted.")], true, false, true),
        new("describe_command", "Describe a command", "Shows one command with its parameter and result schemas and worked examples.",
            "commands.describe", [new("name", ArgumentKind.Text, true, "The command name, for example messages.list.")], true, false, true),
        new("run_command", "Run a command",
            "Runs one command of the catalog by name; find names with search_commands and parameters with describe_command. "
            + "Destructive commands need confirm: true or dryRun: true.", null,
            [new("name", ArgumentKind.Text, true, "The command name."),
                new("parameters", ArgumentKind.Object, false, "The parameters as describe_command shows them; {} when omitted."),
                new("target", ArgumentKind.Text, false, "The target instance as kind:instance, for commands with a target kind."),
                new("dryRun", ArgumentKind.Flag, false, "Answers what would change and changes nothing."),
                new("confirm", ArgumentKind.Flag, false, "Must be true to run a destructive command.")], false, true, false),
        new("read_status", "Read the status", "Reads the application status: identity, mode, message counts, jobs, status fields.",
            "app.status", [], true, false, true),
        new("read_licenses", "Read the licenses",
            "Reads the license inventory, its hash, and whether it is accepted, one page of entries at a time.", "license.read",
            [new("cursor", ArgumentKind.Text, false, "The cursor of the previous page."),
                new("pageSize", ArgumentKind.Count, false, "The most entries of this page.")], true, false, true),
        new("accept_licenses", "Accept the licenses",
            "Accepts the license inventory whose hash read_licenses showed; the answer comes after the plugins started.",
            "license.accept", [new("hash", ArgumentKind.Text, true, "The 64-character hash from read_licenses.")], false, false, true),
    ];

    /// <summary>The tool names in order, for the unknown-tool sentence.</summary>
    private static readonly string _Names = string.Join(", ", _Specs.Select(static spec => spec.Name));

    #endregion

    #region State

    /// <summary>The runner of the commands.</summary>
    private readonly AgentCommandRunner _Runner;

    /// <summary>The live holder of agent.pageRows (the default max of search_commands).</summary>
    private readonly Limit _PageRows;

    /// <summary>Called once per tool call (a stdio session counts its requests), or null.</summary>
    private readonly Action? _Touched;

    /// <summary>The protocol descriptions of the tools, built once.</summary>
    private readonly ModelContextProtocol.Protocol.Tool[] _Tools;

    /// <summary>Builds the tool list once: the input schemas are written with a JSON writer and parsed into
    /// elements.</summary>
    /// <param name="runner">The runner of the commands.</param>
    /// <param name="pageRows">The live holder of agent.pageRows.</param>
    /// <param name="touched">Called once per tool call, or null.</param>
    public AgentTools(AgentCommandRunner runner, Limit pageRows, Action? touched = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(pageRows);
        _Runner = runner;
        _PageRows = pageRows;
        _Touched = touched;
        _Tools = [.. _Specs.Select(static spec => new ModelContextProtocol.Protocol.Tool
        {
            Name = spec.Name,
            Title = spec.Title,
            Description = spec.Description,
            InputSchema = _Schema(spec),
            Annotations = new ToolAnnotations
            {
                Title = spec.Title,
                ReadOnlyHint = spec.ReadOnly,
                DestructiveHint = spec.Destructive,
                IdempotentHint = spec.Idempotent,
                OpenWorldHint = false,
            },
        })];
    }

    #endregion

    #region Handlers

    /// <summary>Answers tools/list with the six tools in fixed order.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tools.</returns>
    public ValueTask<ListToolsResult> ListAsync(RequestContext<ListToolsRequestParams> request,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(new ListToolsResult { Tools = [.. _Tools] });

    /// <summary>Runs one tool call; an unknown tool name is a protocol error, every command failure is a tool result
    /// with isError.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    /// <exception cref="McpProtocolException">No params, or an unknown tool.</exception>
    public ValueTask<CallToolResult> CallAsync(RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return CallAsync(request.Params, cancellationToken);
    }

    /// <summary>Runs one tool call from its parameters (the protocol handler and the tests).</summary>
    /// <param name="call">The call parameters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    /// <exception cref="McpProtocolException">No params, or an unknown tool.</exception>
    internal async ValueTask<CallToolResult> CallAsync(CallToolRequestParams? call, CancellationToken cancellationToken)
    {
        // 1. The tool: the set is the protocol's contract, so an unknown name is a protocol error.
        if (call is null)
        {
            throw new McpProtocolException("A tools/call request needs params.", McpErrorCode.InvalidParams);
        }

        ToolSpec spec = _Specs.FirstOrDefault(spec => string.Equals(spec.Name, call.Name, StringComparison.Ordinal))
            ?? throw new McpProtocolException(Invariant($"Unknown tool {call.Name}; the tools are {_Names}."), McpErrorCode.InvalidParams);
        _Touched?.Invoke();

        // 2. Arguments: unknown, mistyped, or missing ones answer InvalidParameters naming them.
        IDictionary<string, JsonElement> arguments = call.Arguments ?? new Dictionary<string, JsonElement>(
            StringComparer.Ordinal);
        if (_Check(spec, arguments) is { } refused)
        {
            return _Failed(refused);
        }

        // 3. Command parameters and options.
        (string command, ReadOnlyMemory<byte> parameters, CommandCallOptions options) = _Map(spec, arguments);

        // 4. Run through the one pipeline.
        JsonCommandAnswer answer = await _Runner.RunAsync(command, parameters, CommandOrigin.Mcp, options,
            cancellationToken).ConfigureAwait(false);

        // 5. Result: the result JSON (it carries the untrusted lists) as structured content and as text.
        if (answer.Ok)
        {
            string json = answer.ResultJson ?? "{}";
            return new CallToolResult { Content = [new TextContentBlock { Text = json }], StructuredContent = _Element(
                json), IsError = false };
        }

        return _Failed(answer.Error ?? new CommandError(CommandErrorCode.Failed, "The command returned no answer."));
    }

    #endregion

    #region Steps

    /// <summary>Checks the arguments of a call against the tool's set.</summary>
    /// <param name="spec">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The refusal, or null.</returns>
    private static CommandError? _Check(ToolSpec spec, IDictionary<string, JsonElement> arguments)
    {
        foreach ((string key, JsonElement value) in arguments)
        {
            ToolArgument? argument = spec.Arguments.FirstOrDefault(argument => string.Equals(argument.Name, key,
                StringComparison.Ordinal));
            if (argument is null)
            {
                string takes = spec.Arguments.Length == 0
                    ? "no arguments"
                    : string.Join(", ", spec.Arguments.Select(static item => item.Name));
                return new CommandError(CommandErrorCode.InvalidParameters,
                    Invariant($"Unknown argument {WebMessages.Clip(key)}; {spec.Name} takes {takes}."), WebMessages.Clip(key));
            }

            bool fits = argument.Kind switch
            {
                ArgumentKind.Text => value.ValueKind == JsonValueKind.String,
                ArgumentKind.Count => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int count)
                    && count >= 1,
                ArgumentKind.Flag => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                _ => value.ValueKind == JsonValueKind.Object,
            };
            if (!fits)
            {
                string kind = argument.Kind switch
                {
                    ArgumentKind.Text => "a string",
                    ArgumentKind.Count => "a whole number of at least 1",
                    ArgumentKind.Flag => "true or false",
                    _ => "an object",
                };
                return new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{argument.Name} must be {kind}."),
                    argument.Name);
            }
        }

        foreach (ToolArgument argument in spec.Arguments)
        {
            if (argument.Required && !arguments.ContainsKey(argument.Name))
            {
                return new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{argument.Name} is missing; {spec.Name} needs it."),
                    argument.Name);
            }
        }

        return null;
    }

    /// <summary>Maps checked arguments to the command, its UTF-8 parameters, and its call options.</summary>
    /// <param name="spec">The tool.</param>
    /// <param name="arguments">The checked arguments.</param>
    /// <returns>The command call.</returns>
    private (string Command, ReadOnlyMemory<byte> Parameters, CommandCallOptions Options) _Map(ToolSpec spec,
        IDictionary<string, JsonElement> arguments)
    {
        ArrayBufferWriter<byte> buffer = new(256);
        using Utf8JsonWriter writer = new(buffer);
        CommandCallOptions options = new();
        string command = spec.Command ?? arguments["name"]
            .GetString()!; // Non-null: run_command requires name, checked as a string.
        switch (spec.Name)
        {
            case "search_commands":
            {
                long ceiling = _PageRows.Ceiling;
                writer.WriteStartObject();
                writer.WriteString("text", arguments["text"].GetString());
                writer.WriteNumber("max", arguments.TryGetValue("max", out JsonElement max)
                    ? max.GetInt32()
                    : ceiling >= int.MaxValue ? int.MaxValue : (int)ceiling);
                writer.WriteEndObject();
                break;
            }

            case "run_command":
                if (arguments.TryGetValue("parameters", out JsonElement parameters))
                {
                    parameters.WriteTo(writer);
                }
                else
                {
                    writer.WriteStartObject();
                    writer.WriteEndObject();
                }

                options = new CommandCallOptions(arguments.TryGetValue("target", out JsonElement target)
                    ? target.GetString()
                    : null,
                    arguments.TryGetValue("dryRun", out JsonElement dryRun) && dryRun.GetBoolean(),
                    arguments.TryGetValue("confirm", out JsonElement confirm) && confirm.GetBoolean());
                break;
            default:
                // describe_command, read_status, read_licenses, accept_licenses: the arguments are the parameters, same
                // names.
                writer.WriteStartObject();
                foreach ((string key, JsonElement value) in arguments)
                {
                    writer.WritePropertyName(key);
                    value.WriteTo(writer);
                }

                writer.WriteEndObject();
                break;
        }

        writer.Flush();
        return (command, buffer.WrittenMemory, options);
    }

    /// <summary>A failed tool result: <c>{"error":{"code","message","parameter"}}</c> as text and structured
    /// content.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The result with isError.</returns>
    private static CallToolResult _Failed(CommandError error)
    {
        ArrayBufferWriter<byte> buffer = new(256);
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            CommandErrorJson.WriteMember(writer, error);
            writer.WriteEndObject();
        }

        string json = Encoding.UTF8.GetString(buffer.WrittenSpan);
        return new CallToolResult { Content = [new TextContentBlock { Text = json }], StructuredContent = _Element(
            json), IsError = true };
    }

    /// <summary>A detached element of a JSON text.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The element, valid after the document is gone.</returns>
    private static JsonElement _Element(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>The input schema of a tool: an object with its arguments, required ones listed, nothing else
    /// allowed.</summary>
    /// <param name="spec">The tool.</param>
    /// <returns>The schema element.</returns>
    private static JsonElement _Schema(ToolSpec spec)
    {
        ArrayBufferWriter<byte> buffer = new(512);
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "object");
            writer.WriteStartObject("properties");
            foreach (ToolArgument argument in spec.Arguments)
            {
                writer.WriteStartObject(argument.Name);
                writer.WriteString("type", argument.Kind switch
                {
                    ArgumentKind.Text => "string",
                    ArgumentKind.Count => "integer",
                    ArgumentKind.Flag => "boolean",
                    _ => "object",
                });
                if (argument.Kind == ArgumentKind.Count)
                {
                    writer.WriteNumber("minimum", 1);
                }

                writer.WriteString("description", argument.Description);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteStartArray("required");
            foreach (ToolArgument argument in spec.Arguments.Where(static argument => argument.Required))
            {
                writer.WriteStringValue(argument.Name);
            }

            writer.WriteEndArray();
            writer.WriteBoolean("additionalProperties", false);
            writer.WriteEndObject();
        }

        return _Element(Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    #endregion
}
