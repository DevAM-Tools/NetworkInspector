// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>The body of every failed REST answer; the shape the OpenAPI document publishes for error
/// statuses.</summary>
/// <param name="Ok">Always false.</param>
/// <param name="Error">What failed.</param>
/// <remarks>
/// Sync: RestAnswers.WriteErrorAsync writes this shape by hand on the error path (no serializer there).
/// </remarks>
internal sealed record RestErrorBody(bool Ok, RestError Error);

/// <summary>One failure: a code from the fixed list, one English sentence that says how to fix the call, the parameter
/// it names.</summary>
/// <param name="Code">The error code, for example <c>InvalidParameters</c>.</param>
/// <param name="Message">One English sentence that says what to change.</param>
/// <param name="Parameter">The parameter the error names, or null.</param>
internal sealed record RestError(string Code, string Message, string? Parameter);

/// <summary>The serializer options of the REST surface's own documents (the error schema of the OpenAPI
/// document).</summary>
/// <remarks>Immutable after the type initializer; thread-safe.</remarks>
internal static class RestJson
{
    /// <summary>Web defaults (camel case), read-only.</summary>
    public static JsonSerializerOptions Options { get; } = _Create();

    /// <summary>Builds and freezes the options.</summary>
    /// <returns>The read-only options.</returns>
    private static JsonSerializerOptions _Create()
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web);
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
