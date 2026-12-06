// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>Writes a command answer as JSON with the HTTP status of its code. Stateless; thread-safe.</summary>
/// <remarks>Sync: the status table ↔ docs/agents.md § Error codes and 00-overview § Commands (HTTP mapping).</remarks>
internal static class RestAnswers
{
    /// <summary>Writes the answer.</summary>
    /// <param name="context">The request.</param>
    /// <param name="answer">The answer.</param>
    /// <returns>A task.</returns>
    public static Task WriteAsync(HttpContext context, JsonCommandAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Ok)
        {
            return _WriteAsync(context, StatusCodes.Status200OK, writer =>
            {
                writer.WriteBoolean("ok", true);
                writer.WritePropertyName("result");
                writer.WriteRawValue(answer.ResultJson ?? "null", skipInputValidation: true);
                writer.WriteNumber("sequence", answer.Sequence);
            });
        }

        CommandError error = answer.Error ?? new CommandError(CommandErrorCode.Failed, "The command returned no answer.");
        return WriteErrorAsync(context, StatusOf(error.Code), error);
    }

    /// <summary>Writes an error answer with a given status.</summary>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    /// <param name="error">The error.</param>
    /// <returns>A task.</returns>
    public static Task WriteErrorAsync(HttpContext context, int status, CommandError error) => _WriteAsync(context,
        status, writer =>
    {
        writer.WriteBoolean("ok", false);
        CommandErrorJson.WriteMember(writer, error);
    });

    /// <summary>The HTTP status of an error code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The status.</returns>
    internal static int StatusOf(CommandErrorCode code) => code switch
    {
        CommandErrorCode.UnknownCommand => StatusCodes.Status404NotFound,
        CommandErrorCode.InvalidParameters => StatusCodes.Status400BadRequest,
        CommandErrorCode.InvalidState => StatusCodes.Status409Conflict,
        CommandErrorCode.NotFound => StatusCodes.Status404NotFound,
        CommandErrorCode.NotAllowed => StatusCodes.Status403Forbidden,
        CommandErrorCode.LicenseNotAccepted => StatusCodes.Status403Forbidden,
        CommandErrorCode.LimitExceeded => StatusCodes.Status429TooManyRequests,
        CommandErrorCode.Cancelled => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>The fixed text of an error code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The text.</returns>
    internal static string CodeText(CommandErrorCode code) => CommandErrorJson.CodeText(code);

    /// <summary>Writes a JSON object with the headers of every answer.</summary>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    /// <param name="members">Writes the members.</param>
    /// <returns>A task.</returns>
    private static async Task _WriteAsync(HttpContext context, int status, Action<Utf8JsonWriter> members)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        using Utf8JsonWriter writer = new(context.Response.BodyWriter);
        writer.WriteStartObject();
        members(writer);
        writer.WriteEndObject();
        await writer.FlushAsync(context.RequestAborted).ConfigureAwait(false);
    }
}
