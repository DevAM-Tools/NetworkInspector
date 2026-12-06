// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>Writes the one error object of every agent surface: <c>"error":{"code","message","parameter"}</c>.
/// Stateless; thread-safe.</summary>
/// <remarks>REST writes it inside its answer body, MCP as the text and structured content of a failed tool result, so
/// both surfaces
/// show the same code words for the same answer. Sync: docs/agents.md § Error codes (the code words).</remarks>
internal static class CommandErrorJson
{
    /// <summary>Writes the member <c>error</c> into an open object.</summary>
    /// <param name="writer">The writer, inside an object.</param>
    /// <param name="error">The error.</param>
    public static void WriteMember(Utf8JsonWriter writer, CommandError error)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject("error");
        writer.WriteString("code", CodeText(error.Code));
        writer.WriteString("message", error.Message);
        if (error.Parameter is null)
        {
            writer.WriteNull("parameter");
        }
        else
        {
            writer.WriteString("parameter", error.Parameter);
        }

        writer.WriteEndObject();
    }

    /// <summary>The fixed text of an error code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The text; every code outside the fixed list is <c>Failed</c>.</returns>
    public static string CodeText(CommandErrorCode code) => code switch
    {
        CommandErrorCode.UnknownCommand => "UnknownCommand",
        CommandErrorCode.InvalidParameters => "InvalidParameters",
        CommandErrorCode.InvalidState => "InvalidState",
        CommandErrorCode.NotFound => "NotFound",
        CommandErrorCode.NotAllowed => "NotAllowed",
        CommandErrorCode.LicenseNotAccepted => "LicenseNotAccepted",
        CommandErrorCode.LimitExceeded => "LimitExceeded",
        CommandErrorCode.Cancelled => "Cancelled",
        _ => "Failed",
    };
}
