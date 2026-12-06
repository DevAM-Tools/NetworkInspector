// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>Writes the OpenAPI 3.1 document of the REST surface from the command catalog. Stateless;
/// thread-safe.</summary>
/// <remarks>
/// The document is generated, never edited: one literal <c>POST /api/commands/&lt;name&gt;</c> per command in catalog
/// order
/// (OpenAPI 3.1 matches literal paths before templated ones), plus the fixed read routes. The descriptor schemas are
/// written raw;
/// core produced them with <see cref="JsonSchemaExporter"/>. Sync: <see cref="RestEndpoints.Map"/> (the fixed routes),
/// <see cref="RestErrorBody"/> (the error schema), <see cref="RestAnswers.StatusOf"/> (the error statuses).
/// </remarks>
internal static class OpenApiDocumentWriter
{
    /// <summary>The error statuses every operation may answer; each refers to the one error response.</summary>
    private static readonly string[] _ErrorStatuses = ["400", "401", "403", "404", "409", "413", "415", "429", "500", "503"];

    /// <summary>The error statuses of the fixed read routes (no body, no media type).</summary>
    private static readonly string[] _ReadErrorStatuses = ["400", "401", "403", "404", "409", "429", "500", "503"];

    /// <summary>Builds the document.</summary>
    /// <param name="catalog">The committed catalog.</param>
    /// <param name="identity">The application, for title and version.</param>
    /// <returns>The UTF-8 document.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static byte[] Build(CommandCatalog catalog, ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(identity);
        ArrayBufferWriter<byte> buffer = new(64 * 1_024);
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            _WriteHead(writer, identity);
            writer.WriteStartObject("paths");
            _WriteFixedRoutes(writer, catalog);
            foreach (CommandDescriptor descriptor in catalog.All)
            {
                _WriteCommand(writer, descriptor);
            }

            writer.WriteEndObject();
            _WriteComponents(writer);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    #region Head and components

    /// <summary>Writes version, dialect, info, servers, and security.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="identity">The application.</param>
    private static void _WriteHead(Utf8JsonWriter writer, ApplicationIdentity identity)
    {
        writer.WriteString("openapi", "3.1.0");
        writer.WriteString("jsonSchemaDialect", "https://json-schema.org/draft/2020-12/schema");
        writer.WriteStartObject("info");
        writer.WriteString("title", identity.DisplayName);
        writer.WriteString("version", identity.Version);
        writer.WriteString("description", Invariant($"Agent surface of {identity.DisplayName}. Every operation runs one command of the catalog."));
        writer.WriteEndObject();
        writer.WriteStartArray("servers");
        writer.WriteStartObject();
        writer.WriteString("url", "/");
        writer.WriteEndObject();
        writer.WriteEndArray();

        // The token is optional: an empty requirement means "no token needed" while access.requireToken is off.
        writer.WriteStartArray("security");
        writer.WriteStartObject();
        writer.WriteEndObject();
        writer.WriteStartObject();
        writer.WriteStartArray("bearer");
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndArray();
    }

    /// <summary>Writes the error schema, the error response, and the security scheme.</summary>
    /// <param name="writer">The writer.</param>
    private static void _WriteComponents(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("components");
        writer.WriteStartObject("schemas");
        writer.WritePropertyName("Error");
        JsonSchemaExporter.GetJsonSchemaAsNode(RestJson.Options, typeof(RestErrorBody), new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
        }).WriteTo(writer);
        writer.WriteEndObject();

        writer.WriteStartObject("responses");
        writer.WriteStartObject("Error");
        writer.WriteString("description", "The call failed; error.code names the reason.");
        _WriteJsonContent(writer, static inner => inner.WriteString("$ref", "#/components/schemas/Error"));
        writer.WriteEndObject();
        writer.WriteEndObject();

        writer.WriteStartObject("securitySchemes");
        writer.WriteStartObject("bearer");
        writer.WriteString("type", "http");
        writer.WriteString("scheme", "bearer");
        writer.WriteString("description",
            "Needed only when the setting access.requireToken is on; the token is printed on standard output at start.");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    #endregion

    #region Paths

    /// <summary>Writes status, search, describe, and the document's own route.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="catalog">The catalog, for the result schemas of the read commands.</param>
    private static void _WriteFixedRoutes(Utf8JsonWriter writer, CommandCatalog catalog)
    {
        writer.WriteStartObject("/api/status");
        _WriteRead(writer, catalog, "readStatus", "app.status", static _ => { });
        writer.WriteEndObject();

        writer.WriteStartObject("/api/commands");
        _WriteRead(writer, catalog, "searchCommands", "commands.search", static parameters =>
        {
            _WriteParameter(parameters, "search", "query", required: false, "string",
                "Words to find in command names and descriptions; every command when omitted.");
            _WriteParameter(parameters, "max", "query", required: false, "integer",
                "The most commands to answer, 1 to agent.pageRows.");
        });
        writer.WriteEndObject();

        writer.WriteStartObject("/api/commands/{name}");
        _WriteRead(writer, catalog, "describeCommand", "commands.describe", static parameters =>
            _WriteParameter(parameters, "name", "path", required: true, "string", "The command name."));
        writer.WriteEndObject();

        writer.WriteStartObject("/api/openapi.json");
        writer.WriteStartObject("get");
        writer.WriteString("operationId", "readOpenApi");
        writer.WriteString("summary", "Reads this document.");
        writer.WriteStartObject("responses");
        writer.WriteStartObject("200");
        writer.WriteString("description", "This document.");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes one GET operation that runs a read command of the base.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="catalog">The catalog.</param>
    /// <param name="operationId">The operation id.</param>
    /// <param name="command">The command it runs.</param>
    /// <param name="parameters">Writes the parameter objects.</param>
    private static void _WriteRead(Utf8JsonWriter writer, CommandCatalog catalog, string operationId, string command,
        Action<Utf8JsonWriter> parameters)
    {
        bool known = catalog.TryGet(command, out CommandDescriptor? descriptor);
        writer.WriteStartObject("get");
        writer.WriteString("operationId", operationId);
        writer.WriteString("summary", known ? descriptor!.Description : command);
        writer.WriteStartArray("parameters");
        parameters(writer);
        writer.WriteEndArray();
        _WriteResponses(writer, known ? descriptor!.ResultSchemaJson : "true", _ReadErrorStatuses);
        writer.WriteEndObject();
    }

    /// <summary>Writes the literal POST operation of one command.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="descriptor">The command.</param>
    private static void _WriteCommand(Utf8JsonWriter writer, CommandDescriptor descriptor)
    {
        writer.WriteStartObject(Invariant($"/api/commands/{descriptor.Name}"));
        writer.WriteStartObject("post");
        writer.WriteString("operationId", descriptor.Name);
        writer.WriteString("summary", descriptor.Description);

        // Query options exactly where they apply.
        writer.WriteStartArray("parameters");
        if (descriptor.TargetKind is not null)
        {
            _WriteParameter(writer, "target", "query", required: false, "string",
                Invariant($"The {descriptor.TargetKind} instance to run on, as kind:instance."));
        }

        if (descriptor.SupportsDryRun)
        {
            _WriteParameter(writer, "dryRun", "query", required: false, "boolean", "Answers what would change and changes nothing.");
        }

        if (descriptor.Kind == CommandKind.Destructive)
        {
            _WriteParameter(writer, "confirm", "query", required: false, "boolean", "Must be true to run this destructive command.");
        }

        writer.WriteEndArray();

        // The body: the strict parameter schema; required when the schema requires a member.
        writer.WriteStartObject("requestBody");
        writer.WriteBoolean("required", _HasRequired(descriptor.ParametersSchemaJson));
        _WriteJsonContent(writer, inner =>
        {
            inner.WritePropertyName("schema");
            inner.WriteRawValue(descriptor.ParametersSchemaJson, skipInputValidation: true);
        }, rawSchema: true);
        writer.WriteEndObject();

        _WriteResponses(writer, descriptor.ResultSchemaJson, _ErrorStatuses);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes the 200 answer with the result schema and the error statuses.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="resultSchemaJson">The result schema.</param>
    /// <param name="errors">The error statuses.</param>
    private static void _WriteResponses(Utf8JsonWriter writer, string resultSchemaJson, string[] errors)
    {
        writer.WriteStartObject("responses");
        writer.WriteStartObject("200");
        writer.WriteString("description", "Done.");
        _WriteJsonContent(writer, inner =>
        {
            inner.WritePropertyName("schema");
            inner.WriteStartObject();
            inner.WriteString("type", "object");
            inner.WriteStartObject("properties");
            inner.WriteStartObject("ok");
            inner.WriteBoolean("const", true);
            inner.WriteEndObject();
            inner.WritePropertyName("result");
            inner.WriteRawValue(resultSchemaJson, skipInputValidation: true);
            inner.WriteStartObject("sequence");
            inner.WriteString("type", "integer");
            inner.WriteEndObject();
            inner.WriteEndObject();
            inner.WriteStartArray("required");
            inner.WriteStringValue("ok");
            inner.WriteStringValue("result");
            inner.WriteStringValue("sequence");
            inner.WriteEndArray();
            inner.WriteEndObject();
        }, rawSchema: true);
        writer.WriteEndObject();
        foreach (string status in errors)
        {
            writer.WriteStartObject(status);
            writer.WriteString("$ref", "#/components/responses/Error");
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    #endregion

    #region Pieces

    /// <summary>Writes <c>content.application/json</c> with a schema.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="schema">Writes the schema object's members, or (with <paramref name="rawSchema"/>) the
    /// <c>schema</c> member itself.</param>
    /// <param name="rawSchema">Whether <paramref name="schema"/> writes the <c>schema</c> property name and
    /// value.</param>
    private static void _WriteJsonContent(Utf8JsonWriter writer, Action<Utf8JsonWriter> schema, bool rawSchema = false)
    {
        writer.WriteStartObject("content");
        writer.WriteStartObject("application/json");
        if (rawSchema)
        {
            schema(writer);
        }
        else
        {
            writer.WriteStartObject("schema");
            schema(writer);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes one parameter object.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The name.</param>
    /// <param name="location">query or path.</param>
    /// <param name="required">Whether it is required.</param>
    /// <param name="type">The JSON schema type.</param>
    /// <param name="description">One English sentence.</param>
    private static void _WriteParameter(Utf8JsonWriter writer, string name, string location, bool required, string type,
        string description)
    {
        writer.WriteStartObject();
        writer.WriteString("name", name);
        writer.WriteString("in", location);
        writer.WriteBoolean("required", required);
        writer.WriteString("description", description);
        writer.WriteStartObject("schema");
        writer.WriteString("type", type);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Whether a schema lists at least one required member at its root.</summary>
    /// <param name="schemaJson">The schema.</param>
    /// <returns><see langword="true"/> when the root has a non-empty <c>required</c> array.</returns>
    private static bool _HasRequired(string schemaJson)
    {
        using JsonDocument schema = JsonDocument.Parse(schemaJson);
        return schema.RootElement.ValueKind == JsonValueKind.Object
            && schema.RootElement.TryGetProperty("required", out JsonElement required)
            && required.ValueKind == JsonValueKind.Array
            && required.GetArrayLength() > 0;
    }

    #endregion
}
