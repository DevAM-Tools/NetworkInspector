// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>The structural check of an OpenAPI 3.1 document that stands in for an OpenAPI reader (no reader package is
/// approved).</summary>
/// <remarks>Checks what an agent's reader relies on: the version, the info, unique operation ids, a responses object
/// per
/// operation, every <c>$ref</c> resolving inside the document, and every schema being an object or a boolean.</remarks>
internal static class OpenApiStructure
{
    /// <summary>The methods an OpenAPI path item may hold.</summary>
    private static readonly string[] _Methods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    /// <summary>Checks the document and returns every problem found.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The problems; empty when the structure holds.</returns>
    public static IReadOnlyList<string> Check(JsonElement document)
    {
        List<string> problems = [];
        if (!document.TryGetProperty("openapi", out JsonElement version) || version.GetString() != "3.1.0")
        {
            problems.Add("openapi is not 3.1.0");
        }

        if (!document.TryGetProperty("info", out JsonElement info) || !info.TryGetProperty("title", out _) || !info
            .TryGetProperty("version", out _))
        {
            problems.Add("info.title or info.version is missing");
        }

        // Operations: unique ids, a responses object each.
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (JsonProperty path in document.GetProperty("paths").EnumerateObject())
        {
            foreach (string method in _Methods)
            {
                if (!path.Value.TryGetProperty(method, out JsonElement operation))
                {
                    continue;
                }

                string? id = operation.TryGetProperty("operationId", out JsonElement idElement) ? idElement.GetString() : null;
                if (id is null || !ids.Add(id))
                {
                    problems.Add(Invariant($"{method} {path.Name}: operationId missing or repeated ({id})"));
                }

                if (!operation.TryGetProperty("responses", out JsonElement responses) || responses.ValueKind != JsonValueKind
                    .Object)
                {
                    problems.Add(Invariant($"{method} {path.Name}: no responses object"));
                }
            }
        }

        // References and schemas, everywhere in the document.
        _Walk(document, document, "#", problems);
        return problems;
    }

    /// <summary>Walks every node: resolves each <c>$ref</c> and checks each <c>schema</c> member.</summary>
    /// <param name="root">The document.</param>
    /// <param name="node">The node.</param>
    /// <param name="where">The JSON pointer of the node, for problems.</param>
    /// <param name="problems">Receives problems.</param>
    private static void _Walk(JsonElement root, JsonElement node, string where, List<string> problems)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in node.EnumerateArray())
            {
                _Walk(root, item, Invariant($"{where}/{index++}"), problems);
            }

            return;
        }

        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty member in node.EnumerateObject())
        {
            if (member.Name == "$ref" && member.Value.ValueKind == JsonValueKind.String && !_Resolves(root, member.Value
                .GetString()!))
            {
                problems.Add(Invariant($"{where}: $ref {member.Value.GetString()} does not resolve"));
            }

            if (member.Name == "schema" && member.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind
                .True or JsonValueKind.False))
            {
                problems.Add(Invariant($"{where}/schema is neither an object nor a boolean"));
            }

            _Walk(root, member.Value, Invariant($"{where}/{member.Name}"), problems);
        }
    }

    /// <summary>Whether a local reference points at a node of the document.</summary>
    /// <param name="root">The document.</param>
    /// <param name="reference">The reference, for example <c>#/components/schemas/Error</c>.</param>
    /// <returns><see langword="true"/> when every segment exists.</returns>
    private static bool _Resolves(JsonElement root, string reference)
    {
        if (!reference.StartsWith('#'))
        {
            return false;
        }

        JsonElement node = root;
        foreach (string segment in reference[1..].Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string name = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(name, out node))
            {
                return false;
            }
        }

        return true;
    }
}
