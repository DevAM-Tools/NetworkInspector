// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>One command as agents and the UI discover it.</summary>
/// <param name="Name">The command name.</param>
/// <param name="Description">English, one sentence.</param>
/// <param name="Kind">What the command does.</param>
/// <param name="TargetKind">The target kind it needs, or <see langword="null"/>.</param>
/// <param name="ReachableBeforeAcceptance">Whether it runs before the licenses are accepted.</param>
/// <param name="ParametersSchemaJson">The JSON schema of the parameters, compact, with
/// <c>additionalProperties: false</c>.</param>
/// <param name="ResultSchemaJson">The JSON schema of the result, compact.</param>
/// <param name="Examples">Worked examples.</param>
/// <param name="Owner">Who registered it.</param>
/// <param name="FromPlugin">Whether a plugin supplied it; its description is then marked untrusted.</param>
/// <param name="SupportsDryRun">Whether the command takes the <c>dryRun</c> option (every Destructive command
/// does).</param>
public sealed record CommandDescriptor(string Name, string Description, CommandKind Kind, string? TargetKind,
    bool ReachableBeforeAcceptance,
    string ParametersSchemaJson, string ResultSchemaJson, IReadOnlyList<CommandExample> Examples, string Owner,
        bool FromPlugin,
    bool SupportsDryRun);

/// <summary>Every command of the application with its schemas. An immutable snapshot, republished when plugins
/// commit.</summary>
/// <seealso cref="CommandRegistry"/>
public sealed class CommandCatalog
{
    /// <summary>The descriptors by name.</summary>
    private readonly FrozenDictionary<string, CommandDescriptor> _ByName;

    /// <summary>Creates the catalog.</summary>
    /// <param name="descriptors">Every descriptor; names are unique.</param>
    internal CommandCatalog(IEnumerable<CommandDescriptor> descriptors)
    {
        All = [.. descriptors.OrderBy(static descriptor => descriptor.Name, StringComparer.Ordinal)];
        _ByName = All.ToFrozenDictionary(static descriptor => descriptor.Name, StringComparer.Ordinal);
    }

    /// <summary>Every command, sorted by name.</summary>
    public IReadOnlyList<CommandDescriptor> All { get; }

    /// <summary>Finds a command by name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="descriptor">The descriptor when found.</param>
    /// <returns><see langword="true"/> when the command exists.</returns>
    public bool TryGet(string name, [NotNullWhen(true)] out CommandDescriptor? descriptor) => _ByName.TryGetValue(name,
        out descriptor);

    /// <summary>Finds commands by words: each token found in the name scores 3, in the description 1; only hits, best
    /// first,
    /// then by name. Tokens split at space, dot, and underscore, compared lower case.</summary>
    /// <param name="text">The words; empty lists every command in name order.</param>
    /// <param name="max">The most results, clamped to 1 to the number of commands.</param>
    /// <returns>The hits.</returns>
    public IReadOnlyList<CommandDescriptor> Search(string text, int max)
    {
        ArgumentNullException.ThrowIfNull(text);
        int limit = Math.Clamp(max, 1, Math.Max(1, All.Count));
        string[] tokens = text.ToLowerInvariant().Split([' ', '.', '_'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return [.. All.Take(limit)];
        }

        // Cold path: the catalog holds hundreds of commands at most.
        List<(CommandDescriptor Descriptor, int Score)> hits = [];
        foreach (CommandDescriptor descriptor in All)
        {
            int score = 0;
            foreach (string token in tokens)
            {
                score += descriptor.Name.Contains(token, StringComparison.OrdinalIgnoreCase)
                    ? 3
                    : 0;
                score += descriptor.Description.Contains(token, StringComparison.OrdinalIgnoreCase)
                    ? 1
                    : 0;
            }

            if (score > 0)
            {
                hits.Add((descriptor, score));
            }
        }

        return [.. hits.OrderByDescending(static hit => hit.Score).ThenBy(static hit => hit.Descriptor.Name,
            StringComparer.Ordinal)
            .Take(limit).Select(static hit => hit.Descriptor)];
    }

    /// <summary>The JSON schema of a type with <see cref="BaseJson.Options"/>: descriptions from
    /// <see cref="DescriptionAttribute"/>, null-oblivious members non-nullable, and <c>additionalProperties: false</c>
    /// at the root.</summary>
    /// <param name="type">The type.</param>
    /// <param name="closed">Whether the root refuses additional members (parameters).</param>
    /// <returns>The compact schema.</returns>
    /// <remarks>Perf: exporting a schema costs milliseconds per type, and every composition (and every plugin commit)
    /// asks for
    /// the same types again, so each schema is built once per type and kept. The tables key on the type weakly: a
    /// collectible
    /// plugin assembly stays collectible. Thread-safe: the tables are.</remarks>
    internal static string SchemaOf(Type type, bool closed)
    {
        ArgumentNullException.ThrowIfNull(type);
        return closed
            ? _ClosedSchemas.GetValue(type, static key => _Build(key, closed: true))
            : _OpenSchemas.GetValue(type, static key => _Build(key, closed: false));
    }

    /// <summary>The schemas of parameter types (closed root) by type.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, string> _ClosedSchemas = new();

    /// <summary>The schemas of result types (open root) by type.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, string> _OpenSchemas = new();

    /// <summary>Exports one schema; see <see cref="SchemaOf"/>.</summary>
    /// <param name="type">The type.</param>
    /// <param name="closed">Whether the root refuses additional members.</param>
    /// <returns>The compact schema.</returns>
    private static string _Build(Type type, bool closed)
    {
        JsonNode schema = JsonSchemaExporter.GetJsonSchemaAsNode(BaseJson.Options, type, new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = static (context, node) =>
            {
                DescriptionAttribute? description = context.PropertyInfo?.AttributeProvider?.GetCustomAttributes(
                    typeof(DescriptionAttribute), true)
                    .OfType<DescriptionAttribute>().FirstOrDefault();
                if (description is not null && node is JsonObject member)
                {
                    member["description"] = description.Description;
                }

                return node;
            },
        });
        if (closed && schema is JsonObject root)
        {
            root["additionalProperties"] = false;
        }

        return schema.ToJsonString();
    }
}
