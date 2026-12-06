// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The one-line text of a failure in plugin code, used for every reason a plugin row shows and every log line about a
/// plugin: never a stack trace, never an exception that escapes. Stateless; thread-safe.
/// </summary>
public static class PluginFailures
{
    /// <summary>One-line description of an exception: short type name and message.</summary>
    /// <param name="exception">The exception to describe; thrown by plugin code or by the runtime on its
    /// behalf.</param>
    /// <returns><c>TypeName: message</c>, with every control character of the message (line breaks included) written as
    /// <c>\uXXXX</c>; <c>TypeName: (the message could not be read)</c> when the message getter throws.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // Type name (the short name, without namespace) and message only, never the stack trace: the reason is one
        // line, and the
        // plugin log contract appends no stack trace either. The message comes from foreign code and is treated as
        // plain text.
        // The getter is foreign code too and can throw: this method runs inside the catch blocks that contain plugin
        // failures, so a
        // throw here would carry the plugin's failure out of the containment boundary and end the load, start, or
        // shutdown of every
        // other plugin. The type name is always available, so the description falls back to it. A getter that answers
        // null
        // describes as an empty message.
        string message;
        try
        {
            message = exception.Message ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            message = "(the message could not be read)";
        }

        return Invariant($"{exception.GetType().Name}: {_OneLine(message)}");
    }

    /// <summary>The message with every control character written as <c>\uXXXX</c>, so it stays one line.</summary>
    /// <param name="message">The foreign message.</param>
    /// <returns>The message itself when it holds no control character, else the escaped copy.</returns>
    /// <remarks>
    /// Security: the message is foreign text; a line break would split a plugin row and forge a further log line (OWASP
    /// A09).
    /// Rejected: the 64-character cut of <see cref="PluginIdentityRules"/> (a failure reason needs its whole message).
    /// Perf: an ordinary message is returned without a copy; only a message with a control character is rebuilt.
    /// </remarks>
    private static string _OneLine(string message)
    {
        int first = 0;
        while (first < message.Length && !char.IsControl(message[first]))
        {
            first++;
        }

        if (first == message.Length)
        {
            return message;
        }

        // Copy the clean start, then escape each control character of the rest.
        StringBuilder text = new(message.Length + 16);
        _ = text.Append(message, 0, first);
        for (int index = first; index < message.Length; index++)
        {
            char c = message[index];
            _ = char.IsControl(c)
                ? text.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}")
                : text.Append(c);
        }

        return text.ToString();
    }
}
