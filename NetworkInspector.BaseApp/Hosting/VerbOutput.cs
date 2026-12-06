// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Writes the results of command-line verbs: only results on standard output, sentences on standard error.
/// Stateless.</summary>
/// <remarks>Without <c>--json</c> the result is the same JSON indented: one form, stable for scripts and readable for
/// people.</remarks>
internal static class VerbOutput
{
    /// <summary>Writes a result.</summary>
    /// <param name="output">Standard output.</param>
    /// <param name="resultJson">The result JSON.</param>
    /// <param name="compact">--json: one compact line.</param>
    public static void WriteResult(TextWriter output, string resultJson, bool compact)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.WriteLine(Format(resultJson, compact));
        output.Flush();
    }

    /// <summary>The text of a result: compact on one line, or indented.</summary>
    /// <param name="resultJson">The result JSON.</param>
    /// <param name="compact">One compact line.</param>
    /// <returns>The text without a final line break.</returns>
    public static string Format(string resultJson, bool compact)
    {
        using JsonDocument document = JsonDocument.Parse(resultJson);
        ArrayBufferWriter<byte> buffer = new(resultJson.Length + 64);
        JsonWriterOptions options = new() { Indented = !compact, Encoder = System.Text.Encodings.Web.JavaScriptEncoder
            .UnsafeRelaxedJsonEscaping };
        using (Utf8JsonWriter writer = new(buffer, options))
        {
            document.RootElement.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>The error line of a failed command: <c>{Code}: {message}</c> plus <c> (parameter {name})</c> when one
    /// is named.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The line.</returns>
    public static string ErrorLine(CommandError error) => error.Parameter is null
        ? Invariant($"{CommandErrorJson.CodeText(error.Code)}: {error.Message}")
        : Invariant($"{CommandErrorJson.CodeText(error.Code)}: {error.Message} (parameter {error.Parameter})");
}
